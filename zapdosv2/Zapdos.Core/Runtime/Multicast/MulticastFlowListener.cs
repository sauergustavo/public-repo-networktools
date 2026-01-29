namespace Zapdos.Core.Runtime.Multicast;

/// <summary>
/// Tracks metrics for a single multicast flow.
/// Socket management is delegated to SocketManager.
/// </summary>
public sealed class MulticastFlowListener : IDisposable
{
    private readonly FlowSpec _spec;
    private readonly MetricsWindow _metrics;
    private readonly object _stateLock = new();

    private FlowStatus _status = FlowStatus.Stopped;
    private string? _error;
    private bool _disposed;

    public FlowKey Key => _spec.Key;
    public FlowSpec Spec => _spec;

    public MulticastFlowListener(FlowSpec spec)
    {
        _spec = spec;
        _metrics = new MetricsWindow();
    }

    /// <summary>
    /// Marks the flow as running.
    /// </summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Validate configuration
        var (isValid, validationError) = MulticastValidation.ValidateFlowSpec(_spec);
        if (!isValid)
        {
            SetError(validationError!);
            return;
        }

        SetStatus(FlowStatus.Running);
    }

    /// <summary>
    /// Records a received packet for this flow.
    /// Called by SocketManager when a packet arrives.
    /// </summary>
    public void RecordPacket(int byteCount, DateTimeOffset timestamp, ReadOnlyMemory<byte> payload = default)
    {
        if (_disposed) return;

        long? seqNumber = null;

        // Try to parse sequence number from payload if available
        // Format: "SEQ:{number} - {timestamp}"
        // Only check start of packet to avoid massive allocation
        if (!payload.IsEmpty)
        {
            try
            {
                // Check first 64 bytes (enough for SEQ:123456789 - timestamp)
                int len = Math.Min(payload.Length, 64);
                var span = payload.Span.Slice(0, len);

                // Quick check for "SEQ:" (S=83, E=69, Q=81, :=58)
                if (len > 4 && span[0] == 83 && span[1] == 69 && span[2] == 81 && span[3] == 58)
                {
                    // Convert just the number part to string or parse directly
                    // Optimization: Parse string segment
                    // Since Spans on stack are efficient, we can verify with string or just scan digits
                    string header = System.Text.Encoding.ASCII.GetString(span);
                    int bufEnd = header.IndexOf(" - ", StringComparison.Ordinal);
                    if (bufEnd > 4)
                    {
                        var numPart = header.Substring(4, bufEnd - 4);
                        if (long.TryParse(numPart, out long parsedSeq))
                        {
                            seqNumber = parsedSeq;
                        }
                    }
                }
            }
            catch
            {
                // Swallow parsing errors to avoid stopping flow
            }
        }

        lock (_stateLock)
        {
            if (_status == FlowStatus.Running)
            {
                _metrics.RecordPacket(byteCount, timestamp, seqNumber);
            }
        }
    }

    /// <summary>
    /// Stops the flow (metrics are preserved, not reset).
    /// </summary>
    public void Stop()
    {
        lock (_stateLock)
        {
            if (_status == FlowStatus.Stopped)
                return;

            _status = FlowStatus.Stopped;
            // Note: metrics are NOT reset, they are frozen
        }
    }

    /// <summary>
    /// Resets metrics to initial state. Called only on new Start.
    /// </summary>
    public void ResetMetrics()
    {
        lock (_stateLock)
        {
            _metrics.Reset();
            _error = null;
        }
    }

    /// <summary>
    /// Gets a thread-safe snapshot of current metrics.
    /// </summary>
    public FlowMetricsSnapshot GetSnapshot()
    {
        lock (_stateLock)
        {
            return new FlowMetricsSnapshot(
                Key: _spec.Key,
                BytesPerSecond: _metrics.GetBytesPerSecond(),
                PacketsPerSecond: _metrics.GetPacketsPerSecond(),
                PacketsTotal: _metrics.GetPacketsTotal(),
                LastPacketTimestampUtc: _metrics.GetLastPacketTimestamp(),
                LastSeqNumber: _metrics.GetLastSeqNumber(),
                Status: _status,
                Error: _error
            );
        }
    }

    private void SetStatus(FlowStatus status)
    {
        lock (_stateLock)
        {
            _status = status;
            if (status != FlowStatus.Error)
                _error = null;
        }
    }

    private void SetError(string error)
    {
        lock (_stateLock)
        {
            _status = FlowStatus.Error;
            _error = error;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Stop();
    }
}
