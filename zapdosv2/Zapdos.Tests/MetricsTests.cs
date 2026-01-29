using System.Reflection.Metadata;
using Zapdos.Core.Runtime.Multicast;
using Microsoft.Extensions.Time.Testing;
using Xunit;

namespace Zapdos.Tests;

public class MetricsTests
{
    [Fact]
    public void MetricsWindow_ShouldCountPackets_WhenTimeAdvances()
    {
        // Arrange
        var fakeTime = new FakeTimeProvider();
        var startTime = DateTimeOffset.UtcNow; // Set a fixed start time if needed, or use fakeTime.GetUtcNow()
        fakeTime.SetUtcNow(startTime);

        var window = new MetricsWindow(fakeTime);

        // Act
        // Record 1 packet at T=0
        window.RecordPacket(100, fakeTime.GetUtcNow());

        // Advance time by 10ms (within same bucket)
        fakeTime.Advance(TimeSpan.FromMilliseconds(10));
        window.RecordPacket(100, fakeTime.GetUtcNow());

        // Assert
        Assert.Equal(2, window.GetPacketsTotal());
        Assert.Equal(200, window.GetBytesPerSecond() * 0.1); // 200 bytes in ~window? No, getBytes returns Rate.
    }

    [Fact]
    public void MetricsWindow_ContinuousTraffic_CalculatesCorrectPPS()
    {
        // Continuous traffic: 10 packets in 100ms interval
        // All fall in same bucket or adjacent.
        // Logic: 10 packets. Window ~100ms. Rate ~100 PPS.

        var fakeTime = new FakeTimeProvider();
        fakeTime.SetUtcNow(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var window = new MetricsWindow(fakeTime);

        // Act: Send 10 packets, 10ms apart
        for (int i = 0; i < 10; i++)
        {
            window.RecordPacket(1000, fakeTime.GetUtcNow());
            fakeTime.Advance(TimeSpan.FromMilliseconds(10));
        }

        // At end: T=90ms (start was 0). 
        // All packets likely in Bucket 0 (0-99ms). 
        // Oldest TS = 90 (overwritten). Newest TS = 90.
        // Wait, if they are all in same bucket, bucket timestamp is LAST update.
        // So Oldest=90, Newest=90. Diff=0. Window=100ms.
        // Rate = 10 / 0.1 = 100.

        var pps = window.GetPacketsPerSecond();

        Assert.Equal(10, window.GetPacketsTotal());
        Assert.Equal(100, pps, 1); // Allow small double precision tolerance
    }

    [Fact]
    public void MetricsWindow_SparseTraffic_CalculatesCorrectPPS_FixesInflationBug()
    {
        // Sparse Traffic: 
        // Packet 1 at T=0
        // Silence 400ms
        // Packet 2 at T=400

        // Old Logic: 2 active buckets -> Window=200ms -> Rate=10 PPS (Inflated)
        // New Logic: T=0, T=400 -> Diff=400 -> Window=500ms -> Rate=4 PPS (Correct)

        var fakeTime = new FakeTimeProvider();
        fakeTime.SetUtcNow(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var window = new MetricsWindow(fakeTime);

        // T=0 (Bucket 0)
        window.RecordPacket(1000, fakeTime.GetUtcNow());

        // Advance 400ms
        fakeTime.Advance(TimeSpan.FromMilliseconds(400));

        // T=400 (Bucket 4 assuming 100ms buckets)
        window.RecordPacket(1000, fakeTime.GetUtcNow());

        var pps = window.GetPacketsPerSecond();

        // Logic check:
        // Bucket 0: TS=0
        // Bucket 4: TS=400
        // Oldest=0, Newest=400. Diff=400.
        // Window = 400 + 100 = 500ms.
        // Total = 2.
        // Rate = 2 / 0.5 = 4.0 PPS.

        Assert.Equal(2, window.GetPacketsTotal());
        Assert.Equal(4.0, pps, 0.1);
    }
}