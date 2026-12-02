using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenLs.Telemetry;

// Dependency-free microbenchmark, not a Windows ETW/native benchmark or acceptance budget.
// Run Release, outside the debugger. Fixed work, explicit warmup, five repetitions, checksums.
const int events = 1_000_000, snapshots = 10_000, reads = 1_000_000;
long checksum = 0;
Console.WriteLine($"Managed telemetry characterization | {RuntimeInformation.OSDescription} | {RuntimeInformation.ProcessArchitecture} | runtime {Environment.Version}");
Console.WriteLine($"Events={events}; snapshots={snapshots}; reads={reads}; repetitions=5; warmup=one full repetition");

void Measure(string name, int operations, Func<Action> setup)
{
    setup()();
    double[] times = new double[5], allocations = new double[5];
    for (int i = 0; i < times.Length; i++)
    {
        var work = setup();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        long bytes = GC.GetAllocatedBytesForCurrentThread(), start = Stopwatch.GetTimestamp();
        work();
        times[i] = Stopwatch.GetElapsedTime(start).TotalNanoseconds / operations;
        allocations[i] = (GC.GetAllocatedBytesForCurrentThread() - bytes) / (double)operations;
    }
    Array.Sort(times); Array.Sort(allocations);
    Console.WriteLine($"{name}: ns/op min={times[0]:F2} median={times[2]:F2} max={times[4]:F2}; bytes/op median={allocations[2]:F2}");
}

(BenchClock Clock, FrameAggregator Frames) New(Attribution attribution = Attribution.ProcessAggregate)
{
    var clock = new BenchClock();
    var frames = new FrameAggregator(clock);
    frames.Begin(new(1, 1, new(10, 100), new(20, 200)), attribution, attribution);
    return (clock, frames);
}

Measure("header filter + SPSC enqueue/dequeue", events, () => {
    var queue = new PresentEventQueue(8192);
    return () => {
        for (int i = 0; i < events; i++)
        {
            if (!PresentFilter.Matches(PresentFilter.DxgiProvider, 42)) throw new Exception();
            if (!queue.TryWrite(new(1, PresentStream.Native, i)) || !queue.TryRead(out var e)) throw new Exception();
            checksum += e.Timestamp;
        }
    };
});
Measure("aggregation event (1000 events/s, 5s retention)", events, () => {
    var (clock, frames) = New();
    return () => {
        for (int i = 1; i <= events; i++)
        {
            clock.Now = i * 1000L;
            frames.Add(1, PresentStream.Native, clock.Now);
        }
        checksum += frames.Latest.Timestamp;
    };
});
foreach (var attribution in new[] { Attribution.ProcessAggregate, Attribution.SingleSwapChain })
{
    Measure($"snapshot ({attribution}, 1000+2000 presents/s)", snapshots, () => {
        var (clock, frames) = New(attribution);
        for (int i = 1; i <= 10_000; i++)
        {
            clock.Now = i * 500L;
            if (i % 2 == 0) frames.Add(1, PresentStream.Native, clock.Now);
            frames.Add(1, PresentStream.Output, clock.Now);
        }
        return () => {
            for (int i = 0; i < snapshots; i++) checksum += frames.Publish().RetainedEvents;
        };
    });
}
Measure("atomic snapshot read", reads, () => {
    var (_, frames) = New();
    return () => { for (int i = 0; i < reads; i++) checksum += frames.Latest.Timestamp; };
});
Measure("event + 100ms snapshots (1000 events/s)", events, () => {
    var (clock, frames) = New();
    return () => {
        for (int i = 1; i <= events; i++)
        {
            clock.Now = i * 1000L;
            frames.Add(1, PresentStream.Native, clock.Now);
            if (i % 100 == 0) checksum += frames.Publish().RetainedEvents;
        }
    };
});
Console.WriteLine($"Checksum={checksum}; results characterize this managed host only; no Windows, ETW, GPU or latency evidence.");

sealed class BenchClock : IMonotonicClock
{
    public long Now;
    public long Frequency => 1_000_000;
    public long Timestamp => Now;
}
