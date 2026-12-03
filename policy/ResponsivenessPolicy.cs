using OpenLs.Telemetry;

namespace OpenLs.Policy;

public enum AveragingWindow { Short, Medium, Long }
public enum UserIntent { Stopped, Paused, Running }
public enum PolicyMode { Stopped, Paused, Bypassed, Generating }
public enum PolicyReason
{
    UserStopped, UserPaused, TelemetryUnavailable, MeasurementTooOld, ClockError,
    BelowNativeFloor, NativeSufficient, MultiplierOne, RecoveryBand,
    RecoveryPending, MinimumDwell, Generating,
    // Fresh provisional evidence may only protect: it never generates, recovers or
    // raises a target. Recovery after a protective event needs new confirmed evidence.
    ProvisionalProtection, ProtectionRecoveryPending
}

// All defaults are experiment inputs, not validated production settings. The caller
// must explicitly choose the independent confirmed age budget, the independent
// provisional protection budget and the telemetry timing (D-036/R-5). The confirmed
// holdback and the provisional budget are separate contracts: do not widen one to
// cover the other.
public sealed record PolicySettings(
    TelemetryOptions Telemetry, double MaximumMeasurementAgeSeconds, double MaximumProvisionalAgeSeconds,
    double TargetFps = 144, double MaximumEffectiveMultiplier = 2,
    double MinimumNativeFps = 40, double LowRecoveryMarginFps = 5,
    double SaturationRecoveryMarginFps = 5, double RecoverySeconds = 1,
    double MinimumDwellSeconds = 1, double MaximumRecoveryGapSeconds = .3,
    AveragingWindow Window = AveragingWindow.Short)
{
    public void Validate()
    {
        static bool Range(double v, double min, double max) => double.IsFinite(v) && v >= min && v <= max;
        ArgumentNullException.ThrowIfNull(Telemetry);
        Telemetry.Validate();
        // R-4: the confirmed age budget must cover the structural holdback plus one
        // publication cadence, otherwise a "valid" configuration can never leave
        // protective bypass. R-3: the holdback is structural; it is not derived from,
        // and cannot be shortened by, the provisional delivery tolerance.
        double minimumConfirmedBudget = Telemetry.MeasurementDelaySeconds + Telemetry.SnapshotSeconds;
        // Review correction: AtRead marks a confirmed window Stale beyond
        // Telemetry.StaleSeconds. If that validity horizon cannot cover the holdback
        // plus one cadence, every measurement is stale before it can be read and
        // generation is structurally impossible. A decision budget beyond the
        // validity horizon is equally unusable: the policy would declare evidence
        // ages the collector already calls invalid. Explicitly bypass-only settings
        // (for example MaximumEffectiveMultiplier == 1) remain valid because they do
        // not depend on generation, and documented diagnostic holdbacks remain valid
        // when StaleSeconds covers them.
        bool staleCoversHoldback = Telemetry.StaleSeconds >= minimumConfirmedBudget;
        bool budgetWithinValidity = MaximumMeasurementAgeSeconds <= Telemetry.StaleSeconds;
        if (!Range(MaximumMeasurementAgeSeconds, .001, 60) ||
            !Range(MaximumProvisionalAgeSeconds, .001, 60) ||
            !staleCoversHoldback || !budgetWithinValidity ||
            MaximumMeasurementAgeSeconds < minimumConfirmedBudget ||
            !Range(TargetFps, 1, 1000) || !Range(MaximumEffectiveMultiplier, 1, 10) ||
            !Range(MinimumNativeFps, 1, TargetFps) ||
            !Range(LowRecoveryMarginFps, 0, TargetFps) ||
            !Range(SaturationRecoveryMarginFps, 0, TargetFps) ||
            MinimumNativeFps + LowRecoveryMarginFps >= TargetFps - SaturationRecoveryMarginFps ||
            !Range(RecoverySeconds, 0, 60) || !Range(MinimumDwellSeconds, 0, 60) ||
            !Range(MaximumRecoveryGapSeconds, Telemetry.SnapshotSeconds, 60) || !Enum.IsDefined(Window))
            throw new ArgumentOutOfRangeException(nameof(PolicySettings), "Invalid policy settings, units or recovery boundaries.");
    }
}

public sealed record MeasurementAssessment(MeasurementValidity Validity, bool Suitable,
    double? EndpointAgeSeconds, double? OldestEvidenceAgeSeconds, double? LastEventAgeSeconds)
{
    /// <summary>True only when the provisional stream passed its explicit read budget.</summary>
    public bool ProvisionalFresh { get; init; }
    public double? ProvisionalNativeFps { get; init; }
    public bool ProvisionalProtective { get; init; }
}

/// <summary>Desired policy state only: no native profile, calls or acknowledgments.</summary>
public sealed record PolicyState
{
    public PolicyMode Mode { get; internal init; } = PolicyMode.Bypassed;
    internal PolicySettings? Settings { get; init; }
    internal TargetIdentity? Target { get; init; }
    internal long Frequency { get; init; }
    internal long? LastEvaluation { get; init; }
    internal long? LastTransition { get; init; }
    internal long? RecoveryStart { get; init; }
    internal long? LastEvidence { get; init; }
    internal long? LastMeasurement { get; init; }
    internal long? LastNativeEvent { get; init; }
    // D-036: the instant a fresh protective observation was accepted and the confirmed
    // endpoint then visible. Recovery requires confirmed evidence newer than both.
    internal long? ProtectionAt { get; init; }
    internal long? ProtectionEndpoint { get; init; }
}

public sealed record PolicyDecision(PolicyState State, PolicyReason Reason,
    double? RequestedOutputFps, MeasurementAssessment Measurement);

public static class ResponsivenessPolicy
{
    // Capture this once so freshness and policy evaluate at exactly the same instant.
    private sealed record ReadClock(long Timestamp, long Frequency) : IMonotonicClock;

    public static PolicyDecision Evaluate(PolicySettings settings, PolicyState previous,
        TelemetrySnapshot snapshot, IMonotonicClock clock, UserIntent intent, TargetIdentity? expectedTarget)
    {
        settings.Validate();
        if (!Enum.IsDefined(intent)) throw new ArgumentOutOfRangeException(nameof(intent));
        var read = new ReadClock(clock.Timestamp, clock.Frequency);
        // Preserve the reviewed measurement-validity guard. The stricter decision budget
        // below never rewrites a valid measurement into an invalid measurement.
        // The provisional budget is explicit; there is no silent default (R-5).
        var view = TelemetryFreshness.AtRead(snapshot, read, settings.Telemetry.StaleSeconds,
            settings.MaximumProvisionalAgeSeconds);
        var window = settings.Window switch
        {
            AveragingWindow.Short => view.Short,
            AveragingWindow.Medium => view.Medium,
            _ => view.Long
        };
        var stream = window.Native;
        double expectedSeconds = settings.Window switch
        {
            AveragingWindow.Short => settings.Telemetry.ShortSeconds,
            AveragingWindow.Medium => settings.Telemetry.MediumSeconds,
            _ => settings.Telemetry.LongSeconds
        };
        bool clockOk = read.Frequency is > 0 and <= 1_000_000_000_000 &&
            snapshot.Frequency == read.Frequency && read.Timestamp >= snapshot.Timestamp &&
            snapshot.MeasurementTimestamp <= snapshot.Timestamp &&
            (previous.LastEvaluation == null || (previous.Frequency == read.Frequency && read.Timestamp >= previous.LastEvaluation));
        double? endpointAge = clockOk ? ((double)read.Timestamp - snapshot.MeasurementTimestamp) / read.Frequency : null;
        double? lastEventAge = clockOk && stream.LastEventAgeSeconds is double age
            ? age + ((double)read.Timestamp - snapshot.Timestamp) / read.Frequency : null;
        bool valid = clockOk && view.Health == TelemetryHealth.Running && expectedTarget != null &&
            view.Target == expectedTarget && stream.Validity is MeasurementValidity.Valid or MeasurementValidity.ZeroActivity &&
            stream.Attribution is Attribution.ProcessAggregate or Attribution.SingleSwapChain &&
            stream.CoverageFraction == 1 && stream.CoverageSeconds == window.Seconds && stream.Samples >= 0 &&
            stream.PresentsPerSecond is double fps && double.IsFinite(fps) && fps >= 0 &&
            window.Seconds == expectedSeconds &&
            stream.LastEventAgeSeconds is double publishedAge && double.IsFinite(publishedAge) && publishedAge >= 0 &&
            lastEventAge is double last && double.IsFinite(last) && last >= 0;
        bool suitable = valid && endpointAge <= settings.MaximumMeasurementAgeSeconds &&
            lastEventAge <= settings.MaximumMeasurementAgeSeconds;
        // Provisional protection is a separate input with its own explicit freshness
        // budget. AtRead has already suppressed numbers for delivery uncertainty, stale
        // loss checks, stalls, a clock fault or an expired provisional budget, so an
        // available number is fresh but still only a lower-confidence estimate. An
        // undercount may justify conservative protection; it never authorizes
        // generation, recovery or an increased target (D-036/D-031).
        bool provisionalFresh = clockOk && view.Health == TelemetryHealth.Running &&
            expectedTarget != null && view.Target == expectedTarget &&
            view.Provisional is { } fast && fast.Confidence == MeasurementConfidence.Provisional &&
            fast.Native.Status == ProvisionalStatus.Available &&
            fast.Native.PresentsPerSecond is double fastRate && double.IsFinite(fastRate) && fastRate >= 0 &&
            fast.Native.LastEventAgeSeconds is double fastAge && double.IsFinite(fastAge) && fastAge >= 0;
        double? provisionalRate = provisionalFresh ? view.Provisional!.Native.PresentsPerSecond : null;
        bool provisionalProtective = provisionalRate is double fastFps && fastFps < settings.MinimumNativeFps;
        var assessment = new MeasurementAssessment(stream.Validity, suitable, endpointAge,
            endpointAge + window.Seconds, lastEventAge)
        {
            ProvisionalFresh = provisionalFresh,
            ProvisionalNativeFps = provisionalRate,
            ProvisionalProtective = provisionalProtective
        };
        bool reset = previous.Settings != settings || previous.Target != expectedTarget;
        var state = reset ? new PolicyState { Settings = settings, Target = expectedTarget,
            Frequency = read.Frequency, LastTransition = read.Timestamp } : previous;
        state = state with { LastEvaluation = clockOk ? read.Timestamp : previous.LastEvaluation ?? read.Timestamp,
            Frequency = clockOk ? read.Frequency : previous.Frequency };

        PolicyDecision Bypass(PolicyReason reason, PolicyMode mode = PolicyMode.Bypassed, bool clearProtection = false)
        {
            var next = state with { Mode = mode, RecoveryStart = null, LastEvidence = null, LastNativeEvent = null,
                LastTransition = state.Mode != mode ? read.Timestamp : state.LastTransition };
            if (clearProtection) next = next with { ProtectionAt = null, ProtectionEndpoint = null };
            return new(next, reason, null, assessment);
        }
        // A fresh protective observation latches the event and clears in-flight
        // recovery, but never clears an earlier protection anchor by itself: recovery
        // must build from genuinely new confirmed evidence. The anchor is the
        // provisional publication's evidence time, not the read time: re-reading the
        // same publication (or repeating an evaluation) cannot advance it. A new
        // protective publication advances it monotonically.
        PolicyDecision Protect()
        {
            long evidenceAt = view.Provisional!.Timestamp;
            long anchor = Math.Max(state.ProtectionAt ?? long.MinValue, evidenceAt);
            long endpoint = Math.Max(state.ProtectionEndpoint ?? long.MinValue, snapshot.MeasurementTimestamp);
            var next = state with
            {
                Mode = PolicyMode.Bypassed, RecoveryStart = null, LastEvidence = null, LastNativeEvent = null,
                ProtectionAt = anchor, ProtectionEndpoint = endpoint,
                LastTransition = state.Mode != PolicyMode.Bypassed ? read.Timestamp : state.LastTransition
            };
            return new(next, PolicyReason.ProvisionalProtection, null, assessment);
        }

        // Manual stop/pause override automation and invalidate pending automatic work,
        // including a protection anchor that would otherwise gate recovery (D-006).
        if (intent == UserIntent.Stopped) return Bypass(PolicyReason.UserStopped, PolicyMode.Stopped, clearProtection: true);
        if (intent == UserIntent.Paused) return Bypass(PolicyReason.UserPaused, PolicyMode.Paused, clearProtection: true);
        if (!clockOk) return Bypass(PolicyReason.ClockError);
        // D-036 precedence by freshness and purpose, not label: fresh provisional
        // protection outranks older confirmed evidence even when it remains valid.
        if (provisionalProtective) return Protect();
        if (!valid) return Bypass(PolicyReason.TelemetryUnavailable);
        if (!suitable) return Bypass(PolicyReason.MeasurementTooOld);
        if (state.LastMeasurement is long measured && snapshot.MeasurementTimestamp < measured)
            return Bypass(PolicyReason.TelemetryUnavailable);
        state = state with { LastMeasurement = snapshot.MeasurementTimestamp };
        double rate = stream.PresentsPerSecond!.Value;
        // Protective bypass always overrides ordinary dwell.
        if (rate < settings.MinimumNativeFps) return Bypass(PolicyReason.BelowNativeFloor);
        if (rate >= settings.TargetFps) return Bypass(PolicyReason.NativeSufficient);
        if (settings.MaximumEffectiveMultiplier == 1) return Bypass(PolicyReason.MultiplierOne);

        if (state.Mode is PolicyMode.Stopped or PolicyMode.Paused)
            state = state with { Mode = PolicyMode.Bypassed, LastTransition = read.Timestamp };
        if (state.Mode != PolicyMode.Generating)
        {
            if (rate < settings.MinimumNativeFps + settings.LowRecoveryMarginFps ||
                rate >= settings.TargetFps - settings.SaturationRecoveryMarginFps)
                return Bypass(PolicyReason.RecoveryBand);
            long end = snapshot.MeasurementTimestamp;
            long eventAgeTicks = (long)Math.Round(stream.LastEventAgeSeconds!.Value * read.Frequency);
            if (snapshot.Timestamp < long.MinValue + eventAgeTicks) return Bypass(PolicyReason.ClockError);
            long nativeEvent = snapshot.Timestamp - eventAgeTicks;
            if (state.LastEvidence is long lastEnd && end < lastEnd)
                return Bypass(PolicyReason.TelemetryUnavailable);
            // D-036: after a protective event, pre-event endpoints and pre-event native
            // activity can never complete recovery. Both the confirmed endpoint and the
            // last observed present must post-date the protection anchor.
            if (state.ProtectionAt is long protectedAt &&
                (end <= state.ProtectionEndpoint.GetValueOrDefault(long.MinValue) || nativeEvent <= protectedAt))
                return new(state, PolicyReason.ProtectionRecoveryPending, null, assessment);
            // Persistence is measured in advancing endpoints, never observation/arrival
            // time. Missing evidence or a gap restarts it, even inside a delivery burst.
            // Require both an advancing interval and newly observed native activity.
            // Round the age to whole ticks before subtracting to preserve epoch precision.
            bool advancedEvidence = state.LastEvidence == null ||
                (end > state.LastEvidence && nativeEvent > state.LastNativeEvent);
            if (advancedEvidence)
            {
                if (state.LastEvidence == null ||
                    ((double)end - state.LastEvidence.Value) / read.Frequency > settings.MaximumRecoveryGapSeconds)
                    state = state with { RecoveryStart = end };
                state = state with { LastEvidence = end, LastNativeEvent = nativeEvent };
            }
            double evidenceSeconds = ((double)state.LastEvidence!.Value - state.RecoveryStart!.Value) / read.Frequency;
            if (!advancedEvidence || evidenceSeconds < settings.RecoverySeconds)
                return new(state, PolicyReason.RecoveryPending, null, assessment);
            if (state.LastTransition is long changed &&
                ((double)read.Timestamp - changed) / read.Frequency < settings.MinimumDwellSeconds)
                return new(state, PolicyReason.MinimumDwell, null, assessment);
        }
        return new(state with { Mode = PolicyMode.Generating, RecoveryStart = null, LastEvidence = null, LastNativeEvent = null,
            ProtectionAt = null, ProtectionEndpoint = null,
            LastTransition = state.Mode != PolicyMode.Generating ? read.Timestamp : state.LastTransition },
            PolicyReason.Generating, Math.Min(settings.TargetFps, rate * settings.MaximumEffectiveMultiplier), assessment);
    }
}
