namespace Zapdos.Core.Runtime.Multicast;

using System.Collections.Concurrent;

/// <summary>
/// Manager for multiple multicast flow listeners.
/// Uses SocketManager for efficient socket sharing (1 socket per NIC+port).
/// Provides atomic start/stop for all flows and thread-safe metrics access.
/// </summary>
public sealed class MulticastRuntime : IDisposable
{
    private readonly ConcurrentDictionary<FlowKey, MulticastFlowListener> _listeners = new();
    private readonly object _lifecycleLock = new();

    private SocketManager? _socketManager;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    /// <summary>
    /// Event fired when a critical runtime error occurs (e.g. socket failure).
    /// </summary>
    public event EventHandler<Exception>? OnRuntimeError;

    /// <summary>
    /// Indicates if the runtime is currently running.
    /// </summary>
    public bool IsRunning
    {
        get
        {
            lock (_lifecycleLock)
            {
                return _cts is not null && !_cts.IsCancellationRequested;
            }
        }
    }

    /// <summary>
    /// Starts all specified flows atomically.
    /// Failures on individual flows do not affect others; errors are reported per-flow via snapshots.
    /// </summary>
    /// <param name="flows">Collection of flow specifications to start.</param>
    /// <param name="ct">External cancellation token for cooperative shutdown.</param>
    public Task StartAsync(IEnumerable<FlowSpec> flows, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        var flowList = flows.ToList();

        lock (_lifecycleLock)
        {
            if (_cts is not null)
                throw new InvalidOperationException("Runtime is already running. Call StopAsync first.");

            _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        }

        // Dispose previous socket manager if exists
        _socketManager?.Dispose();
        _socketManager = new SocketManager();

        // Create listeners for each flow and reset their metrics
        foreach (var spec in flowList)
        {
            var listener = _listeners.GetOrAdd(spec.Key, _ => new MulticastFlowListener(spec));

            // Reset metrics for fresh start
            listener.ResetMetrics();
            listener.Start();

            // Add flow to socket manager
            _socketManager.AddFlow(spec);
        }

        // Set up packet routing callback
        _socketManager.OnPacketReceived = (flowKey, byteCount, timestamp, payload) =>
        {
            if (_listeners.TryGetValue(flowKey, out var listener))
            {
                listener.RecordPacket(byteCount, timestamp, payload);
            }
        };

        // Set up error callback
        _socketManager.OnSocketError = (flowKey, ex) =>
        {
            // Propagate critical socket errors to UI
            OnRuntimeError?.Invoke(this, ex);
        };

        // Start receiving packets
        _socketManager.StartReceiving(_cts.Token);

        return Task.CompletedTask;
    }

    /// <summary>
    /// Stops all running flows atomically.
    /// Metrics are preserved (frozen), not reset.
    /// </summary>
    public async Task StopAsync()
    {
        CancellationTokenSource? cts;
        SocketManager? socketManager;

        lock (_lifecycleLock)
        {
            cts = _cts;
            _cts = null;
            socketManager = _socketManager;
            _socketManager = null;
        }

        // Signal cancellation
        if (cts is not null)
        {
            await cts.CancelAsync().ConfigureAwait(false);
            cts.Dispose();
        }

        // Stop socket manager (leaves multicast groups, stops receiving)
        socketManager?.StopAll();
        socketManager?.Dispose();

        // Mark all listeners as stopped (metrics remain frozen)
        foreach (var listener in _listeners.Values)
        {
            listener.Stop();
        }

        // Note: we do NOT clear _listeners here - metrics are preserved
    }

    /// <summary>
    /// Gets a metrics snapshot for a specific flow.
    /// Returns null if the flow is not found.
    /// </summary>
    public FlowMetricsSnapshot? GetSnapshot(FlowKey key)
    {
        if (_listeners.TryGetValue(key, out var listener))
        {
            return listener.GetSnapshot();
        }
        return null;
    }

    /// <summary>
    /// Gets metrics snapshots for all registered flows.
    /// Thread-safe for UI consumption via timer polling.
    /// </summary>
    public IReadOnlyList<FlowMetricsSnapshot> GetAllSnapshots()
    {
        var snapshots = new List<FlowMetricsSnapshot>(_listeners.Count);

        foreach (var listener in _listeners.Values)
        {
            snapshots.Add(listener.GetSnapshot());
        }

        return snapshots;
    }

    /// <summary>
    /// Clears all listeners and their metrics.
    /// Call this when changing exchange or resetting completely.
    /// </summary>
    public void ClearAll()
    {
        lock (_lifecycleLock)
        {
            if (_cts is not null)
                throw new InvalidOperationException("Cannot clear while running. Call StopAsync first.");
        }

        foreach (var listener in _listeners.Values)
        {
            listener.Dispose();
        }
        _listeners.Clear();
    }

    /// <summary>
    /// Gets the count of registered listeners.
    /// </summary>
    public int ListenerCount => _listeners.Count;

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        // Synchronous stop for dispose
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;

        _socketManager?.StopAll();
        _socketManager?.Dispose();
        _socketManager = null;

        foreach (var listener in _listeners.Values)
        {
            listener.Dispose();
        }
        _listeners.Clear();
    }
}
