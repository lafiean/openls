namespace NativeFgProbe;

// Pure, intent-aware classifier for the diagnostic restart control. Platform code
// owns the clock, the native call and the journal; this file only turns one
// ordered call/callback transition into an accept or a fail-closed rejection so
// every rule is deterministic and testable without Windows.
//
// A `false` return is never accepted on its own. A disengagement is accepted only
// with an ordered transition: an active pre-stop callback, a fresh disabled
// callback for that request, no contradictory late callback, target identity, an
// allowed pre-stop focus decision, no native error and an actual arrival inside
// the bounded deadline. Engagement keeps the generic `false` rejection and then
// requires a fresh active callback naming the target.
internal enum ActivateIntent
{
    Engage,
    Disengage,
}

internal sealed record ActivateEvidence(
    ActivateIntent Intent,
    bool Returned,
    string? NativeError,
    WindowObservation Target,
    int ExpectedTargetPid,
    FocusDecision PreCheck,
    CallbackObservation Before,
    CallbackObservation After,
    IReadOnlyList<CallbackObservation> Late,
    long CallStartedQpc,
    double ElapsedMilliseconds,
    double DeadlineMilliseconds);

internal sealed record ActivateDecision(bool Accepted, string Code, string Detail);

internal static class ActivateOutcome
{
    public static ActivateDecision Evaluate(ActivateEvidence evidence)
    {
        if (evidence.NativeError is { Length: > 0 })
            return Deny("native-error", "A thread-local native error was recorded; see call_end.");

        if (!evidence.Target.IsWindow)
            return Deny("target-not-window", $"Target {evidence.Target.Description} is no longer a window.");

        if (evidence.Target.Pid != evidence.ExpectedTargetPid)
            return Deny("target-owner-changed",
                $"Target {evidence.Target.Description} is no longer owned by the expected PID " +
                $"{evidence.ExpectedTargetPid}.");

        if (!evidence.PreCheck.Allowed)
            return Deny("precheck-denied",
                "The pre-call focus policy denied the target: " + evidence.PreCheck.Code + ".");

        if (evidence.CallStartedQpc <= 0)
            return Deny("missing-call-start", "The native call start QPC is missing; freshness cannot be proven.");

        if (!double.IsFinite(evidence.DeadlineMilliseconds) || evidence.DeadlineMilliseconds <= 0)
            return Deny("invalid-deadline", "The transition deadline is missing or not positive.");

        if (double.IsNaN(evidence.ElapsedMilliseconds) || evidence.ElapsedMilliseconds < 0)
            return Deny("invalid-elapsed", "The actual transition elapsed time is missing or negative.");

        return evidence.Intent == ActivateIntent.Engage
            ? EvaluateEngage(evidence)
            : EvaluateDisengage(evidence);
    }

    private static ActivateDecision EvaluateEngage(ActivateEvidence evidence)
    {
        if (!evidence.Returned)
            return Deny("engage-returned-false", "Activate returned false for engagement.");

        if (evidence.After.Status is null || evidence.After.Qpc <= 0)
            return Deny("active-callback-missing", "No fresh callback was observed after engagement.");

        if (evidence.After.Sequence != evidence.Before.Sequence + 1)
            return Deny("active-callback-stale", "The active callback is not the next sequence after the pre-request watermark.");

        if (evidence.After.Qpc < evidence.CallStartedQpc)
            return Deny("active-callback-before-request", "The callback QPC predates the request.");

        if (!evidence.After.IsActiveFor(evidence.Target.Hwnd))
            return Deny("active-callback-mismatch",
                "The callback is not status=2 error=0 for the target.");

        ActivateDecision ordered = ValidateLate(
            evidence, evidence.After, "active-callback-unordered", "active-callback-contradicted",
            late => late.IsActiveFor(evidence.Target.Hwnd),
            "status=2 error=0 for the target");
        if (!ordered.Accepted) return ordered;

        if (evidence.ElapsedMilliseconds > evidence.DeadlineMilliseconds)
            return Deny("active-callback-timeout", "The active callback arrived after the deadline.");

        return Accept("engage-observed",
            "Activate returned true and a fresh active callback named the target.");
    }

    private static ActivateDecision EvaluateDisengage(ActivateEvidence evidence)
    {
        if (evidence.Returned)
            return Deny("stop-returned-true-unverified",
                "Activate returned true for an intentional stop; that result is unverified and rejected.");

        if (!evidence.Before.IsActiveFor(evidence.Target.Hwnd))
            return Deny("stop-before-not-active",
                "The pre-stop callback was not status=2 error=0 for the target.");

        if (evidence.Before.Sequence <= 0 || evidence.Before.Qpc <= 0)
            return Deny("stop-before-not-ordered",
                "The pre-stop callback has no call-attributable QPC/sequence evidence.");

        if (evidence.After.Status is null || evidence.After.Qpc <= 0)
            return Deny("stop-callback-missing", "No fresh callback was observed after the stop request.");

        if (evidence.After.Sequence != evidence.Before.Sequence + 1)
            return Deny("stop-callback-stale", "The stop callback is not the next sequence after the pre-stop callback.");

        if (evidence.After.Qpc < evidence.Before.Qpc)
            return Deny("stop-callback-unordered", "The stop callback QPC precedes the pre-stop callback.");

        if (evidence.After.Qpc < evidence.CallStartedQpc)
            return Deny("stop-callback-before-request", "The stop callback QPC predates the request.");

        if (evidence.After.Status != 0 || evidence.After.Error != 0 || evidence.After.Hwnd != 0)
            return Deny("stop-callback-mismatch",
                "The stop callback is not the observed disabled shape: status=0 error=0 hwnd=0.");

        ActivateDecision ordered = ValidateLate(
            evidence, evidence.After, "stop-callback-unordered", "stop-callback-contradicted",
            late => late.Status == 0 && late.Error == 0 && late.Hwnd == 0,
            "status=0 error=0 hwnd=0");
        if (!ordered.Accepted) return ordered;

        if (evidence.ElapsedMilliseconds > evidence.DeadlineMilliseconds)
            return Deny("stop-callback-timeout", "The stop callback arrived after the deadline.");

        return Accept("stop-observed",
            "Activate returned false and a fresh disabled callback was observed for the verified target.");
    }

    // Late callbacks are the ordered tail of the transition. A missing or reversed
    // ordering fails closed, and any callback that contradicts the post-state fails
    // closed too: a transient contradictory status is evidence, not noise to skip.
    private static ActivateDecision ValidateLate(
        ActivateEvidence evidence, CallbackObservation accepted, string unorderedCode,
        string contradictedCode, Func<CallbackObservation, bool> expected, string expectedShape)
    {
        long sequence = accepted.Sequence;
        long qpc = accepted.Qpc;
        foreach (CallbackObservation late in evidence.Late)
        {
            if (late.Sequence != sequence + 1 || late.Qpc < qpc)
                return Deny(unorderedCode,
                    $"A late callback (sequence={late.Sequence}, qpc={late.Qpc}) is not ordered after " +
                    $"sequence={sequence}, qpc={qpc}.");
            if (!expected(late))
                return Deny(contradictedCode,
                    $"A late callback ({late.Description}, sequence={late.Sequence}) contradicts the accepted " +
                    $"transition; expected {expectedShape}.");
            sequence = late.Sequence;
            qpc = late.Qpc;
        }
        return Accept("ordered", "No contradictory late callback was observed.");
    }

    private static ActivateDecision Accept(string code, string detail) => new(true, code, detail);
    private static ActivateDecision Deny(string code, string detail) => new(false, code, detail);
}
