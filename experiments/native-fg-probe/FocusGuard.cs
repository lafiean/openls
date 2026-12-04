namespace NativeFgProbe;

// Pure focus policy for the diagnostic probe. Platform code collects these
// observations; this file makes no native calls so the cases are deterministic.
internal enum FocusRequirement
{
    OwnershipOnly,
    TargetForeground,
    ActiveTarget,
}

internal sealed record WindowObservation(
    long Hwnd, int Pid, bool IsWindow, bool IsVisible, long RootHwnd, long RootOwnerHwnd, string ClassName)
{
    public static WindowObservation Missing(long hwnd) => new(hwnd, 0, false, false, 0, 0, "");

    public string Description => IsWindow
        ? $"hwnd=0x{Hwnd:X} pid={Pid} class={ClassName}"
        : $"hwnd=0x{Hwnd:X} (not a window)";
}

internal sealed record CallbackObservation(int? Status, int? Error, long Hwnd, long AgeMilliseconds,
    long Qpc = 0, long Sequence = 0)
{
    public bool IsActiveFor(long target) => Status == 2 && Error == 0 && Hwnd == target;

    public string Description => Status is null
        ? "none"
        : $"status={Status} error={Error} hwnd=0x{Hwnd:X} ageMs={AgeMilliseconds} seq={Sequence}";
}

internal sealed record FocusObservation(
    int TargetPid,
    long ProbePid,
    long ConsoleHwnd,
    WindowObservation Target,
    WindowObservation Foreground,
    WindowObservation? EngineForeground,
    string? EngineError,
    CallbackObservation Callback);

internal sealed record FocusDecision(bool Allowed, string Code, string Detail, string ForegroundKind)
{
    public string Signature => (Allowed ? "allow:" : "deny:") + Code;
}

internal static class FocusGuard
{
    public static FocusDecision Evaluate(
        FocusObservation observation, FocusRequirement requirement, bool allowEngineOutput)
    {
        if (!observation.Target.IsWindow)
            return Deny("target-not-window", "unavailable",
                $"Target {observation.Target.Description} is no longer a window; aborting without reactivation.");

        if (observation.Target.Pid != observation.TargetPid)
            return Deny("target-owner-changed", "unavailable",
                $"Target {observation.Target.Description} is no longer owned by expected PID " +
                $"{observation.TargetPid}; aborting without reactivation.");

        if (requirement == FocusRequirement.OwnershipOnly)
            return Allow("target-owned", "target",
                $"Target {observation.Target.Description} is still owned by PID {observation.TargetPid}.");

        if (requirement == FocusRequirement.TargetForeground)
        {
            if (observation.Foreground.Hwnd == observation.Target.Hwnd && observation.Foreground.IsWindow)
                return Allow("target-focused", "target",
                    $"Target {observation.Target.Description} is foreground before activation.");
            return Deny("pre-activation-foreground-not-target", Classify(observation, out _),
                Context(observation, requirement, allowEngineOutput) +
                " The exact target must be foreground before activation.");
        }

        if (!observation.Callback.IsActiveFor(observation.Target.Hwnd))
            return Deny("callback-not-active", "callback",
                Context(observation, requirement, allowEngineOutput) +
                " The latest callback is not an error-free active status for the target.");

        if (observation.Foreground.Hwnd == observation.Target.Hwnd && observation.Foreground.IsWindow)
            return Allow("target-focused", "target",
                $"Target {observation.Target.Description} is foreground and the callback is active.");

        string kind = Classify(observation, out string reason);
        if (kind == "engine-output")
        {
            if (!allowEngineOutput)
                return Deny("engine-output-focused-strict-policy", kind,
                    Context(observation, requirement, allowEngineOutput) +
                    " The foreground window is a verifiable engine-host output window, but the strict " +
                    "focus policy does not accept it. Review this snapshot, then rerun with " +
                    "--focus-policy engine-output if the evidence supports that identity.");
            return Allow("engine-output-focused", kind,
                Context(observation, requirement, allowEngineOutput) +
                " The foreground window is a verifiable engine-host output window under the explicit " +
                "engine-output policy.");
        }

        return Deny("foreground-not-target", kind,
            Context(observation, requirement, allowEngineOutput) + " " + reason);
    }

    private static string Classify(FocusObservation observation, out string reason)
    {
        var foreground = observation.Foreground;
        if (!foreground.IsWindow)
        {
            reason = "There is no foreground window.";
            return "none";
        }

        if (observation.ConsoleHwnd != 0 && foreground.Hwnd == observation.ConsoleHwnd)
        {
            reason = "The foreground window is the probe console, not engine output.";
            return "probe-console";
        }

        if (foreground.Hwnd == observation.Target.Hwnd)
        {
            reason = "The foreground window is the target.";
            return "target";
        }

        if (foreground.Pid != observation.ProbePid)
        {
            reason = $"The foreground window belongs to PID {foreground.Pid}, not the engine-host probe " +
                $"PID {observation.ProbePid}.";
            return foreground.Pid == observation.TargetPid ? "target-process-window" : "unrelated";
        }

        if (!foreground.IsVisible)
        {
            reason = "The foreground engine-host window is not visible.";
            return "engine-host-hidden";
        }

        if (foreground.RootHwnd != foreground.Hwnd)
        {
            reason = "The foreground engine-host window is not a top-level window.";
            return "engine-host-child";
        }

        if (observation.EngineForeground is not { IsWindow: true } engine)
        {
            reason = observation.EngineError is { Length: > 0 }
                ? $"The engine foreground query failed: {observation.EngineError}."
                : "The engine did not return a foreground window to confirm this identity.";
            return "engine-unconfirmed";
        }

        if (engine.Hwnd != foreground.Hwnd && engine.Hwnd != observation.Target.Hwnd)
        {
            reason = $"The engine reported {engine.Description}, which matches neither the foreground " +
                $"window nor the target.";
            return "engine-disagrees";
        }

        reason = "The engine-confirmed foreground window is owned by the engine-host probe process.";
        return "engine-output";
    }

    private static string Context(FocusObservation observation, FocusRequirement requirement, bool allowEngineOutput)
    {
        string engine = observation.EngineForeground is null
            ? observation.EngineError is { Length: > 0 } ? $"query failed ({observation.EngineError})" : "not queried"
            : observation.EngineForeground.Description;
        return $"requirement={requirement} policy={(allowEngineOutput ? "engine-output" : "strict")} " +
            $"target=[{observation.Target.Description}] expectedTargetPid={observation.TargetPid} " +
            $"foreground=[{observation.Foreground.Description}] engineForeground=[{engine}] " +
            $"callback=[{observation.Callback.Description}] probePid={observation.ProbePid} " +
            $"consoleHwnd=0x{observation.ConsoleHwnd:X}.";
    }

    private static FocusDecision Allow(string code, string kind, string detail) =>
        new(true, code, detail, kind);

    private static FocusDecision Deny(string code, string kind, string detail) =>
        new(false, code, detail, kind);
}
