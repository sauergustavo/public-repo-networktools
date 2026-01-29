namespace Zapdos.Core.Runtime.Multicast;

/// <summary>
/// Sliding window for calculating bytes/second and packets/second with minimal allocations.
/// Uses fixed-size circular buffer of time buckets.
/// Thread-safe via lock (low contention expected from single producer per flow).
/// </summary>
public sealed class MetricsWindow
{
    private const int BucketCount = 5;           // 5 buckets
    private const int BucketDurationMs = 100;    // 100ms each = 500ms total window
    private const int WindowDurationMs = BucketCount * BucketDurationMs;

    private readonly object _lock = new();
    private readonly TimeProvider _timeProvider;
    private readonly long[] _bucketBytes = new long[BucketCount];
    private readonly long[] _bucketPackets = new long[BucketCount];  // Packets per bucket for PPS
    private readonly long[] _bucketTimestamps = new long[BucketCount]; // Ticks when bucket was last written

    private long _packetsTotal;
    private DateTimeOffset? _lastPacketTimestamp;
    private long _lastSeqNumber;

    public MetricsWindow(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// Records a received packet. Called from receive loop.
    /// </summary>
    public void RecordPacket(int byteCount, DateTimeOffset timestamp, long? seqNumber = null)
    {
        // Use the provided timestamp for the packet logic
        var ticksNow = timestamp.UtcTicks;
        var bucketIndex = GetBucketIndex(ticksNow);

        lock (_lock)
        {
            // Check if this bucket is stale (from a previous window rotation)
            var bucketTicks = _bucketTimestamps[bucketIndex];
            var ticksDiff = ticksNow - bucketTicks;
            var msDiff = ticksDiff / TimeSpan.TicksPerMillisecond;

            if (msDiff >= BucketDurationMs)
            {
                // Bucket is stale, reset it
                _bucketBytes[bucketIndex] = byteCount;
                _bucketPackets[bucketIndex] = 1;
                _bucketTimestamps[bucketIndex] = ticksNow;
            }
            else
            {
                // Bucket is current, accumulate
                _bucketBytes[bucketIndex] += byteCount;
                _bucketPackets[bucketIndex]++;
            }

            _packetsTotal++;
            _lastPacketTimestamp = timestamp;
            if (seqNumber.HasValue)
            {
                _lastSeqNumber = seqNumber.Value;
            }
        }
    }

    /// <summary>
    /// Gets the current bytes/second rate based on active buckets within the window.
    /// </summary>
    public double GetBytesPerSecond()
    {
        var now = _timeProvider.GetUtcNow().UtcTicks;
        long totalBytes = 0;
        long oldestBucketTicks = long.MaxValue;
        long newestBucketTicks = 0;
        int activeBuckets = 0;

        lock (_lock)
        {
            for (int i = 0; i < BucketCount; i++)
            {
                var bucketTicks = _bucketTimestamps[i];
                if (bucketTicks == 0) continue;

                var age = (now - bucketTicks) / TimeSpan.TicksPerMillisecond;
                if (age < WindowDurationMs)
                {
                    totalBytes += _bucketBytes[i];
                    activeBuckets++;
                    oldestBucketTicks = Math.Min(oldestBucketTicks, bucketTicks);
                    newestBucketTicks = Math.Max(newestBucketTicks, bucketTicks);
                }
            }
        }

        if (activeBuckets == 0)
            return 0.0;

        // Calculate rate based on actual time span covered by valid buckets
        // Delta between oldest and newest gives breadth of data, plus one bucket duration for the last bucket coverage
        var actualWindowMs = (newestBucketTicks - oldestBucketTicks) / TimeSpan.TicksPerMillisecond;
        actualWindowMs += BucketDurationMs;

        // Prevent division by tiny numbers or zero
        actualWindowMs = Math.Max(actualWindowMs, BucketDurationMs);

        return totalBytes / (actualWindowMs / 1000.0);
    }

    /// <summary>
    /// Gets the current packets/second rate based on active buckets within the window.
    /// </summary>
    public double GetPacketsPerSecond()
    {
        var now = _timeProvider.GetUtcNow().UtcTicks;
        long totalPackets = 0;
        long oldestBucketTicks = long.MaxValue;
        long newestBucketTicks = 0;
        int activeBuckets = 0;

        lock (_lock)
        {
            for (int i = 0; i < BucketCount; i++)
            {
                var bucketTicks = _bucketTimestamps[i];
                if (bucketTicks == 0) continue;

                var age = (now - bucketTicks) / TimeSpan.TicksPerMillisecond;
                if (age < WindowDurationMs)
                {
                    totalPackets += _bucketPackets[i];
                    activeBuckets++;
                    oldestBucketTicks = Math.Min(oldestBucketTicks, bucketTicks);
                    newestBucketTicks = Math.Max(newestBucketTicks, bucketTicks);
                }
            }
        }

        if (activeBuckets == 0)
            return 0.0;

        // Calculate rate based on actual time span covered by valid buckets
        var actualWindowMs = (newestBucketTicks - oldestBucketTicks) / TimeSpan.TicksPerMillisecond;
        actualWindowMs += BucketDurationMs;

        // Prevent division by tiny numbers or zero
        actualWindowMs = Math.Max(actualWindowMs, BucketDurationMs);

        return totalPackets / (actualWindowMs / 1000.0);
    }

    /// <summary>
    /// Gets total packets received since start.
    /// </summary>
    public long GetPacketsTotal()
    {
        lock (_lock)
        {
            return _packetsTotal;
        }
    }

    /// <summary>
    /// Gets timestamp of last received packet.
    /// </summary>
    public DateTimeOffset? GetLastPacketTimestamp()
    {
        lock (_lock)
        {
            return _lastPacketTimestamp;
        }
    }

    public long GetLastSeqNumber()
    {
        lock (_lock)
        {
            return _lastSeqNumber;
        }
    }

    /// <summary>
    /// Resets all metrics to initial state.
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            Array.Clear(_bucketBytes);
            Array.Clear(_bucketPackets);
            Array.Clear(_bucketTimestamps);
            _packetsTotal = 0;
            _lastPacketTimestamp = null;
            _lastSeqNumber = 0;
        }
    }

    private static int GetBucketIndex(long ticks)
    {
        var ms = ticks / TimeSpan.TicksPerMillisecond;
        return (int)((ms / BucketDurationMs) % BucketCount);
    }
}
