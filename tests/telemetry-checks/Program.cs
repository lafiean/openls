using OpenLs.Telemetry;

// Explicit provisional budget; AtRead has no silent default (R-5).
const double ProvisionalAge = .1;

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}
void Near(double? actual, double expected, string message, double tolerance = 1e-8) =>
    Check(actual.HasValue && Math.Abs(actual.Value - expected) < tolerance, $"{message}: {actual} != {expected}");
void Throws(Action action, string message)
{
    try { action(); } catch (ArgumentException) { passed++; return; }
    throw new Exception(message);
}
TargetIdentity Target(long generation = 1, int pid = 10, long birth = 100) => new(generation, generation, new(pid, birth), new(20, 200));

var clock = new FakeClock();
FrameAggregator Make(TelemetryOptions? options = null, Attribution attribution = Attribution.ProcessAggregate)
{
    clock.Now = 0;
    var a = new FrameAggregator(clock, options);
    a.Begin(Target(), attribution, attribution);
    return a;
}
void Feed(FrameAggregator a, long fromMs, long toMs, int nativeEveryMs = 10, int outputEveryMs = 5, long generation = 1)
{
    for (long ms = fromMs + 1; ms <= toMs; ms++)
    {
        clock.Now = ms * 1000;
        if (nativeEveryMs > 0 && ms % nativeEveryMs == 0) a.Add(generation, PresentStream.Native, clock.Now);
        if (outputEveryMs > 0 && ms % outputEveryMs == 0) a.Add(generation, PresentStream.Output, clock.Now);
    }
}

// Validate the complete settings contract, including nonfinite values and relationships.
foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -.1, 31 })
    Throws(() => new TelemetryOptions(LongSeconds: invalid).Validate(), "invalid long window accepted");
Throws(() => new TelemetryOptions(ShortSeconds: 2).Validate(), "unordered windows accepted");
Throws(() => new TelemetryOptions(SnapshotSeconds: .3).Validate(), "cadence exceeds short window");
Throws(() => new TelemetryOptions(StaleSeconds: .1).Validate(), "invalid staleness accepted");
Throws(() => new TelemetryOptions(HistoryCapacity: 1).Validate(), "unbounded history config");
Throws(() => new TelemetryOptions(QueueCapacity: int.MaxValue).Validate(), "unbounded queue config");
Throws(() => new TelemetryOptions(MeasurementDelaySeconds: double.NaN).Validate(), "invalid delay");
Throws(() => new TelemetryOptions(EtwFlushSeconds: 0).Validate(), "zero ETW flush request");
Throws(() => new TelemetryOptions(EtwFlushSeconds: -1).Validate(), "negative ETW flush request");
Throws(() => new TelemetryOptions(EtwFlushSeconds: 61).Validate(), "unbounded ETW flush request");
Throws(() => new FrameAggregator(new FakeClock { FrequencyValue = 0 }), "invalid frequency");
Check(PresentFilter.Matches(PresentFilter.DxgiProvider, 42), "present start rejected");
Check(!PresentFilter.Matches(Guid.Empty, 42), "wrong provider accepted");
Check(!PresentFilter.Matches(PresentFilter.DxgiProvider, 43), "present stop double-counted");

var a = Make();
Check(a.Latest.Long.Native.Validity == MeasurementValidity.Warmup, "initial warmup");
Feed(a, 0, 249);
Check(a.Publish().Short.Native.PresentsPerSecond == null, "partial window reported valid");
Feed(a, 249, 250);
Near(a.Publish().Short.Native.PresentsPerSecond, 100, "exact short boundary");
Feed(a, 250, 1000);
Near(a.Publish().Medium.Native.PresentsPerSecond, 100, "medium steady");
Check(a.Latest.Long.Native.Validity == MeasurementValidity.Warmup, "long early valid");
Feed(a, 1000, 5000);
var steady = a.Publish();
Near(steady.Long.Native.PresentsPerSecond, 100, "long steady");
Near(steady.Long.Output.PresentsPerSecond, 200, "output steady");
Near(steady.Long.EffectiveRatio, 2, "effective ratio");
Check(steady.Long.Native.Samples == 500 && steady.Long.Native.CoverageFraction == 1, "coverage/count");
Check(steady.Long.Native.FrameTimes == null, "process aggregate manufactured frame times");

Feed(a, 5000, 5250, 50, 25);
var drop = a.Publish();
Near(drop.Short.Native.PresentsPerSecond, 20, "short drop response");
Near(drop.Medium.Native.PresentsPerSecond, 80, "medium drop response");
Near(drop.Long.Native.PresentsPerSecond, 96, "long drop response");
Feed(a, 5250, 5500);
Near(a.Publish().Short.Native.PresentsPerSecond, 100, "short recovery");
Feed(a, 5500, 6500);
Near(a.Publish().Medium.Native.PresentsPerSecond, 100, "medium recovery");
Feed(a, 6500, 10500);
Near(a.Publish().Long.Native.PresentsPerSecond, 100, "long recovery");
Near(steady.Long.Native.PresentsPerSecond, 100, "previous snapshot mutated");

a = Make();
Feed(a, 0, 1000, 200, 0);
Near(a.Publish().Medium.Native.PresentsPerSecond, 5, "intermittent events");
clock.Now = 1_250_000;
var zero = a.Publish();
Check(zero.Short.Native.Validity == MeasurementValidity.ZeroActivity, "quiet valid zero");
Near(zero.Short.Native.PresentsPerSecond, 0, "quiet rate");
Check(zero.Short.EffectiveRatio == null, "ratio with zero denominator");
clock.Now = 3_000_000;
Check(a.Publish().Short.Native.Validity == MeasurementValidity.ZeroActivity, "stale boundary is inclusive");
clock.Now++;
Check(a.Publish().Short.Native.Validity == MeasurementValidity.Stale, "stale after boundary");
Check(a.Latest.Short.Native.PresentsPerSecond == null, "stale converted to zero");
Near(a.Latest.Short.Native.LastEventAgeSeconds, 2.000001, "event age");

a = Make(attribution: Attribution.Unsupported);
clock.Now = 5_000_000;
Check(a.Publish().Long.Native.Validity == MeasurementValidity.UnsupportedAttribution, "absence proves zero");
clock.Now += 1000;
a.Add(1, PresentStream.Native, clock.Now);
Check(a.Publish().Short.Native.Attribution == Attribution.ProcessAggregate, "observed process attribution");
Check(a.Latest.Short.Output.Validity == MeasurementValidity.UnsupportedAttribution, "output attribution inferred");

a = Make(attribution: Attribution.SingleSwapChain);
Feed(a, 0, 5000);
var frames = a.Publish().Long.Native.FrameTimes!;
Check(frames.Intervals == 499, "interval count");
Near(frames.MeanMs, 10, "frame mean");
Near(frames.MinimumMs, 10, "frame minimum");
Near(frames.MaximumMs, 10, "frame maximum");
Near(frames.StandardDeviationMs, 0, "frame stddev");

a = Make(new(.1, .1, .1, .1), Attribution.SingleSwapChain);
foreach (long timestamp in new long[] { 10_000, 20_000, 40_000, 70_000 })
{
    clock.Now = timestamp;
    a.Add(1, PresentStream.Native, timestamp);
}
clock.Now = 100_000;
frames = a.Publish().Short.Native.FrameTimes!;
Near(frames.MeanMs, 20, "irregular interval mean");
Near(frames.StandardDeviationMs, Math.Sqrt(200.0 / 3), "irregular interval stddev");
Near(frames.MinimumMs, 10, "irregular minimum");
Near(frames.MaximumMs, 30, "irregular maximum");
// UTC is absent from the duration contract: wall-clock changes leave a fixed monotonic reading unchanged.
var beforeWallChange = a.Latest;
clock.WallTime = DateTime.MinValue;
Near(a.Publish().Short.Native.PresentsPerSecond, beforeWallChange.Short.Native.PresentsPerSecond!.Value, "wall-clock rewind");
clock.WallTime = DateTime.MaxValue;
Near(a.Publish().Short.Native.PresentsPerSecond, beforeWallChange.Short.Native.PresentsPerSecond!.Value, "wall-clock advance");

foreach (var (health, validity) in new[] {
    (TelemetryHealth.TraceFailure, MeasurementValidity.TraceFailure),
    (TelemetryHealth.PermissionFailure, MeasurementValidity.PermissionFailure),
    (TelemetryHealth.EventLoss, MeasurementValidity.EventLoss),
    (TelemetryHealth.TargetExited, MeasurementValidity.TargetExited),
    (TelemetryHealth.Stopped, MeasurementValidity.Stopped) })
{
    a = Make(); Feed(a, 0, 5000); a.Publish(); a.SetHealth(health);
    Check(a.Latest.Long.Native.Validity == validity && a.Latest.Long.Native.PresentsPerSecond == null, "failure represented as rate");
    Check(a.Latest.Long.EffectiveRatio == null, "failure retained ratio");
    a.SetHealth(TelemetryHealth.Running);
    Check(a.Latest.Health == health, "failure recovered without new epoch");
}

a = Make(); Feed(a, 0, 5000); a.Publish();
clock.Now -= 1;
Check(a.Publish().Health == TelemetryHealth.ClockError, "backward clock not detected");
a = Make();
clock.Now = 1000;
a.Add(1, PresentStream.Native, 1001);
Check(a.Publish().Health == TelemetryHealth.ClockError, "future event accepted");
a = Make();
clock.Now = 2000; a.Add(1, PresentStream.Native, 2000);
a.Add(1, PresentStream.Native, 1000);
Check(a.Publish().Health == TelemetryHealth.ClockError, "unordered events biased rate");
a = Make();
Feed(a, 0, 5000); a.Publish();
clock.Now = 50_000_000;
var jumped = a.Publish();
Check(jumped.Long.Native.Validity == MeasurementValidity.Stale && jumped.RetainedEvents == 0, "forward jump retention/staleness");

// PID reuse has the same PID but a new creation token and generation. Old events cannot enter it.
a = Make(); Feed(a, 0, 1000); a.Publish();
a.Begin(Target(2, birth: 101));
Check(a.Latest.Target!.Native.CreationTimeUtcTicks == 101 && a.Latest.RetainedEvents == 0, "PID reuse history");
clock.Now += 1000; a.Add(1, PresentStream.Native, clock.Now);
Check(a.Publish().RejectedEvents == 1 && a.Latest.RetainedEvents == 0, "old PID generation accepted");
a.Add(2, PresentStream.Native, 999_000);
Check(a.Publish().RetainedEvents == 0, "buffered pre-binding record accepted");
a.Begin(Target(3, 11, 102));
Check(a.Latest.Target!.Native.Pid == 11 && a.Latest.Short.Native.Validity == MeasurementValidity.Warmup, "target replacement");
Throws(() => a.Begin(Target(3, 12)), "reused generation");
Throws(() => a.Begin(Target(4, 20)), "same native/output PID");
a.Stop();
Check(a.Latest.Health == TelemetryHealth.Stopped && a.Latest.Target == null && a.Latest.RetainedEvents == 0, "stop cleanup");
Throws(() => a.Begin(Target(2)), "generation reused after stop");

// Delayed measurement windows exclude newer events; arrivals after publication invalidate.
a = Make(new(MeasurementDelaySeconds: 1.25));
Feed(a, 0, 6250);
var delayed = a.Publish();
Near(delayed.Long.Native.PresentsPerSecond, 100, "delayed event-time rate");
Check(delayed.MeasurementTimestamp == 5_000_000 && delayed.Long.Native.Samples == 500, "measurement endpoint");
// The controller's rate facade uses this same read guard. Publication is not event time.
Check(ReferenceEquals(TelemetryFreshness.AtRead(delayed, clock, 2, ProvisionalAge), delayed), "fresh delayed snapshot changed");
clock.Now = 7_000_000;
Near(TelemetryFreshness.AtRead(delayed, clock, 2, ProvisionalAge).Long.Native.PresentsPerSecond, 100,
    "delivery allowance plus publication age at exact freshness boundary");
clock.Now++;
var aged = TelemetryFreshness.AtRead(delayed, clock, 2, ProvisionalAge);
Check(aged.Long.Native.Validity == MeasurementValidity.Stale && aged.Long.Native.PresentsPerSecond == null,
    "young publication hid stale measurement endpoint");
Check(aged.Short.Native.PresentsPerSecond == null && aged.Medium.Output.PresentsPerSecond == null &&
    aged.Long.EffectiveRatio == null, "stale endpoint retained rates or ratio");
Check(aged.Timestamp == delayed.Timestamp && aged.MeasurementTimestamp == delayed.MeasurementTimestamp &&
    aged.Target == delayed.Target, "read guard rewrote measurement provenance");
Near(delayed.Long.Native.PresentsPerSecond, 100, "read guard mutated retained snapshot");
// Republishing old measurements cannot renew their freshness, even with newer accepted events.
var republished = delayed with { Timestamp = clock.Now };
Check(TelemetryFreshness.AtRead(republished, clock, 2, ProvisionalAge).Long.Native.PresentsPerSecond == null,
    "new publication renewed old measurements");
clock.Now = 6_250_000;
Check(TelemetryFreshness.AtRead(delayed, clock, 1, ProvisionalAge).Short.Native.PresentsPerSecond == null,
    "delivery allowance exceeding freshness budget accepted");
a.Add(1, PresentStream.Native, 6_250_000); // duplicate timestamp still before the next publication, accepted
clock.Now = 6_500_000; a.Publish();
a.Add(1, PresentStream.Output, 5_000_000); // late/out-of-order is invalid, never silently zero
Check(a.Publish().Health != TelemetryHealth.Running, "late arrival not invalidated");
a = Make(new(MeasurementDelaySeconds: 1.25));
clock.Now = 6_250_000; a.Publish();
a.Add(1, PresentStream.Native, 4_000_000);
Check(a.Latest.Health == TelemetryHealth.EventLoss, "late first event accepted");

// Time between publication and consumption also ages each stream's last event.
a = Make();
Feed(a, 0, 3100);
Feed(a, 3100, 5000, 0, 5);
var quietNative = a.Publish();
clock.Now = 5_100_000;
Check(TelemetryFreshness.AtRead(quietNative, clock, 2, ProvisionalAge).Long.Native.PresentsPerSecond != null,
    "last-event freshness boundary excluded");
clock.Now++;
var quietRead = TelemetryFreshness.AtRead(quietNative, clock, 2, ProvisionalAge);
Check(quietRead.Long.Native.Validity == MeasurementValidity.Stale && quietRead.Long.Native.PresentsPerSecond == null,
    "last-event age frozen at publication");
Near(quietRead.Long.Output.PresentsPerSecond, 200, "fresh output invalidated with stale native");
Check(quietRead.Long.EffectiveRatio == null && quietNative.Long.EffectiveRatio != null,
    "stale stream retained ratio or mutated original");
a = Make(); Feed(a, 0, 5000);
var noDelay = a.Publish();
clock.Now = 7_000_000;
Near(TelemetryFreshness.AtRead(noDelay, clock, 2, ProvisionalAge).Long.Native.PresentsPerSecond, 100,
    "zero-allowance exact read boundary");
clock.Now++;
Check(TelemetryFreshness.AtRead(noDelay, clock, 2, ProvisionalAge).Long.Native.PresentsPerSecond == null,
    "stalled zero-allowance publication accepted");
clock.Now = 5_250_000;
var quietWindow = a.Publish();
clock.Now = 7_000_001;
Check(TelemetryFreshness.AtRead(quietWindow, clock, 2, ProvisionalAge).Short.Native.Validity == MeasurementValidity.Stale,
    "expired quiet stream remained valid zero");
clock.Now = 4_999_999;
var clockError = TelemetryFreshness.AtRead(noDelay, clock, 2, ProvisionalAge);
Check(clockError.Health == TelemetryHealth.ClockError && clockError.Long.Native.PresentsPerSecond == null,
    "read clock reversal accepted");
clock.Now = 5_000_000;
Check(TelemetryFreshness.AtRead(noDelay with { MeasurementTimestamp = 5_000_001 }, clock, 2, ProvisionalAge).Health == TelemetryHealth.ClockError,
    "future measurement endpoint accepted");
Check(TelemetryFreshness.AtRead(noDelay, new FakeClock { Now = clock.Now, FrequencyValue = 1000 }, 2, ProvisionalAge).Health == TelemetryHealth.ClockError,
    "read clock domain mismatch accepted");
foreach (double invalidAge in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1 })
    Throws(() => TelemetryFreshness.AtRead(noDelay, clock, invalidAge, ProvisionalAge), "invalid read freshness budget");
var failedSnapshot = noDelay with { Health = TelemetryHealth.TraceFailure };
Check(ReferenceEquals(TelemetryFreshness.AtRead(failedSnapshot, clock, 2, ProvisionalAge), failedSnapshot),
    "read freshness hid collection failure");

// Histories never grow, including overload and no snapshot calls for a long interval.
a = Make(new(HistoryCapacity: 16));
Feed(a, 0, 1000, 1, 1);
Check(a.Publish().Health == TelemetryHealth.EventLoss && a.Latest.RetainedEvents <= 32 && a.Latest.DroppedEvents > 0, "history bound");
a = Make();
Feed(a, 0, 60_000);
Check(a.Publish().RetainedEvents <= 1500, "time retention bound");
a = Make();
a.ReportLoss(3, 2);
Check(a.Latest.DroppedEvents == 3 && a.Latest.LostBuffers == 2, "event and buffer loss units mixed");

a = Make();
Feed(a, 0, 10_000, 1, 1); // JIT and fixed storage warmup; no snapshots in the event loop.
long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
for (int ms = 10_001; ms <= 20_000; ms++)
{
    clock.Now = ms * 1000L;
    a.Add(1, PresentStream.Native, clock.Now);
    a.Add(1, PresentStream.Output, clock.Now);
}
Check(GC.GetAllocatedBytesForCurrentThread() == allocatedBefore, "event aggregation allocated per event");

var queue = new PresentEventQueue(16);
for (int i = 0; i < 16; i++) Check(queue.TryWrite(new(1, PresentStream.Native, i)), "queue capacity");
Check(!queue.TryWrite(new()) && queue.Dropped == 1, "queue overflow not reported");
for (int i = 0; i < 16; i++) Check(queue.TryRead(out var e) && e.Timestamp == i, "queue order");
Check(!queue.TryRead(out _), "empty queue");
// Real concurrent producer/consumer check of the SPSC boundary and wraparound.
queue = new PresentEventQueue(64);
var producer = Task.Run(() => {
    for (int i = 0; i < 100_000; i++)
        while (!queue.TryWrite(new(1, PresentStream.Native, i))) Thread.Yield();
});
for (int i = 0; i < 100_000; i++)
{
    PresentEvent e;
    while (!queue.TryRead(out e)) Thread.Yield();
    if (e.Timestamp != i) throw new Exception("concurrent queue corruption");
}
producer.GetAwaiter().GetResult(); passed++;

// One writer publishes while multiple readers retain and inspect immutable snapshots.
a = Make();
using var finished = new CancellationTokenSource();
using var ready = new CountdownEvent(4);
var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() => {
    ready.Signal();
    while (!finished.IsCancellationRequested)
    {
        var s = a.Latest;
        double? rate = s.Short.Native.PresentsPerSecond;
        Thread.Yield();
        if (s.Short.Native.PresentsPerSecond != rate || s.Short.Native.Samples < 0 || s.RetainedEvents > 65536)
            throw new Exception("snapshot mutated or corrupted");
    }
})).ToArray();
ready.Wait();
for (int ms = 1; ms <= 10_000; ms++)
{
    clock.Now = ms * 1000L;
    a.Add(1, PresentStream.Native, clock.Now);
    if (ms % 100 == 0) a.Publish();
}
finished.Cancel(); Task.WaitAll(readers); passed++;

Console.WriteLine($"PASS: {passed} telemetry checks (simulated streams; no Windows/native runtime calls).");
Console.WriteLine($"PASS: {DeliveryChecks.Run()} delivery architecture checks (simulated; no Windows latency evidence).");

sealed class FakeClock : IMonotonicClock
{
    public long Now;
    public long FrequencyValue = 1_000_000;
    public DateTime WallTime;
    public long Frequency => FrequencyValue;
    public long Timestamp => Now;
}
