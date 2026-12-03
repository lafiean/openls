using OpenLs.Policy;
using OpenLs.Telemetry;

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}
void Near(double? actual, double expected, string message) =>
    Check(actual is double value && Math.Abs(value - expected) < 1e-8, message);
void Throws(PolicySettings settings)
{
    try { settings.Validate(); } catch (ArgumentException) { passed++; return; }
    throw new Exception("Invalid settings accepted: " + settings);
}
var telemetry = new TelemetryOptions(.25, .5, 1, .1, 2);
// The provisional protection budget is explicit and independent of the confirmed
// age budget and of the (here zero) confirmed holdback (D-036/R-5).
var settings = new PolicySettings(telemetry, .2, .075, RecoverySeconds: .3, MinimumDwellSeconds: 0,
    MaximumRecoveryGapSeconds: .2);
var clock = new FakeClock();
var target = new TargetIdentity(1, 10, new(10, 100), new(20, 200));
TelemetrySnapshot Snapshot(double rate, double end = 10, double delay = 0)
{
    var stream = new StreamMeasurement(rate, (int)(rate * .25), .25, 1, delay + .01,
        rate == 0 ? MeasurementValidity.ZeroActivity : MeasurementValidity.Valid, Attribution.ProcessAggregate, null);
    var shortWindow = new WindowMeasurement(.25, stream, stream, rate > 0 ? 1 : null);
    return new((long)((end + delay) * clock.Frequency), (long)(end * clock.Frequency), clock.Frequency,
        target, TelemetryHealth.Running, shortWindow,
        shortWindow with { Seconds = .5, Native = stream with { CoverageSeconds = .5 } },
        shortWindow with { Seconds = 1, Native = stream with { CoverageSeconds = 1 } }, 0, 0, 0, 100);
}
PolicyDecision Evaluate(TelemetrySnapshot s, PolicyState? state = null, PolicySettings? options = null,
    UserIntent intent = UserIntent.Running, TargetIdentity? expected = null, double readDelay = 0)
{
    clock.Now = s.Timestamp + (long)(readDelay * clock.Frequency);
    return ResponsivenessPolicy.Evaluate(options ?? settings, state ?? new(), s, clock, intent, expected ?? target);
}
// Provisional input is separately aged and can only ever protect. Publication age is
// measured from the snapshot instant so the read guard sees exactly that age.
TelemetrySnapshot WithFast(TelemetrySnapshot s, double? rate,
    ProvisionalStatus status = ProvisionalStatus.Available, double publicationAge = 0, double lossAge = .01)
{
    long ts = s.Timestamp - (long)(publicationAge * clock.Frequency);
    var stream = new ProvisionalStream(rate, rate is null ? 0 : (int)(rate.Value * .25),
        Attribution.ProcessAggregate, .01, status);
    return s with
    {
        Provisional = new(ts, ts, .25,
            rate is null ? MeasurementConfidence.Unavailable : MeasurementConfidence.Provisional,
            stream, stream with { PresentsPerSecond = null, Status = ProvisionalStatus.Unsupported },
            .01, lossAge, 0, 0, 0, 0)
    };
}
var instant = settings with { RecoverySeconds = 0 };

// Complete immutable configuration: bounded finite values, relationships and enums.
foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1, 61 })
    Throws(settings with { MaximumMeasurementAgeSeconds = bad });
foreach (double bad in new[] { double.NaN, double.PositiveInfinity, 0, -1, 1001 })
    Throws(settings with { TargetFps = bad });
foreach (double bad in new[] { double.NaN, double.NegativeInfinity, .5, 11 })
    Throws(settings with { MaximumEffectiveMultiplier = bad });
Throws(settings with { MinimumNativeFps = 0 });
Throws(settings with { MinimumNativeFps = 145 });
Throws(settings with { LowRecoveryMarginFps = 100 });
Throws(settings with { SaturationRecoveryMarginFps = double.NaN });
Throws(settings with { RecoverySeconds = -1 });
Throws(settings with { MinimumDwellSeconds = double.PositiveInfinity });
Throws(settings with { MaximumRecoveryGapSeconds = .01 });
Throws(settings with { Window = (AveragingWindow)99 });
Throws(settings with { Telemetry = telemetry with { MeasurementDelaySeconds = double.NaN } });
// Fractional policy caps are calculations, never accepted native multiplier values.
Near(Evaluate(Snapshot(60), options: instant with { MaximumEffectiveMultiplier = 1.5 }).RequestedOutputFps, 90, "fractional request cap");
Near(Evaluate(Snapshot(60), options: instant).RequestedOutputFps, 120, "cap request");
Near(Evaluate(Snapshot(100), options: instant).RequestedOutputFps, 144, "target limit");
Check(Evaluate(Snapshot(60), options: instant with { MaximumEffectiveMultiplier = 1 }).Reason == PolicyReason.MultiplierOne, "cap one bypass");
var active = Evaluate(Snapshot(60), options: instant).State;
Check(Evaluate(Snapshot(39.99), active, instant).Reason == PolicyReason.BelowNativeFloor, "protective drop");
Check(Evaluate(Snapshot(40), active, instant).State.Mode == PolicyMode.Generating, "exact native floor");
Check(Evaluate(Snapshot(44.99), options: instant).Reason == PolicyReason.RecoveryBand, "low recovery band");
Check(Evaluate(Snapshot(45), options: instant).State.Mode == PolicyMode.Generating, "inclusive recovery floor");
Check(Evaluate(Snapshot(139), options: instant).Reason == PolicyReason.RecoveryBand, "exclusive saturation recovery");
Check(Evaluate(Snapshot(138.99), options: instant).State.Mode == PolicyMode.Generating, "below saturation band");
Check(Evaluate(Snapshot(144), active, instant).Reason == PolicyReason.NativeSufficient, "native target bypass");
Near(Evaluate(Snapshot(50, 10.1), active, instant).RequestedOutputFps, 100, "recalculate while generating");

// Measurement validity and latency suitability remain independent and immutable.
var delayed = Snapshot(60, delay: 1.25);
var tooOld = Evaluate(delayed, options: instant);
Check(tooOld.Measurement.Validity == MeasurementValidity.Valid && !tooOld.Measurement.Suitable &&
    tooOld.Reason == PolicyReason.MeasurementTooOld, "valid delayed evidence used for protection");
Near(delayed.Short.Native.PresentsPerSecond, 60, "stored measurement mutated");
Near(tooOld.Measurement.EndpointAgeSeconds, 1.25, "delivery allowance age");
Near(tooOld.Measurement.OldestEvidenceAgeSeconds, 1.5, "lookback omitted");
Check(Evaluate(delayed, options: instant with { MaximumMeasurementAgeSeconds = 1.5 }).State.Mode == PolicyMode.Generating,
    "age budget not configurable");
Check(Evaluate(delayed, options: instant, readDelay: .750001).Measurement.Validity == MeasurementValidity.Stale,
    "reviewed read-time guard lost");
var boundary = Snapshot(60) with { Short = Snapshot(60).Short with
    { Native = Snapshot(60).Short.Native with { LastEventAgeSeconds = 0 } } };
Check(Evaluate(boundary, options: instant, readDelay: .2).State.Mode == PolicyMode.Generating, "exact age boundary rejected");
Check(Evaluate(boundary, options: instant, readDelay: .200001).Reason == PolicyReason.MeasurementTooOld, "age boundary exceeded");
var oldEvent = Snapshot(60) with { Short = Snapshot(60).Short with
    { Native = Snapshot(60).Short.Native with { LastEventAgeSeconds = .21 } } };
Check(Evaluate(oldEvent, options: instant).Reason == PolicyReason.MeasurementTooOld, "last-event age ignored");
Check(Evaluate(Snapshot(60), options: instant, readDelay: 2.001).Measurement.Validity == MeasurementValidity.Stale, "stalled publication");
var republished = Snapshot(60) with { Timestamp = 11_250_000 };
Check(Evaluate(republished, options: instant).Reason == PolicyReason.MeasurementTooOld, "republished old interval rejuvenated");
foreach (MeasurementValidity invalid in Enum.GetValues<MeasurementValidity>().Where(v => v is not (MeasurementValidity.Valid or MeasurementValidity.ZeroActivity)))
{
    var s = Snapshot(60);
    s = s with { Short = s.Short with { Native = s.Short.Native with { Validity = invalid, PresentsPerSecond = null } } };
    Check(Evaluate(s, active, instant).Reason == PolicyReason.TelemetryUnavailable, "invalid telemetry became zero FPS: " + invalid);
}
Check(Evaluate(Snapshot(0), active, instant).Reason == PolicyReason.BelowNativeFloor, "valid zero activity");
Check(Evaluate(Snapshot(60) with { Health = TelemetryHealth.TraceFailure }, active, instant).Reason == PolicyReason.TelemetryUnavailable, "trace failure");
Check(Evaluate(Snapshot(60) with { Frequency = 2 }, active, instant).Reason == PolicyReason.ClockError, "clock domain mismatch");
Check(Evaluate(Snapshot(60, 9), active, instant).Reason == PolicyReason.ClockError, "clock reversal");
var regressedEndpoint = Snapshot(60, 10.1) with { MeasurementTimestamp = 9_990_000 };
Check(Evaluate(regressedEndpoint, active, instant).Reason == PolicyReason.TelemetryUnavailable, "regressing endpoint with fresh publication accepted");
var mixedWindows = Snapshot(60) with { Medium = Snapshot(20).Medium, Long = Snapshot(144).Long };
Check(Evaluate(mixedWindows, options: instant with { Window = AveragingWindow.Medium }).Reason == PolicyReason.BelowNativeFloor, "medium window selection");
Check(Evaluate(mixedWindows, options: instant with { Window = AveragingWindow.Long }).Reason == PolicyReason.NativeSufficient, "long window selection");
Near(Evaluate(mixedWindows, options: instant with { Window = AveragingWindow.Long }).Measurement.OldestEvidenceAgeSeconds, 1, "long lookback reporting");
var wrongWindow = Snapshot(60) with { Short = Snapshot(60).Short with { Seconds = 5 } };
Check(Evaluate(wrongWindow, options: instant).Reason == PolicyReason.TelemetryUnavailable, "configured window mismatch");

// Repeated observations/publications cannot satisfy event-time persistence.
var first = Snapshot(60);
var waiting = Evaluate(first);
for (int i = 1; i <= 15; i++)
{
    waiting = Evaluate(first, waiting.State, readDelay: i * .01);
    Check(waiting.Reason == PolicyReason.RecoveryPending, "repeated read advanced persistence");
}
for (int i = 1; i <= 3; i++)
{
    var renewed = first with { Timestamp = first.Timestamp + 150_000 + i * 10_000 };
    waiting = Evaluate(renewed, waiting.State);
    Check(waiting.Reason == PolicyReason.RecoveryPending, "republication advanced persistence");
}
waiting = Evaluate(Snapshot(60, 10.2), waiting.State);
Check(waiting.Reason == PolicyReason.RecoveryPending, "early recovery");
waiting = Evaluate(Snapshot(60, 10.3), waiting.State);
Check(waiting.State.Mode == PolicyMode.Generating, "exact event-time persistence");
var repeatBudget = settings with { MaximumMeasurementAgeSeconds = 1.5 };
var repeated = Evaluate(first, options: repeatBudget);
for (int i = 1; i <= 80; i++)
{
    repeated = Evaluate(first, repeated.State, repeatBudget, readDelay: i * .01);
    Check(repeated.Reason == PolicyReason.RecoveryPending, "wall-clock reads satisfied event-time recovery");
}
for (int i = 1; i <= 3; i++)
{
    var renewed = first with { Timestamp = first.Timestamp + 800_000 + i * 10_000 };
    repeated = Evaluate(renewed, repeated.State, repeatBudget);
    Check(repeated.Reason == PolicyReason.RecoveryPending, "publication time satisfied event-time recovery");
}
for (int i = 1; i <= 3; i++)
    repeated = Evaluate(Snapshot(60, 10 + i * .1, .8), repeated.State, repeatBudget);
Check(repeated.State.Mode == PolicyMode.Generating, "advancing delayed evidence failed recovery");
var frozenOptions = repeatBudget with { Window = AveragingWindow.Long };
var frozen = Evaluate(first, options: frozenOptions);
for (int i = 1; i <= 5; i++)
{
    var noNewEvents = Snapshot(60, 10 + i * .1);
    noNewEvents = noNewEvents with { Long = noNewEvents.Long with
        { Native = noNewEvents.Long.Native with { LastEventAgeSeconds = .01 + i * .1 } } };
    frozen = Evaluate(noNewEvents, frozen.State, frozenOptions);
    Check(frozen.Reason == PolicyReason.RecoveryPending, "advancing endpoint reused the same native activity");
}
var gap = Evaluate(Snapshot(60, 10.5), Evaluate(first).State);
Check(gap.Reason == PolicyReason.RecoveryPending, "gap counted as continuous evidence");
Check(Evaluate(Snapshot(60, 10.1), gap.State).Reason == PolicyReason.ClockError, "older observation accepted");
var interrupted = Evaluate(Snapshot(30, 10.1), Evaluate(first).State);
Check(Evaluate(Snapshot(60, 10.2), interrupted.State).Reason == PolicyReason.RecoveryPending, "transient drop retained recovery evidence");
var staleWaiting = Evaluate(first, Evaluate(first).State, readDelay: .21);
Check(Evaluate(Snapshot(60, 10.3), staleWaiting.State).Reason == PolicyReason.RecoveryPending, "unsuitable observation retained recovery evidence");
var dwell = instant with { MinimumDwellSeconds = 1 };
var dwelling = Evaluate(first, options: dwell);
Check(dwelling.Reason == PolicyReason.MinimumDwell, "dwell skipped");
for (int i = 1; i <= 10; i++) dwelling = Evaluate(Snapshot(60, 10 + i * .1), dwelling.State, dwell);
Check(dwelling.State.Mode == PolicyMode.Generating, "exact dwell boundary");
Check(Evaluate(Snapshot(20, 11.1), dwelling.State, dwell).Reason == PolicyReason.BelowNativeFloor, "protection blocked by dwell");
var dwellRecovery = repeatBudget with { MinimumDwellSeconds = 1, RecoverySeconds = .2 };
var metEvidence = Evaluate(first, options: dwellRecovery);
metEvidence = Evaluate(Snapshot(60, 10.1), metEvidence.State, dwellRecovery);
metEvidence = Evaluate(Snapshot(60, 10.2), metEvidence.State, dwellRecovery);
Check(metEvidence.Reason == PolicyReason.MinimumDwell, "evidence completed before dwell");
Check(Evaluate(Snapshot(60, 10.2), metEvidence.State, dwellRecovery, readDelay: .9).Reason == PolicyReason.RecoveryPending,
    "replaying sufficient old evidence completed dwell recovery");
var stopped = Evaluate(Snapshot(60), active, instant, UserIntent.Stopped);
Check(stopped.State.Mode == PolicyMode.Stopped && stopped.RequestedOutputFps == null, "manual stop precedence");
Check(Evaluate(Snapshot(60), active, instant, UserIntent.Paused).State.Mode == PolicyMode.Paused, "paused state");
Check(Evaluate(Snapshot(60, 11), stopped.State, settings).Reason == PolicyReason.RecoveryPending, "resume skipped recovery");
Check(Evaluate(Snapshot(60, 11), waiting.State, settings with { TargetFps = 165 }).Reason == PolicyReason.RecoveryPending, "settings retained recovery evidence");
Check(Evaluate(Snapshot(60), active, instant, expected: target with { Generation = 2 }).Reason == PolicyReason.TelemetryUnavailable, "target identity mismatch");
var replacement = Snapshot(60, 11.1) with { Target = target with { Generation = 2 } };
Check(Evaluate(replacement, waiting.State, settings, expected: replacement.Target).Reason == PolicyReason.RecoveryPending, "replacement retained evidence");

// D-036 protective precedence: a fresh provisional observation may protect even
// over older valid confirmed evidence, but it never generates, recovers or raises a
// target. Recovery after a protective event needs genuinely new confirmed evidence.
var fastDrop = Evaluate(WithFast(Snapshot(60), 20), active, instant);
Check(fastDrop.State.Mode == PolicyMode.Bypassed && fastDrop.Reason == PolicyReason.ProvisionalProtection,
    "fresh provisional drop did not protect over valid confirmed generation");
Check(fastDrop.RequestedOutputFps == null, "provisional protection requested an output target");
Check(fastDrop.Measurement.ProvisionalFresh && fastDrop.Measurement.ProvisionalProtective &&
    fastDrop.Measurement.ProvisionalNativeFps == 20, "provisional assessment not reported");
var severe = Evaluate(WithFast(Snapshot(60), 5), active, instant);
Check(severe.Reason == PolicyReason.ProvisionalProtection && severe.State.Mode == PolicyMode.Bypassed,
    "severe provisional drop during generation did not protect");
// Provisional evidence cannot rescue an unavailable or genuinely low confirmed state.
Check(Evaluate(WithFast(Snapshot(20), 100), active, instant).Reason == PolicyReason.BelowNativeFloor,
    "provisional data overrode a confirmed native-floor breach");
var unavailable = Snapshot(60) with
{
    Short = Snapshot(60).Short with
    { Native = Snapshot(60).Short.Native with { Validity = MeasurementValidity.EventLoss, PresentsPerSecond = null } }
};
Check(Evaluate(WithFast(unavailable, 100), active, instant).Reason == PolicyReason.TelemetryUnavailable,
    "provisional data authorized generation on unavailable telemetry");
Near(Evaluate(WithFast(Snapshot(60), 100), active, instant).RequestedOutputFps, 120,
    "provisional rate changed the confirmed target");
// Freshness is explicit: stale or uncertain provisional evidence is ignored.
var staleFast = Evaluate(WithFast(Snapshot(60), 20, publicationAge: .1), active, instant);
Check(staleFast.State.Mode == PolicyMode.Generating && !staleFast.Measurement.ProvisionalFresh,
    "stale provisional observation protected");
Check(Evaluate(WithFast(Snapshot(60), 20, lossAge: .5), active, instant).State.Mode == PolicyMode.Generating,
    "stale loss check left provisional protection active");
Check(Evaluate(WithFast(Snapshot(60), 20, ProvisionalStatus.DeliveryUncertain), active, instant).State.Mode ==
    PolicyMode.Generating, "delivery-uncertain provisional observation protected");
Check(Evaluate(WithFast(Snapshot(60), 20) with { Health = TelemetryHealth.TraceFailure }, active, instant).State.Mode ==
    PolicyMode.Bypassed, "trace failure became provisional protection");
// Protection anchors recovery to post-event confirmed evidence.
var protectedDecision = Evaluate(WithFast(Snapshot(60), 20), active);
Check(protectedDecision.Reason == PolicyReason.ProvisionalProtection, "protection did not latch");
Check(Evaluate(Snapshot(60, 10.05), protectedDecision.State).Reason == PolicyReason.RecoveryPending,
    "post-event confirmed evidence was ignored");
var preEvent = Snapshot(60, 10.05) with
{
    Short = Snapshot(60, 10.05).Short with
    { Native = Snapshot(60, 10.05).Short.Native with { LastEventAgeSeconds = .06 } }
};
Check(Evaluate(preEvent, protectedDecision.State).Reason == PolicyReason.ProtectionRecoveryPending,
    "pre-event native activity completed recovery");
Check(Evaluate(Snapshot(60, 10), protectedDecision.State).Reason == PolicyReason.ProtectionRecoveryPending,
    "unadvanced endpoint completed recovery");
var anchored = protectedDecision.State;
for (int i = 1; i <= 20; i++)
{
    var repeatedRead = Evaluate(WithFast(Snapshot(60), 60), anchored, readDelay: i * .002);
    Check(repeatedRead.State.Mode == PolicyMode.Bypassed, "repeated post-protection read recovered");
    Check(repeatedRead.Reason is PolicyReason.ProtectionRecoveryPending or PolicyReason.TelemetryUnavailable,
        "repeated post-protection read changed evidence: " + repeatedRead.Reason);
}
var recoveredAfterProtection = anchored;
foreach (double end in new[] { 10.05, 10.15, 10.25, 10.35 })
    recoveredAfterProtection = Evaluate(Snapshot(60, end), recoveredAfterProtection).State;
Check(recoveredAfterProtection.Mode == PolicyMode.Generating,
    "new confirmed evidence after protection did not recover");
// Oscillating provisional evidence may re-anchor protection but never generates; the
// latch moves only forward, so recovery still needs confirmed evidence after the last
// protective observation.
var oscillation = protectedDecision.State;
for (int i = 1; i <= 12; i++)
{
    oscillation = Evaluate(WithFast(Snapshot(60), i % 2 == 0 ? 20 : 60), oscillation, readDelay: i * .005).State;
    Check(oscillation.Mode == PolicyMode.Bypassed, "provisional oscillation generated");
}
var oscillationRecovered = oscillation;
foreach (double end in new[] { 10.1, 10.2, 10.3, 10.4 })
    oscillationRecovered = Evaluate(Snapshot(60, end), oscillationRecovered).State;
Check(oscillationRecovered.Mode == PolicyMode.Generating, "oscillation recovery never completed");
// Manual stop and settings epochs invalidate the protection anchor (D-006).
var stoppedProtection = Evaluate(WithFast(Snapshot(60), 20), protectedDecision.State, instant, UserIntent.Stopped);
Check(stoppedProtection.State.Mode == PolicyMode.Stopped, "stop lost precedence over protection");
Check(Evaluate(Snapshot(60, 10.1), stoppedProtection.State, instant).State.Mode == PolicyMode.Generating,
    "manual stop retained a protection anchor");
Check(Evaluate(Snapshot(60, 10.2), protectedDecision.State, instant with { TargetFps = 165 }).State.Mode ==
    PolicyMode.Generating, "settings change retained a protection anchor");
// R-4: a confirmed budget that cannot cover holdback + cadence is rejected; the
// minimum legal budget is accepted. R-5: the provisional budget is explicit.
var structural = new TelemetryOptions(MeasurementDelaySeconds: 1.25);
Throws(new PolicySettings(structural, 1.34, .1));
new PolicySettings(structural, 1.35, .1).Validate(); passed++;
foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 0, -1, 61 })
    Throws(settings with { MaximumProvisionalAgeSeconds = bad });
try { TelemetryFreshness.AtRead(Snapshot(60), clock, 2, 0); throw new Exception("zero provisional budget accepted"); }
catch (ArgumentOutOfRangeException) { passed++; }

// Review correction: the policy budget must be compatible with the measurement
// validity horizon. A horizon that cannot cover holdback + cadence makes every
// measurement stale before it can be read; a decision budget beyond the horizon can
// never apply. Both are rejected. Explicit bypass-only settings and documented
// long-window diagnostics remain valid.
var tooStale = structural with { StaleSeconds = 1.3 };
Throws(new PolicySettings(tooStale, 1.5, .1));
new PolicySettings(tooStale with { StaleSeconds = 1.35 }, 1.35, .1).Validate(); passed++;
Throws(settings with { MaximumMeasurementAgeSeconds = 2.1 });
new PolicySettings(telemetry, 2, .075).Validate(); passed++;
new PolicySettings(telemetry, .2, .075, MaximumEffectiveMultiplier: 1).Validate(); passed++;
Check(Evaluate(Snapshot(60), options: instant with { MaximumEffectiveMultiplier = 1 }).Reason ==
    PolicyReason.MultiplierOne, "explicit bypass-only configuration was not honored");
new PolicySettings(new TelemetryOptions(ShortSeconds: .25, MediumSeconds: 1, LongSeconds: 5,
    SnapshotSeconds: .1, StaleSeconds: 5, MeasurementDelaySeconds: 1.25), 1.5, .1,
    Window: AveragingWindow.Long).Validate(); passed++;

// Review correction: the protection anchor is the provisional publication's evidence
// time, not the evaluation time. Repeated reads of one publication cannot advance it,
// while a new protective publication does.
var anchorProtection = Evaluate(WithFast(Snapshot(60), 20), active);
Check(anchorProtection.Reason == PolicyReason.ProvisionalProtection, "anchor setup did not protect");
var repeatedAnchor = anchorProtection.State;
for (int i = 1; i <= 20; i++)
    repeatedAnchor = Evaluate(WithFast(Snapshot(60), 20), repeatedAnchor, readDelay: i * .002).State;
var postEvidence = Snapshot(60, 10.05) with
{
    Short = Snapshot(60, 10.05).Short with
    { Native = Snapshot(60, 10.05).Short.Native with { LastEventAgeSeconds = .04 } }
};
Check(Evaluate(postEvidence, repeatedAnchor).Reason == PolicyReason.RecoveryPending,
    "repeated evaluation advanced the protection anchor without new provisional evidence");
var newProtection = Evaluate(WithFast(Snapshot(60) with
{ Timestamp = (long)(10.05 * clock.Frequency) }, 20), anchorProtection.State);
Check(newProtection.Reason == PolicyReason.ProvisionalProtection, "new protective publication not accepted");
Check(Evaluate(postEvidence, newProtection.State).Reason == PolicyReason.ProtectionRecoveryPending,
    "new protective publication did not advance the protection anchor");

// Overlapping pre/post-protection windows: the last native activity must post-date
// the anchor even when the window itself straddles it.
var mixedWindow = Snapshot(60, 10.1) with
{
    Short = Snapshot(60, 10.1).Short with
    { Native = Snapshot(60, 10.1).Short.Native with { LastEventAgeSeconds = .05 } }
};
Check(Evaluate(mixedWindow, anchorProtection.State).Reason == PolicyReason.RecoveryPending,
    "post-anchor activity in an overlapping window was ignored");
var staleTail = Snapshot(60, 10.1) with
{
    Short = Snapshot(60, 10.1).Short with
    { Native = Snapshot(60, 10.1).Short.Native with { LastEventAgeSeconds = .11 } }
};
Check(Evaluate(staleTail, anchorProtection.State).Reason == PolicyReason.ProtectionRecoveryPending,
    "pre-anchor activity in an overlapping window completed recovery");

// Long averaging windows keep the same evidence rule: a long lookback cannot
// resurrect pre-protection activity, and post-anchor activity still recovers.
var longSettings = settings with { Window = AveragingWindow.Long, MaximumMeasurementAgeSeconds = 1 };
var longProtection = Evaluate(WithFast(Snapshot(60), 20), active, longSettings);
Check(longProtection.Reason == PolicyReason.ProvisionalProtection, "long-window protection not latched");
var longStaleTail = Snapshot(60, 10.4) with
{
    Long = Snapshot(60, 10.4).Long with
    { Native = Snapshot(60, 10.4).Long.Native with { LastEventAgeSeconds = .5 } }
};
Check(Evaluate(longStaleTail, longProtection.State, longSettings).Reason ==
    PolicyReason.ProtectionRecoveryPending, "long window resurrected pre-anchor activity");
var longRecovered = longProtection.State;
foreach (double end in new[] { 10.4, 10.5, 10.7 })
    longRecovered = Evaluate(Snapshot(60, end), longRecovered, longSettings).State;
Check(longRecovered.Mode == PolicyMode.Generating, "long-window post-anchor recovery failed");

// Zero persistence recovers on the first post-anchor evidence but never on older
// evidence.
var zeroPersistence = settings with { RecoverySeconds = 0, MinimumDwellSeconds = 0 };
var zeroProtection = Evaluate(WithFast(Snapshot(60), 20), active, zeroPersistence);
var zeroOld = Snapshot(60, 10.02) with
{
    Short = Snapshot(60, 10.02).Short with
    { Native = Snapshot(60, 10.02).Short.Native with { LastEventAgeSeconds = .03 } }
};
Check(Evaluate(zeroOld, zeroProtection.State, zeroPersistence).Reason ==
    PolicyReason.ProtectionRecoveryPending, "zero persistence accepted pre-anchor evidence");
Check(Evaluate(Snapshot(60, 10.02), zeroProtection.State, zeroPersistence).State.Mode ==
    PolicyMode.Generating, "zero persistence did not recover on post-anchor evidence");

// A brief single-publication drop latches protection: healthy provisional
// publications on the same confirmed endpoint cannot resume generation.
var brief = Evaluate(WithFast(Snapshot(60), 20), active);
var briefState = brief.State;
for (int i = 1; i <= 10; i++)
{
    var healthy = WithFast(Snapshot(60) with
    { Timestamp = (long)((10 + i * .02) * clock.Frequency) }, 60);
    briefState = Evaluate(healthy, briefState).State;
    Check(briefState.Mode == PolicyMode.Bypassed, "brief drop resumed generation without new confirmed evidence");
}
var briefRecovered = briefState;
foreach (double end in new[] { 10.3, 10.4, 10.5, 10.6 })
    briefRecovered = Evaluate(Snapshot(60, end), briefRecovered).State;
Check(briefRecovered.Mode == PolicyMode.Generating, "brief drop never recovered");

// Settings and target epochs clear the anchor without new confirmed evidence.
var settingsDuringProtection = anchorProtection.State;
Check(Evaluate(Snapshot(60, 10.2), settingsDuringProtection,
    instant with { LowRecoveryMarginFps = 4 }).State.Mode == PolicyMode.Generating,
    "band change retained a protection anchor");
var replaced = Snapshot(60, 10.2) with { Target = target with { Generation = 2 } };
Check(Evaluate(replaced, anchorProtection.State, instant, expected: target with { Generation = 2 }).State.Mode ==
    PolicyMode.Generating, "target replacement retained a protection anchor");

// Simulate raw ETW event timestamps, callback delay, burst delivery, publication and
// faster repeated controller reads through the real aggregator and read guard.
foreach (var scenario in new[] { (Delay: 0, Burst: 10, Allowance: 0),
    (Delay: 150, Burst: 10, Allowance: 200), (Delay: 100, Burst: 100, Allowance: 200),
    (Delay: 250, Burst: 100, Allowance: 350), (Delay: 1250, Burst: 100, Allowance: 1400) })
{
    clock.Now = 0;
    var timing = telemetry with { MeasurementDelaySeconds = scenario.Allowance / 1000.0 };
    var aggregate = new FrameAggregator(clock, timing);
    aggregate.Begin(target, Attribution.ProcessAggregate, Attribution.ProcessAggregate);
    var opt = settings with { Telemetry = timing, MaximumMeasurementAgeSeconds = .5 };
    if (scenario.Allowance >= 500)
    {
        // R-4: a confirmed budget below holdback + cadence can never leave bypass, so
        // the configuration itself is rejected instead of silently doing nothing.
        Throws(opt);
        // R-3: the holdback is structural. A legal budget still works, just slowly; the
        // confirmed path cannot be made faster by delivery improvements.
        opt = opt with { MaximumMeasurementAgeSeconds = timing.MeasurementDelaySeconds + timing.SnapshotSeconds };
    }
    var pending = new Queue<(long Event, int Delivery)>();
    PolicyState state = new();
    double? firstDrop = null;
    bool generated = false, recovered = false;
    for (int ms = 10; ms <= 8500; ms += 10)
    {
        clock.Now = ms * 1000L;
        int period = ms <= 3000 || ms > 5000 ? 10 : 50;
        if (ms % period == 0)
        {
            int arrival = ((ms + scenario.Delay + scenario.Burst - 1) / scenario.Burst) * scenario.Burst;
            pending.Enqueue((clock.Now, arrival));
        }
        while (pending.TryPeek(out var e) && e.Delivery <= ms)
        {
            pending.Dequeue();
            aggregate.Add(1, PresentStream.Native, e.Event);
        }
        if (ms % 100 == 0) aggregate.Publish();
        var result = ResponsivenessPolicy.Evaluate(opt, state, aggregate.Latest, clock, UserIntent.Running, target);
        state = result.State;
        Check(aggregate.Latest.Health == TelemetryHealth.Running, "bounded delivery incorrectly invalidated epoch");
        if (state.Mode == PolicyMode.Generating && ms < 3000) generated = true;
        if (generated && ms > 3000 && result.Reason == PolicyReason.BelowNativeFloor && firstDrop == null) firstDrop = ms;
        if (state.Mode == PolicyMode.Generating && ms > 6000) recovered = true;
    }
    Check(generated && recovered && firstDrop != null, "delayed drop/recovery missing");
    Check(firstDrop <= 3000 + scenario.Allowance + 400, "simulated response exceeded window/cadence bound");
    Console.WriteLine($"SIM delay={scenario.Delay}ms burst={scenario.Burst}ms allowance={scenario.Allowance}ms first protective decision={firstDrop}ms");
}

// A burst arriving behind the published endpoint is a measurement failure, never low FPS.
clock.Now = 0;
var late = new FrameAggregator(clock, telemetry);
late.Begin(target, Attribution.ProcessAggregate, Attribution.ProcessAggregate);
clock.Now = 1_000_000;
late.Publish();
late.Add(1, PresentStream.Native, 900_000);
Check(ResponsivenessPolicy.Evaluate(settings, new(), late.Latest, clock, UserIntent.Running, target).Reason ==
    PolicyReason.TelemetryUnavailable, "late ETW delivery became a low-rate measurement");

Console.WriteLine($"PASS: {passed} policy checks (deterministic simulated time/delivery; no Windows/native calls).");

sealed class FakeClock : IMonotonicClock
{
    public long Now;
    public long Frequency => 1_000_000;
    public long Timestamp => Now;
}
