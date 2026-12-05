namespace NativeFgProbe;

// C11 diagnostic-only stability observation. Platform code owns the clock, the
// sampling loop and the journal; this type only classifies one observation so
// the transition, identity, spacing and deadline behaviour is deterministic.
//
// No result authorizes continuation of a trial. Three consecutive observations
// of the same verified engine-output identity (HWND/PID/visibility/root/
// root-owner/class) must arrive at least `MinimumSampleSeparationMilliseconds`
// apart inside one immutable deadline. The exact original target must stay the
// same valid foreground-independent identity on every sample, the engine must
// still resolve the target or that output, and the latest callback must remain
// an ordered active callback for the target. A new callback is not required on
// every sample.
//
// `null` and `invalid-nonzero` foregrounds are unresolved, never recovered; they
// break the consecutive run but keep a pinned candidate so a later different
// output identity still fails closed. Any other valid foreground, changed
// identity, target/engine error or mismatch, callback gap/reversal/
// contradiction/publication overlap, dropped evidence, cancellation and the
// deadline are terminal.
internal sealed record RestartStabilityState(
    WindowObservation? Candidate, int ConsecutiveSamples, long LastAcceptedStartQpc)
{
    public static readonly RestartStabilityState Initial = new(null, 0, 0);
}

internal enum RestartStabilityVerdict
{
    Continue,
    Confirmed,
    Failed,
}

internal sealed record RestartStabilityStep(
    RestartStabilityVerdict Verdict, string Code, string ForegroundKind, RestartStabilityState State)
{
    public bool Terminal => Verdict != RestartStabilityVerdict.Continue;
}

internal static class RestartStabilityObservation
{
    public const int WindowMilliseconds = 250;
    public const int SampleMilliseconds = 15;
    public const int RequiredSamples = 3;
    public const int MinimumSampleSeparationMilliseconds = 10;

    public static string Kind(WindowObservation window) => window.Hwnd == 0 ? "null"
        : !window.IsWindow ? "invalid-nonzero" : "valid";

    public static long MinimumSeparationQpc(long frequency) =>
        frequency * MinimumSampleSeparationMilliseconds / 1000;

    public static RestartStabilityStep Evaluate(
        RestartStabilityState state, FocusObservation observation, WindowObservation originalTarget,
        IReadOnlyList<CallbackObservation> callbacks, long beforeSequence, long watermark, long callStarted,
        long intervalStart, long intervalEnd, long deadline, long dropped, bool cancelled, bool allowOutput,
        long minimumSeparationQpc)
    {
        string kind = Kind(observation.Foreground);
        RestartStabilityStep Fail(string code) =>
            new(RestartStabilityVerdict.Failed, code, kind, state);
        RestartStabilityStep Wait(string code, RestartStabilityState next) =>
            new(RestartStabilityVerdict.Continue, code, kind, next);

        if (cancelled) return Fail("cancelled");
        if (dropped != 0) return Fail("evidence-dropped");
        if (callStarted <= 0 || intervalStart < callStarted || intervalEnd < intervalStart ||
            deadline <= callStarted || beforeSequence < 0 || minimumSeparationQpc <= 0)
            return Fail("invalid-interval");
        if (state.LastAcceptedStartQpc > 0 && intervalStart < state.LastAcceptedStartQpc)
            return Fail("invalid-interval");

        var target = observation.Target;
        if (!target.IsWindow || target != originalTarget || target.Hwnd == 0 ||
            target.Pid != observation.TargetPid || !target.IsVisible || target.RootHwnd != target.Hwnd ||
            string.IsNullOrEmpty(target.ClassName)) return Fail("target-identity-changed");

        long sequence = beforeSequence;
        long qpc = callStarted;
        foreach (var item in callbacks)
        {
            if (item.Sequence != sequence + 1 || item.Qpc < qpc || item.Qpc > intervalEnd)
                return Fail("callback-unordered");
            if (!item.IsActiveFor(target.Hwnd)) return Fail("callback-contradicted");
            sequence = item.Sequence;
            qpc = item.Qpc;
        }
        if (callbacks.Count == 0 || sequence != watermark || observation.Callback.Sequence != watermark ||
            observation.Callback.Qpc != qpc || !observation.Callback.IsActiveFor(target.Hwnd))
            return Fail("callback-incomplete");

        if (observation.EngineError is not null || observation.EngineForeground is not { IsWindow: true } engine)
            return Fail("engine-error-or-missing");
        // An engine-resolved target must retain its recorded identity. Any other
        // engine result must be exactly the policy-verified output observed now.
        var identityGuard = FocusGuard.Evaluate(observation, FocusRequirement.ActiveTarget, allowEngineOutput: true);
        if (engine.Hwnd == target.Hwnd ? engine != target :
            !(identityGuard.Allowed && identityGuard.ForegroundKind == "engine-output" && engine == observation.Foreground))
            return Fail("engine-identity-mismatch");

        if (intervalEnd >= deadline) return Fail("deadline");

        if (kind is "null" or "invalid-nonzero")
        {
            if (observation.Foreground.Hwnd == target.Hwnd ||
                (observation.ConsoleHwnd != 0 && observation.Foreground.Hwnd == observation.ConsoleHwnd))
                return Fail("unsafe-foreground-identity");
            // Unresolved, never recovered. The candidate stays pinned so a later
            // different output identity cannot silently become the new baseline.
            return Wait("waiting-" + kind, state with { ConsecutiveSamples = 0 });
        }

        if (observation.Foreground.Hwnd == target.Hwnd && observation.Foreground != target)
            return Fail("unsafe-foreground-identity");
        var guard = FocusGuard.Evaluate(observation, FocusRequirement.ActiveTarget, allowOutput);
        if (!guard.Allowed || guard.ForegroundKind != "engine-output" ||
            string.IsNullOrEmpty(observation.Foreground.ClassName))
            return Fail("foreground-rejected");
        if (state.Candidate is { } candidate && observation.Foreground != candidate)
            return Fail("output-identity-changed");
        // The run may have been reset by an unresolved sample, so spacing uses the
        // last accepted sample rather than the consecutive count.
        if (state.LastAcceptedStartQpc > 0 &&
            intervalStart - state.LastAcceptedStartQpc < minimumSeparationQpc)
            return Fail("sample-spacing");

        var next = new RestartStabilityState(
            observation.Foreground, state.ConsecutiveSamples + 1, intervalStart);
        // Accepted pending samples are engine output, not the raw `valid` window
        // kind. Unresolved samples keep their raw label through `Wait`.
        return next.ConsecutiveSamples >= RequiredSamples
            ? new RestartStabilityStep(RestartStabilityVerdict.Confirmed, "stability-confirmed",
                guard.ForegroundKind, next)
            : new RestartStabilityStep(RestartStabilityVerdict.Continue, "stability-pending",
                guard.ForegroundKind, next);
    }
}
