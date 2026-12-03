using OpenLs.Policy;
using OpenLs.Telemetry;
using OpenLs.Validation;

// Combined telemetry + policy regression checks (INT-002). Deterministic simulation
// of delivery, publication and evaluation; no Windows, ETW, GPU or native calls.

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}
void Throws(Action action, string message)
{
    try { action(); } catch (ArgumentException) { passed++; return; }
    throw new Exception(message);
}

var measurement = new TelemetryOptions(ShortSeconds: .25, MediumSeconds: .5, LongSeconds: 1,
    SnapshotSeconds: .1, StaleSeconds: 2, MeasurementDelaySeconds: 1.25);
var delivery = new DeliveryOptions(ExplicitFlushMilliseconds: 20, DrainMilliseconds: 10,
    ProvisionalPublishMilliseconds: 25, MaximumDeliverySeconds: .1);
// Explicit, independent budgets: confirmed must cover holdback + cadence (R-4);
// provisional protection is separately aged (R-5/D-036).
var settings = new PolicySettings(measurement, 1.5, .1, RecoverySeconds: .3,
    MinimumDwellSeconds: 0, MaximumRecoveryGapSeconds: .2);

// A. Fresh provisional protection overrides older valid confirmed generation, and
// recovery requires genuinely new confirmed evidence after the protective event.
var simulation = new DeliverySimulation(measurement, delivery);
var samples = simulation.Run(settings, new[]
{
    new SimulationPhase(3000, 60, 60, 0),
    new SimulationPhase(2000, 20, 20, 0),
    new SimulationPhase(4000, 60, 60, 0)
});
var firstGenerating = samples.FirstOrDefault(s => s.Mode == PolicyMode.Generating);
Check(firstGenerating is not null && firstGenerating.Milliseconds < 3000, "warmup never generated");
var protection = samples.FirstOrDefault(s => s.Milliseconds > 3000 && s.Reason == PolicyReason.ProvisionalProtection);
Check(protection is not null, "no provisional protection after the simulated drop");
Check(protection!.Milliseconds - 3000 <= 250, "simulated protective response exceeded 250 ms");
Check(protection.ConfirmedNativeFps >= 45, "protection did not override still-valid confirmed evidence");
Check(protection.ProvisionalNativeFps < 40, "protection fired without a provisional floor breach");
Check(protection.RequestedOutputFps == null, "provisional protection requested an output target");
Check(samples.Where(s => s.Milliseconds > protection.Milliseconds && s.Milliseconds < 5000)
    .All(s => s.Mode != PolicyMode.Generating), "generation resumed during the protective event");
Check(samples.Where(s => s.Milliseconds > protection.Milliseconds && s.Milliseconds < 5000)
    .All(s => s.RequestedOutputFps == null), "provisional data produced an output target");
var recovery = samples.FirstOrDefault(s => s.Milliseconds > 5000 && s.Mode == PolicyMode.Generating);
Check(recovery is not null, "no recovery after the native rate was restored");
Check(recovery!.Milliseconds - 5000 >= 1250, "recovery ignored the structural confirmed holdback");
Check(recovery.Milliseconds - 5000 <= 2500, "recovery exceeded holdback + persistence + cadence");
Check(recovery.RequestedOutputFps is > 0, "recovery did not request an output target");

// B. Repeated reads of the same snapshot (overlapping provisional windows) never
// complete recovery, even while the snapshot remains within its confirmed budget.
var frozen = protection.Snapshot;
var frozenClock = new SimulationClock { Now = frozen.Timestamp };
var frozenState = new PolicyState();
bool recoveredFromRepeats = false;
for (int i = 0; i < 100; i++)
{
    frozenClock.Now = frozen.Timestamp + i * 10_000;
    var decision = ResponsivenessPolicy.Evaluate(settings, frozenState, frozen, frozenClock,
        UserIntent.Running, simulation.Target);
    frozenState = decision.State;
    recoveredFromRepeats |= frozenState.Mode == PolicyMode.Generating;
}
Check(!recoveredFromRepeats, "repeated snapshots completed recovery");

// C. Manual stop clears the protection anchor and still needs recovery evidence.
var stopped = ResponsivenessPolicy.Evaluate(settings, frozenState, frozen, frozenClock,
    UserIntent.Stopped, simulation.Target);
Check(stopped.State.Mode == PolicyMode.Stopped && stopped.RequestedOutputFps == null,
    "manual stop lost precedence over provisional protection");
var resumed = ResponsivenessPolicy.Evaluate(settings, stopped.State, frozen, frozenClock,
    UserIntent.Running, simulation.Target);
Check(resumed.State.Mode != PolicyMode.Generating, "resume skipped recovery evidence");

// D. Delayed delivery is unavailable telemetry, never a low-FPS measurement.
var quickMeasurement = new TelemetryOptions(SnapshotSeconds: .1);
var quickSettings = new PolicySettings(quickMeasurement, .2, .1, RecoverySeconds: .2,
    MinimumDwellSeconds: 0, MaximumRecoveryGapSeconds: .2);
var lossy = new DeliverySimulation(quickMeasurement, new DeliveryOptions(MaximumDeliverySeconds: .1));
var lossySamples = lossy.Run(quickSettings, new[]
{
    new SimulationPhase(2000, 60, 60, 250),
    new SimulationPhase(1000, 20, 20, 250)
});
Check(lossy.Flow.Latest.Health != TelemetryHealth.Running, "late delivery did not fail closed");
Check(lossy.Flow.Latest.Short.Native.PresentsPerSecond == null, "undelivered records produced a confirmed rate");
Check(lossy.Flow.Latest.Provisional!.Native.PresentsPerSecond == null, "undelivered records produced a provisional rate");
Check(lossySamples.All(s => s.Reason != PolicyReason.BelowNativeFloor), "missing telemetry was reported as low FPS");
Check(lossySamples.All(s => s.Snapshot.Short.Native.PresentsPerSecond is null), "failed collection exposed a numeric rate");
Check(lossySamples[^1].Mode != PolicyMode.Generating, "failed collection generated");

// E. Genuine low FPS and genuine zero activity stay distinct from unavailable data.
var low = new DeliverySimulation(quickMeasurement, new DeliveryOptions());
var lowSamples = low.Run(quickSettings, new[]
{
    new SimulationPhase(1500, 60, 60, 0),
    new SimulationPhase(1000, 20, 20, 0)
});
var lowEvidence = lowSamples.Where(s => s.Milliseconds > 1800).ToList();
Check(lowEvidence.Count > 0 && lowEvidence.All(s =>
        s.Snapshot.Short.Native.Validity == MeasurementValidity.Valid &&
        s.Snapshot.Short.Native.PresentsPerSecond is <= 25),
    "genuine low FPS did not remain a valid measurement");
Check(lowEvidence.All(s => s.Mode == PolicyMode.Bypassed &&
        s.Reason is PolicyReason.BelowNativeFloor or PolicyReason.ProvisionalProtection),
    "genuine low FPS did not protect");
var silent = new DeliverySimulation(quickMeasurement, new DeliveryOptions());
var silentSettings = quickSettings with { MaximumMeasurementAgeSeconds = .4 };
var silentSamples = silent.Run(silentSettings, new[]
{
    new SimulationPhase(1000, 60, 60, 0),
    new SimulationPhase(1500, 0, 0, 0)
});
var zeroSample = silentSamples.FirstOrDefault(s =>
    s.Snapshot.Short.Native.Validity == MeasurementValidity.ZeroActivity);
Check(zeroSample is not null, "valid zero activity lost its explicit validity");
Check(zeroSample!.Reason == PolicyReason.BelowNativeFloor, "valid zero activity was not a low-FPS protection");
Check(zeroSample.Snapshot.Short.Native.PresentsPerSecond == 0, "valid zero activity lost its numeric zero");

// F. Trace failure is unavailable telemetry and faults the provisional view.
var failed = new DeliverySimulation(quickMeasurement, new DeliveryOptions());
failed.Run(quickSettings, new[] { new SimulationPhase(1000, 60, 60, 0) });
failed.Flow.SetHealth(TelemetryHealth.TraceFailure);
var failedDecision = ResponsivenessPolicy.Evaluate(quickSettings, new PolicyState(), failed.Flow.Latest,
    failed.Clock, UserIntent.Running, failed.Target);
Check(failedDecision.Reason == PolicyReason.TelemetryUnavailable, "trace failure became a numeric decision");
Check(failed.Flow.Latest.Provisional!.Native.Status == ProvisionalStatus.Fault,
    "trace failure left the provisional view available");

// G. Configuration contracts: structural holdback (R-3/R-4), flush ownership (R-6),
// stale/validity compatibility (review) and the explicit provisional budget (R-5).
Throws(() => new PolicySettings(measurement, 1.34, .1).Validate(), "R-4 structurally bypassed budget accepted");
new PolicySettings(measurement, 1.35, .1).Validate(); passed++;
new DeliveryOptions(ExplicitFlushMilliseconds: 0).Validate(measurement); passed++;
new DeliveryOptions(ExplicitFlushMilliseconds: 0, MaximumDeliverySeconds: 1).Validate(measurement); passed++;
new DeliveryOptions(MaximumDeliverySeconds: .1).Validate(measurement); passed++;
Throws(() => TelemetryFreshness.AtRead(frozen, new SimulationClock { Now = frozen.Timestamp }, 2, 0),
    "R-5 silent provisional budget accepted");
// The validity horizon must cover holdback + cadence, and the decision budget must
// fit inside that horizon; an explicit bypass-only configuration stays valid.
Throws(() => new PolicySettings(measurement with { StaleSeconds = 1.34 }, 1.5, .1).Validate(),
    "always-stale confirmed configuration accepted");
new PolicySettings(measurement with { StaleSeconds = 1.35 }, 1.35, .1).Validate(); passed++;
Throws(() => new PolicySettings(measurement, 2.1, .1).Validate(), "decision budget beyond validity horizon accepted");
new PolicySettings(measurement, 2, .1).Validate(); passed++;
new PolicySettings(quickMeasurement, .2, .075, MaximumEffectiveMultiplier: 1).Validate(); passed++;

// H. Automatic-only delivery is accepted and stays confirmed-only end to end.
var automatic = new DeliverySimulation(measurement, new DeliveryOptions(ExplicitFlushMilliseconds: 0));
var automaticSamples = automatic.Run(settings, new[]
{
    new SimulationPhase(3000, 60, 60, 0),
    new SimulationPhase(2000, 20, 20, 0),
    new SimulationPhase(3000, 60, 60, 0)
});
Check(automatic.Flow.Latest.Provisional!.Native.Status == ProvisionalStatus.AutomaticOnly,
    "automatic-only simulation claimed a provisional mode");
Check(automaticSamples.All(s => s.ProvisionalNativeFps is null), "automatic-only simulation exposed a fast rate");
Check(automaticSamples.All(s => s.Reason != PolicyReason.ProvisionalProtection),
    "automatic-only simulation used provisional protection");
Check(automaticSamples.Any(s => s.Reason == PolicyReason.BelowNativeFloor),
    "automatic-only confirmed protection never fired");

Console.WriteLine($"PASS: {passed} combined telemetry/policy checks (deterministic simulation; no Windows/native calls).");
