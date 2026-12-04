namespace NativeFgProbe;

// Diagnostic only: no result from this classifier authorizes continuation of a trial.
internal sealed record RestartFocusStep(bool Terminal, string Code, string ForegroundKind);
internal static class RestartFocusObservation
{
    public const int WindowMilliseconds = 250;
    public const int SampleMilliseconds = 15;

    public static string Kind(WindowObservation window) => window.Hwnd == 0 ? "null"
        : !window.IsWindow ? "invalid-nonzero" : "valid";

    public static RestartFocusStep Evaluate(FocusObservation observation, WindowObservation originalTarget,
        IReadOnlyList<CallbackObservation> callbacks, long beforeSequence, long watermark, long callStarted,
        long intervalStart, long intervalEnd, long deadline, long dropped, bool cancelled, bool allowOutput)
    {
        string kind = Kind(observation.Foreground);
        RestartFocusStep End(string code) => new(true, code, kind);
        if (cancelled) return End("cancelled");
        if (dropped != 0) return End("evidence-dropped");
        if (callStarted <= 0 || intervalStart < callStarted || intervalEnd < intervalStart ||
            deadline <= callStarted || beforeSequence < 0)
            return End("invalid-interval");
        var target = observation.Target;
        if (!target.IsWindow || target != originalTarget || target.Hwnd == 0 ||
            target.Pid != observation.TargetPid || !target.IsVisible || target.RootHwnd != target.Hwnd ||
            string.IsNullOrEmpty(target.ClassName)) return End("target-identity-changed");
        long sequence = beforeSequence;
        long qpc = callStarted;
        foreach (var item in callbacks)
        {
            if (item.Sequence != sequence + 1 || item.Qpc < qpc || item.Qpc > intervalEnd)
                return End("callback-unordered");
            if (!item.IsActiveFor(target.Hwnd)) return End("callback-contradicted");
            sequence = item.Sequence;
            qpc = item.Qpc;
        }
        if (callbacks.Count == 0 || sequence != watermark || observation.Callback.Sequence != watermark ||
            observation.Callback.Qpc != qpc || !observation.Callback.IsActiveFor(target.Hwnd))
            return End("callback-incomplete");
        if (observation.EngineError is not null || observation.EngineForeground is not { IsWindow: true } engine)
            return End("engine-error-or-missing");
        // An engine-resolved target must retain its recorded identity. Other results
        // must be exactly the policy-verified output observed in this interval.
        var guard = FocusGuard.Evaluate(observation, FocusRequirement.ActiveTarget, allowOutput);
        var identityGuard = FocusGuard.Evaluate(observation, FocusRequirement.ActiveTarget, allowEngineOutput: true);
        if (engine.Hwnd == target.Hwnd ? engine != target :
            !(identityGuard.Allowed && identityGuard.ForegroundKind == "engine-output" && engine == observation.Foreground))
            return End("engine-identity-mismatch");
        if (intervalEnd >= deadline) return End("deadline");
        if (kind is "null" or "invalid-nonzero")
        {
            if (observation.Foreground.Hwnd == target.Hwnd ||
                (observation.ConsoleHwnd != 0 && observation.Foreground.Hwnd == observation.ConsoleHwnd))
                return End("unsafe-foreground-identity");
            return new(false, "waiting-" + kind, kind);
        }
        if (observation.Foreground.Hwnd == target.Hwnd && observation.Foreground != target)
            return End("unsafe-foreground-identity");
        if (guard.ForegroundKind == "engine-output" && string.IsNullOrEmpty(observation.Foreground.ClassName))
            return End("unsafe-foreground-identity");
        return new(true, guard.Allowed ? "focus-observed" : "foreground-rejected", guard.ForegroundKind);
    }
}
