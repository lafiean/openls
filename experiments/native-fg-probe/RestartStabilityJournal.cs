using System.Diagnostics;
using System.Text.Json;

namespace NativeFgProbe;

// Single serialization path for the C11 diagnostic journal. Program.cs and the
// deterministic checks both use these shapes so a producer label or field change
// cannot silently diverge from what the journal reader validates.
internal static class RestartStabilityJournal
{
    public static object Record(string kind, object? data, uint nativeThread) => new
    {
        kind, qpc = Stopwatch.GetTimestamp(), utc = DateTimeOffset.UtcNow,
        managedThread = Environment.CurrentManagedThreadId, nativeThread, data
    };

    public static object Window(WindowObservation window) => new
    {
        hwnd = window.Hwnd, pid = window.Pid, isWindow = window.IsWindow, isVisible = window.IsVisible,
        rawKind = RestartStabilityObservation.Kind(window),
        rootHwnd = window.RootHwnd, rootOwnerHwnd = window.RootOwnerHwnd, className = window.ClassName
    };

    public static object Callback(CallbackObservation callback) => new
    {
        status = callback.Status, error = callback.Error, hwnd = callback.Hwnd,
        ageMs = callback.AgeMilliseconds, qpc = callback.Qpc, sequence = callback.Sequence
    };

    public static object Begin(int step, long restartReturnedQpc, long deadlineQpc) => new
    {
        step, restartReturnedQpc, deadlineQpc,
        windowMs = RestartStabilityObservation.WindowMilliseconds,
        sampleMs = RestartStabilityObservation.SampleMilliseconds,
        requiredSamples = RestartStabilityObservation.RequiredSamples,
        minimumSeparationMs = RestartStabilityObservation.MinimumSampleSeparationMilliseconds,
        diagnosticOnly = true, failedTrial = true, rejectionRetained = true,
        originalRejection = "restart_start_rejected", nativeCalls = "diagnostic-queries-only"
    };

    public static object Sample(
        int step, int sample, long intervalStartQpc, long intervalEndQpc, long restartReturnedQpc,
        long deadlineQpc, double elapsedMs, RestartStabilityStep decision, RestartStabilityState state,
        FocusObservation observation, WindowObservation originalTarget, long beforeSequence, long watermark,
        CallbackObservation latest, IReadOnlyList<CallbackObservation> tail, int inFlight,
        long publicationFaults, long dropped, bool tailOverflow, long journalDropped) => new
    {
        step, sample, intervalStartQpc, intervalEndQpc, restartReturnedQpc, deadlineQpc, elapsedMs,
        verdict = decision.Verdict.ToString().ToLowerInvariant(), code = decision.Code,
        terminal = decision.Terminal, consecutive = state.ConsecutiveSamples,
        requiredSamples = RestartStabilityObservation.RequiredSamples,
        minimumSeparationMs = RestartStabilityObservation.MinimumSampleSeparationMilliseconds,
        candidate = state.Candidate is null ? null : Window(state.Candidate),
        foregroundKind = decision.ForegroundKind,
        rawForegroundKind = RestartStabilityObservation.Kind(observation.Foreground),
        target = Window(observation.Target), originalTarget = Window(originalTarget),
        foreground = Window(observation.Foreground),
        engineForeground = observation.EngineForeground is null ? null : Window(observation.EngineForeground),
        engineError = observation.EngineError, beforeSequence, watermark,
        callback = Callback(latest), tailCount = tail.Count, tail = tail.Select(Callback).ToArray(),
        callbackPublicationInFlight = inFlight, publicationFaults,
        contradicted = decision.Code == "callback-contradicted",
        callbackDropped = dropped, tailOverflow, journalDropped,
        diagnosticOnly = true, failedTrial = true, rejectionRetained = true
    };

    public static object End(
        int step, int samples, string reason, RestartStabilityState state, long deadlineQpc, long endedQpc,
        long watermark, int tailCount, long callbackDropped, long publicationFaults, long journalDropped) => new
    {
        step, samples, reason, confirmedSamples = state.ConsecutiveSamples,
        requiredSamples = RestartStabilityObservation.RequiredSamples,
        candidate = state.Candidate is null ? null : Window(state.Candidate),
        deadlineQpc, endedQpc, diagnosticOnly = true, failedTrial = true, rejectionRetained = true,
        cleanupFollows = true, watermark, tailCount, callbackDropped, publicationFaults, journalDropped
    };

    public static string Serialize(object record) => JsonSerializer.Serialize(record);
}
