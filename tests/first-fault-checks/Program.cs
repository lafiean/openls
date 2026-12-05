using System.Reflection;
using System.Runtime.InteropServices;
using OpenLs;
using OpenLs.Telemetry;

int checks = 0;
void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
TargetIdentity Target(long gen = 1) => new(gen, gen, new(10, 100), new(20, 200));
object? Get(object o, string name) => o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(o);
void Set(object o, string name, object? value) => o.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(o, value);
object? Call(object o, string name, params object?[] values) => o.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(o, values);
bool Query(EtwFps fps, uint events = 0, uint log = 0, uint realtime = 0)
{
    var type = typeof(EtwFps).GetNestedType("EVENT_TRACE_PROPERTIES", BindingFlags.NonPublic)!;
    object p = Activator.CreateInstance(type)!;
    foreach (var v in new[] { ("EventsLost", events), ("LogBuffersLost", log), ("RealTimeBuffersLost", realtime), ("BufferSize", 64u), ("MaximumBuffers", 64u) })
        type.GetField(v.Item1)!.SetValue(p, v.Item2);
    return (bool)Call(fps, "ObserveQueryResult", p)!;
}
EtwFps Adapter(bool bind = false)
{
    var fps = new EtwFps(options: new(QueueCapacity: 16), firstFaultDiagnostics: true);
    Set(fps, "_traceHealth", (int)TelemetryHealth.Running);
    fps.SetTarget(new IntPtr(123));
    if (bind)
    {
        var m = (DeliveryMeasurements)Get(fps, "_measurements")!;
        var epoch = fps.FirstFaults!.Begin(1); Set(fps, "_faultEpoch", epoch);
        m.Begin(Target());
        var type = typeof(EtwFps).GetNestedType("Binding", BindingFlags.NonPublic)!;
        Set(fps, "_binding", Activator.CreateInstance(type, 1L, 10, 20, 0L, epoch));
        Set(fps, "_sampledGeneration", 1L);
    }
    return fps;
}
// Production query-result method and failure/snapshot paths, with synthetic raw results.
foreach (bool bind in new[] { false, true })
foreach (int counter in new[] { 0, 1, 2 })
{
    var fps = Adapter(bind);
    Check((bool)Call(fps, "CanBind", Get(fps, "_request"))!, "healthy target binding gate closed");
    Check(Query(fps), "zero-loss query fails");
    Check(fps.FirstFaults!.SessionScope.Read(0) == null && fps.Running, "clean query publishes a fault");
    Check(!Query(fps, counter == 0 ? 1u : 0u, counter == 1 ? 2u : 0u, counter == 2 ? 3u : 0u), "loss query accepted");
    var first = fps.FirstFaults.SessionScope.Read(0)!;
    Check(first.Evidence.Fault.Reason == FaultReason.TraceLoss, "trace cause missing");
    Check(first.Evidence.RawTraceLoss is {} raw && raw.EventsLost == (counter == 0 ? 1u : 0u) && raw.LogBuffersLost == (counter == 1 ? 2u : 0u) && raw.RealTimeBuffersLost == (counter == 2 ? 3u : 0u), "raw counters conflated");
    Check(first.Evidence.BoundGeneration == (bind ? 1L : null), "pre/post binding identity");
    Check(first.Evidence.RequestedGeneration == 1 && first.Evidence.RequestedWindow == 123, "request identity");
    Check(!(bool)Call(fps, "CanBind", Get(fps, "_request"))!, "failed session can rebind");
    Check(!fps.Running && fps.Snapshot.Long.Native.PresentsPerSecond == null && fps.Snapshot.Health == TelemetryHealth.EventLoss, "failed rates visible");
    Check(bind || fps.Snapshot.Target == null, "prebinding target invented");
    Check(Query(fps) && !fps.Running, "zero query cleared failure");
    fps.SetTarget(new IntPtr(123)); Check(fps.RequestedTarget.Generation == 1, "same HWND advances generation");
    fps.SetTarget(new IntPtr(456)); Check(fps.RequestedTarget.Generation == 2 && !fps.Running && fps.Rate(10) == null, "replacement revived session");
    Call(fps, "Fail", "later permission", TelemetryHealth.PermissionFailure, null, 5);
    Check(ReferenceEquals(first, fps.FirstFaults.SessionScope.Read(0)) && fps.FirstFaults.SessionScope.Read(1)!.Evidence.Fault.Reason == FaultReason.PermissionFailure, "later failure overwrote first");
}
// Counter rollback/wrap remain faults. No query result is a recovery command.
foreach (uint value in new[] { uint.MaxValue, 1u, 0u })
{
    var fps = Adapter(); Query(fps, uint.MaxValue); var first = fps.FirstFaults!.SessionScope.Read(0);
    Query(fps, value); Check(!fps.Running && ReferenceEquals(first, fps.FirstFaults.SessionScope.Read(0)), "counter decrease cleared first");
    Check(first!.Evidence.RawTraceLoss!.EventsLost == uint.MaxValue, "counter wrap provenance lost");
}
var startup = new EtwFps(firstFaultDiagnostics: true);
Check(!(bool)Call(startup, "StartFailed", "StartTrace", 5)!, "startup failure accepted");
Check(startup.FirstFaults!.SessionScope.Read(0)!.Evidence.Fault.Reason == FaultReason.PermissionFailure && startup.FirstFaults.SessionScope.Read(0)!.Evidence.Win32Code == 5, "startup permission evidence");
// Direct production failure paths distinguish permission, trace and clock measurements.
foreach (var health in new[] { TelemetryHealth.PermissionFailure, TelemetryHealth.TraceFailure })
{
    var fps = Adapter(); Call(fps, "Fail", "synthetic control result", health, null, 5);
    Check(fps.FirstFaults!.SessionScope.Read(0)!.Evidence.Fault.Reason == (health == TelemetryHealth.PermissionFailure ? FaultReason.PermissionFailure : FaultReason.TraceFailure), "control failure conflated");
}
var clock = new Clock();
List<MeasurementFault> faults = new();
DeliveryMeasurements Make(double holdback = 1.25)
{
    clock.Now = 0; faults.Clear();
    var m = new DeliveryMeasurements(clock, new(HistoryCapacity: 16, MeasurementDelaySeconds: holdback), fault: faults.Add);
    m.Begin(Target()); return m;
}
var m = Make(); clock.Now = 100_000; m.Add(new(1, PresentStream.Native, 80_000, 100_000)); m.Add(new(1, PresentStream.Native, 80_000, 100_000));
Check(faults.Count == 1 && faults[0].Reason == FaultReason.EqualTimestamp && faults[0].AmbiguousEvents == 1 && faults[0].EventQpc == 80_000, "equal key fault details");
Check(m.Latest.Health == TelemetryHealth.EventLoss, "equal timestamps not latched");
m.LossChecked(clock.Now); m.SetHealth(TelemetryHealth.Running); m.Publish(queueBacklog: true);
Check(m.Latest.Health == TelemetryHealth.EventLoss, "query/backlog/Running cleared loss");
m = Make(); clock.Now = 1_500_000; m.Publish(); m.Add(new(1, PresentStream.Native, 100_000, clock.Now));
Check(faults.Single().Reason == FaultReason.LateEvent && faults[0].ConfirmedEndpoint == 250_000 && faults[0].LateEvents == 1, "late behind confirmed endpoint");
m = Make(); clock.Now = 150_000; m.Add(new(1, PresentStream.Native, 1, clock.Now));
Check(faults.Count == 0 && m.Confirmed.Health == TelemetryHealth.Running, "delivery allowance confused with late confirmation");
m = Make(); clock.Now = 100_000; for (int i = 1; i <= 17; i++) m.Add(new(1, PresentStream.Native, i, clock.Now));
Check(faults.Single().Reason == FaultReason.PendingCapacity && faults[0].Occupancy == 16 && faults[0].Capacity == 16, "pending exhaustion");
// Short holdback drains pending without pruning short fast history; isolate fast exhaustion.
m = Make(.01);
for (int i = 1; i <= 17; i++) { clock.Now = i * 1000; m.Add(new(1, PresentStream.Native, clock.Now, clock.Now)); m.Publish(); }
Check(faults.Single().Reason == FaultReason.FastCapacity, "fast exhaustion");
clock.Now = 0; faults.Clear();
var a = new FrameAggregator(clock, new(HistoryCapacity: 16), faults.Add); a.Begin(Target());
for (int i = 1; i <= 17; i++) { clock.Now = i; a.Add(1, PresentStream.Native, i); }
Check(faults.Single().Reason == FaultReason.ConfirmedCapacity && a.Health == TelemetryHealth.EventLoss, "confirmed exhaustion");
m = Make(); clock.Now = 10; m.Add(new(1, PresentStream.Native, 11, 10));
Check(faults.Single().Reason == FaultReason.ClockFailure && m.Latest.Health == TelemetryHealth.ClockError, "future clock fault");
m = Make(); clock.Now = 100; m.Publish(); clock.Now = 99; m.Publish();
Check(faults.Any(x => x.Reason == FaultReason.ClockFailure) && m.Latest.Health == TelemetryHealth.ClockError, "clock reversal");
// Stale generation is rejected before diagnostic fault sites; new epoch has independent loss latch.
m = Make(); m.ReportLoss(1); m.Stop(); m.Begin(Target(2)); clock.Now = 10;
m.Add(new(1, PresentStream.Native, 10, 10));
Check(faults.Count == 0 && m.Publish().Health == TelemetryHealth.Running, "stale generation poisoned new epoch");
m.Add(new(2, PresentStream.Native, 10, 10)); m.Add(new(2, PresentStream.Native, 10, 10));
Check(faults.Single().Reason == FaultReason.EqualTimestamp, "new epoch lost diagnostics");
// Negative deltas still invalidate; accounting clamps, never numeric recovery.
foreach (long delta in new[] { -1L, (long)uint.MaxValue, 0L })
{
    m = Make(); m.ReportLoss(delta, delta); m.SetHealth(TelemetryHealth.Running);
    Check(m.Latest.Health == TelemetryHealth.EventLoss && m.Latest.DroppedEvents == Math.Max(0, delta), "rollback/delta latch");
}
// Synthetic EVENT_RECORD enters the actual callback; no ETW/native engine is executed.
var queued = Adapter(true);
unsafe
{
    byte* record = stackalloc byte[80]; new Span<byte>(record, 80).Clear();
    *(int*)(record + 12) = 10; *(Guid*)(record + 24) = EtwFps.DxgiProvider; *(ushort*)(record + 40) = 42;
    for (int i = 1; i <= 17; i++) { *(long*)(record + 16) = i; Call(queued, "OnEvent", (IntPtr)record); }
}
var queueScope = (FaultScope)Get(queued, "_faultEpoch")!;
Check(queueScope.Read(0)!.Evidence.Fault.Reason == FaultReason.QueueOverflow && queueScope.Read(0)!.Evidence.QueueDepth == 16 && queueScope.Read(0)!.Evidence.QueueDrops == 1, "queue overflow callback evidence");
Check(queued.FirstFaults!.SessionScope.Read(0)!.Evidence.Fault.Reason == FaultReason.QueueOverflow, "session first did not include measurement fault");
Check(queueScope.Read(0)!.Evidence.RawTraceLoss == null, "unqueried counters falsely zero");
// Old callback's captured scope can never be relabeled as the new measurement epoch.
var journal = queued.FirstFaults!; var newer = journal.Begin(2);
var evidence = queueScope.Read(0)!.Evidence;
Parallel.For(0, 1000, i => queueScope.Record(evidence));
Check(newer.Read(0) == null && queueScope.Read(0)!.Evidence.Fault.Reason == FaultReason.QueueOverflow, "old publication mislabeled");
var concurrent = new FaultScope(3);
Parallel.For(0, 1000, i => concurrent.Record(evidence));
Check(concurrent.Count(FaultReason.QueueOverflow) == 1000, "reason counts lost omitted failures");
Check(concurrent.Attempts == 1000 && concurrent.Omitted == 991 && concurrent.Read(0)!.Attempt == 1, "concurrent first publication");
for (int i = 0; i < 9; i++) Check(concurrent.Read(i)!.Attempt == i + 1, "bounded later publication torn");
for (int i = 3; i <= 12; i++) journal.Begin(i);
Check(journal.EvictedEpochs == 4, "epoch retention accounting");
var fresh = Adapter(); Check(fresh.FirstFaults!.Session != queued.FirstFaults!.Session && fresh.FirstFaults.SessionScope.Read(0) == null, "new session contaminated");
Check(FirstFaultDiagnostics.StopEvidence(false, 2, 0, false) == "TargetUnavailable", "missing identity misreported user stop");
Check(FirstFaultDiagnostics.StopEvidence(false, 0, 0, false) == "CoreOffObservedCauseUnknown", "off callback asserted human stop");
Check(FirstFaultDiagnostics.StopEvidence(true, 0, 0, false) == "ExplicitStopRequestedHumanOriginUnverified", "explicit stop unavailable");
Check(FirstFaultDiagnostics.StopEvidence(false, 2, 5, false) == "CallbackError", "callback error asserted human stop");
// Delay first publisher deliberately: later evidence cannot take its slot.
var delayed = new FaultScope(40); long ticket = delayed.Reserve();
delayed.Record(evidence);
Check(delayed.Read(0) == null && delayed.Read(1)!.Attempt == 2, "later reason promoted during stalled first publication");
delayed.Publish(ticket, evidence);
Check(delayed.Read(0)!.Attempt == 1, "reserved first reason not published");
var originalFirst = delayed.Read(0); delayed.Publish(ticket, evidence with { Operation = "overwrite attempt" });
Check(ReferenceEquals(originalFirst, delayed.Read(0)), "first slot overwritten by duplicate publication");
// Output cursor and JSON serializer are the production implementation; worker disabled for deterministic stepping.
var emitted = new List<string>(); var outputFps = Adapter();
using (var output = new FirstFaultOutput(outputFps, emitted.Add, startWorker: false))
{
    output.ObserveStatus(2, 0, 123); Query(outputFps, events: 1);
    Check(emitted.Count == 0, "fault producer called sink synchronously");
    Call(output, "Emit"); Check(emitted.Count(x => x.StartsWith("etw-first-fault: ")) == 1, "first not emitted once");
    using var json = System.Text.Json.JsonDocument.Parse(emitted.First(x => x.StartsWith("etw-first-fault: ")).Split(": ", 2)[1]);
    var data = json.RootElement;
    Check(data.GetProperty("Kind").GetString() == "first" && data.GetProperty("LatestStatusEvidence").GetString() == "TargetUnavailable", "output first/status classification");
    Check(data.GetProperty("Record").GetProperty("Evidence").GetProperty("BoundGeneration").ValueKind == System.Text.Json.JsonValueKind.Null, "unavailable serialized as a value");
    Call(output, "Emit"); Check(emitted.Count(x => x.StartsWith("etw-first-fault: ")) == 1, "first emitted repeatedly");
    output.ObserveStopRequest(); Call(outputFps, "Fail", "later", TelemetryHealth.TraceFailure, null, null);
    Call(output, "Emit");
    Check(emitted.Count(x => x.StartsWith("etw-first-fault: ")) == 2 && emitted.Last().Contains("ExplicitStopRequestedHumanOriginUnverified") && emitted.Last().Contains("\"Kind\":\"later\""), "later/stop evidence lost");
    for (int i = 0; i < 20; i++) Call(outputFps, "Fail", "storm", TelemetryHealth.TraceFailure, null, null);
    Call(output, "Emit");
    Check(emitted.Count(x => x.StartsWith("etw-first-fault: ")) == 9 && emitted.Any(x => x.StartsWith("etw-first-fault-omitted: ")), "output not bounded");
}
var disabled = new EtwFps(); Query(disabled, events: 1);
Check(disabled.FirstFaults == null && disabled.Snapshot.Long.Native.PresentsPerSecond == null, "disabled instrumentation changed fail-closed output");
// Actual callback rejects an old timestamp at the bound start without manufacturing a fault.
var stale = Adapter(true); var btype = typeof(EtwFps).GetNestedType("Binding", BindingFlags.NonPublic)!;
Set(stale, "_binding", Activator.CreateInstance(btype, 1L, 10, 20, 100L, Get(stale, "_faultEpoch")));
unsafe
{
    byte* record = stackalloc byte[80]; new Span<byte>(record, 80).Clear();
    *(int*)(record + 12) = 10; *(Guid*)(record + 24) = EtwFps.DxgiProvider; *(ushort*)(record + 40) = 42;
    *(long*)(record + 16) = 100; Call(stale, "OnEvent", (IntPtr)record);
}
Check(((PresentEventQueue)Get(stale, "_events")!).Count == 0 && ((FaultScope)Get(stale, "_faultEpoch")!).Read(0) == null, "stale callback not discarded");
Console.WriteLine($"PASS: {checks} first-fault checks (production-linked adapter/measurement/queue/journal; no Windows execution)");
sealed class Clock : IMonotonicClock { public long Frequency => 1_000_000; public long Timestamp => Now; public long Now; }
