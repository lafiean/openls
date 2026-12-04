namespace NativeFgProbe;

internal enum SettlementVerdict
{
    Continue,
    Settled,
    Abort,
}

internal sealed record SettlementStep(SettlementVerdict Verdict, string Code, string Detail)
{
    public bool IsTerminal => Verdict != SettlementVerdict.Continue;
}

// Pure post-activation settlement classifier. Platform code owns the clock, the
// sampling loop and the journal; this type only turns one observation into a
// decision so the transition/deadline behaviour is deterministic and testable.
//
// A transient null Win32 foreground is tolerated only while every identity fact
// still holds: the target is the same window and owner, the callback is active,
// error-free and for that target, and the engine resolves the exact target. Any
// actual foreground is handed to the ordinary focus guard, so strict and opt-in
// engine-output semantics are unchanged. Sustained null foreground is never
// accepted: the bounded deadline aborts.
internal static class FocusSettlement
{
    internal const double WindowMilliseconds = 250;
    internal const double SampleMilliseconds = 15;

    public static SettlementStep Evaluate(
        FocusObservation observation, double elapsedMilliseconds, double windowMilliseconds, bool allowEngineOutput)
    {
        if (!observation.Target.IsWindow)
            return Abort("settlement-target-not-window",
                $"Target {observation.Target.Description} is no longer a window during post-activation focus settlement; " +
                "aborting without reactivation.");

        if (observation.Target.Pid != observation.TargetPid)
            return Abort("settlement-target-owner-changed",
                $"Target {observation.Target.Description} is no longer owned by expected PID " +
                $"{observation.TargetPid} during post-activation focus settlement; aborting without reactivation.");

        if (!observation.Callback.IsActiveFor(observation.Target.Hwnd))
            return Abort("settlement-callback-not-active",
                $"The callback is {observation.Callback.Description} during post-activation focus settlement; " +
                "the target must stay active and error-free before a null foreground can be tolerated.");

        if (observation.Foreground.IsWindow)
        {
            // A foreground window exists, so settlement is over. Reuse the ordinary
            // classifier so a strict or opt-in engine-output decision is identical
            // to every later guard evaluation.
            FocusDecision decision = FocusGuard.Evaluate(observation, FocusRequirement.ActiveTarget, allowEngineOutput);
            string detail = "Foreground returned during post-activation focus settlement. " + decision.Detail;
            return decision.Allowed
                ? new SettlementStep(SettlementVerdict.Settled, "settlement-" + decision.Code, detail)
                : new SettlementStep(SettlementVerdict.Abort, "settlement-" + decision.Code, detail);
        }

        if (observation.EngineForeground is not { IsWindow: true } engine || engine.Hwnd != observation.Target.Hwnd)
        {
            string resolved = observation.EngineForeground is null
                ? observation.EngineError is { Length: > 0 }
                    ? $"query failed ({observation.EngineError})"
                    : "not queried"
                : observation.EngineForeground.Description;
            return Abort("settlement-engine-mismatch",
                $"Win32 foreground is null, but the engine did not confirm the target " +
                $"{observation.Target.Description}: engineForeground=[{resolved}]. Settlement only tolerates a null " +
                "foreground while the engine resolves the exact target.");
        }

        if (elapsedMilliseconds >= windowMilliseconds)
            return Abort("settlement-timeout",
                $"Win32 foreground stayed null for {elapsedMilliseconds:F1} ms (window " +
                $"{windowMilliseconds:F0} ms) while the engine still resolved the target " +
                $"{engine.Description}. A sustained null foreground is not accepted as valid focus.");

        return new SettlementStep(SettlementVerdict.Continue, "settlement-wait-null-foreground",
            $"Win32 foreground is null at {elapsedMilliseconds:F1} ms (window {windowMilliseconds:F0} ms); " +
            $"target {observation.Target.Description} is owned by PID {observation.TargetPid}, the callback is " +
            $"active for it, and the engine resolves {engine.Description}. Waiting for settlement.");
    }

    private static SettlementStep Abort(string code, string detail) =>
        new(SettlementVerdict.Abort, code, detail);
}
