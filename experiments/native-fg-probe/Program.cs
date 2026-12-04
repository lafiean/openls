using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using OpenLs;

namespace NativeFgProbe;

internal static class Program
{
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    private const uint GaRoot = 2;
    private const uint GaRootOwner = 3;
    // The stop callback is an intentional toggle-off, so `false` must be classified
    // from evidence instead of rejected generically. Five seconds is a bounded,
    // diagnostic deadline: the observed stop callback arrived in 0.13 ms and the
    // observed initial active callback in 25.8 ms.
    private const double RestartCallbackSeconds = 5;
    private const int CallbackHistoryLimit = 256;
    private sealed class FocusRejectedException(FocusDecision decision) : InvalidOperationException(
        decision.Detail + " See journal focus record.")
    {
        public FocusDecision Decision { get; } = decision;
    }
    private sealed record Status(int Value, nint Hwnd, int Error, long Qpc, long Sequence);
    private sealed record CallResult(object? Returned, long Requested, long Started, long Ended);
    private static Status? status;
    private static readonly object callbackGate = new();
    private static long callbackSequence;
    private static long callbackHistoryDropped;
    private static int callbacksInFlight;
    private static long callbackPublicationFaults;
    private static readonly ConcurrentQueue<Status> callbackHistory = new();
    // Root until process exit, including late callbacks after UnInit. No library unload.
    private static Native.StatusListener? callback;

    private static WindowObservation ObserveWindow(nint hwnd)
    {
        if (hwnd == 0 || !IsWindow(hwnd)) return WindowObservation.Missing((long)hwnd);
        return new WindowObservation((long)hwnd, Native.WindowPid(hwnd), true, IsWindowVisible(hwnd),
            (long)GetAncestor(hwnd, GaRoot), (long)GetAncestor(hwnd, GaRootOwner), Native.WinClass(hwnd));
    }

    // Runs on the native owner only. Drains query error information before the next
    // native call so it is attributed to this observation, not to a later operation.
    private static (nint Hwnd, string? Error) QueryEngineForegroundOnCurrentThread()
    {
        try
        {
            nint hwnd = Native.GetForegroundWindowEx();
            return (hwnd, Native.LastNativeError());
        }
        catch (Exception ex) { return (0, ex.GetType().Name + ": " + ex.Message); }
    }

    private static object WindowData(WindowObservation window) => new
    {
        hwnd = window.Hwnd, pid = window.Pid, isWindow = window.IsWindow, isVisible = window.IsVisible,
        rawKind = RestartStabilityObservation.Kind(window),
        rootHwnd = window.RootHwnd, rootOwnerHwnd = window.RootOwnerHwnd, className = window.ClassName
    };

    public static int Main(string[] args)
    {
        if (args.Length == 0 || args.Contains("--help"))
        {
            Console.WriteLine("Native FG probe (Windows x64 .NET 10). Required: --dll PATH --hwnd HWND --pid PID " +
                "--capture wgc|dxgi --trial " + string.Join('|', Options.Trials) + " --output NEW.jsonl\n" +
                "Optional: --target-a 144 --target-b 120 --multiplier-a 2 --multiplier-b 3 --delay-seconds 5 " +
                "--baseline-seconds 10 --hold-seconds 10 --timeout-seconds 180 --gpu 0 --display 0 " +
                "--scale 1.5 --scaling-type off|ls1 --sync 1 --gsync true|false --focus-policy strict|engine-output\n" +
                "Numeric bounds are diagnostic guardrails, not verified native ranges. Read README.md before testing. " +
                "The default strict focus policy rejects every foreground window except the target. A bounded " +
                "post-activation settlement (" + FocusSettlement.WindowMilliseconds + " ms, " +
                FocusSettlement.SampleMilliseconds + " ms samples) tolerates only a transient null Win32 foreground " +
                "while the target, callback and engine identity remain valid; a sustained null foreground aborts.");
            return 0;
        }
        try
        {
            bool worker = args[0] == "--worker";
            if (worker) args = args[1..];
            var options = Options.Parse(args);
            if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
                throw new PlatformNotSupportedException("Run the published win-x64 probe on a native Windows graphics desktop.");
            return worker ? Run(options) : Watch(options, args);
        }
        catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 2; }
    }

    private static int Watch(Options o, string[] args)
    {
        if (File.Exists(o.Output) || File.Exists(o.Output + ".watchdog.jsonl"))
            throw new IOException("Choose a new output filename; existing evidence is never overwritten.");
        if (!File.Exists(o.Dll) || !string.Equals(Path.GetFileName(o.Dll), "Lossless.dll", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("--dll must name the externally installed Lossless.dll.");
        Directory.CreateDirectory(Path.GetDirectoryName(o.Output)!);
        using var log = new StreamWriter(new FileStream(o.Output + ".watchdog.jsonl", FileMode.CreateNew)) { AutoFlush = true };
        void Record(object entry) => log.WriteLine(JsonSerializer.Serialize(entry));
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false };
        // Support both the published exe and `dotnet native-fg-probe.dll`.
        if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("--worker");
        foreach (string arg in args) start.ArgumentList.Add(arg);
        string cancelName = "Local\\openls-native-probe-" + Guid.NewGuid().ToString("N");
        using var stopSignal = new EventWaitHandle(false, EventResetMode.ManualReset, cancelName);
        start.Environment["OPENLS_NATIVE_PROBE_CANCEL"] = cancelName;
        using var child = new Process { StartInfo = start };
        long cancelledAt = 0;
        ConsoleCancelEventHandler cancel = (_, e) =>
        {
            e.Cancel = true;
            stopSignal.Set();
            Interlocked.CompareExchange(ref cancelledAt, Stopwatch.GetTimestamp(), 0);
        };
        Console.CancelKeyPress += cancel;
        bool launched = false;
        try
        {
            child.Start();
            launched = true;
            Record(new { kind = "watchdog_start", utc = DateTimeOffset.UtcNow, qpc = Stopwatch.GetTimestamp(),
                childPid = child.Id, timeoutSeconds = o.TimeoutSeconds, frequency = Stopwatch.Frequency });
            var elapsed = Stopwatch.StartNew();
            while (!child.WaitForExit(200))
            {
                bool timedOut = elapsed.Elapsed.TotalSeconds >= o.TimeoutSeconds;
                if (stopSignal.WaitOne(0)) Interlocked.CompareExchange(ref cancelledAt, Stopwatch.GetTimestamp(), 0);
                long stopped = Interlocked.Read(ref cancelledAt);
                bool cancelExpired = stopped != 0 && Stopwatch.GetElapsedTime(stopped).TotalSeconds >= 8;
                if (!timedOut && !cancelExpired) continue;
                try { child.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
                bool reaped = child.WaitForExit(5000);
                Record(new { kind = "forced_termination", utc = DateTimeOffset.UtcNow, qpc = Stopwatch.GetTimestamp(),
                    reason = timedOut ? "timeout" : "cancel_grace_expired", reaped });
                return timedOut ? 124 : 125;
            }
            Record(new { kind = "watchdog_exit", utc = DateTimeOffset.UtcNow, qpc = Stopwatch.GetTimestamp(), exitCode = child.ExitCode });
            return child.ExitCode;
        }
        finally
        {
            Console.CancelKeyPress -= cancel;
            // A parent-side logging/monitoring failure must not orphan active native capture.
            if (launched && !child.HasExited)
            {
                stopSignal.Set();
                try { child.Kill(entireProcessTree: true); child.WaitForExit(5000); }
                catch (InvalidOperationException) { }
            }
        }
    }

    private static int Run(Options o)
    {
        using var log = new Journal(o.Output);
        using var stopped = EventWaitHandle.OpenExisting(Environment.GetEnvironmentVariable("OPENLS_NATIVE_PROBE_CANCEL")
            ?? throw new InvalidOperationException("The worker must be started by its watchdog."));
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; stopped.Set(); };
        Console.CancelKeyPress += cancel;
        CoreThread? core = null;
        bool initialized = false;
        bool uninitReturned = false;
        int result = 3;
        var trial = Trial.Create(o);

        string? lastFocusSignature = null;

        (nint Hwnd, string? Error) EngineForeground()
        {
            if (core is null) return (0, "core thread not started");
            try
            {
                // Re-entrant Invoke runs inline on the native owner; this guard is also
                // evaluated inside an ApplySettings dispatch and must not deadlock.
                return core.IsCoreThread
                    ? QueryEngineForegroundOnCurrentThread()
                    : core.Invoke(QueryEngineForegroundOnCurrentThread);
            }
            catch (Exception ex) { return (0, ex.GetType().Name + ": " + ex.Message); }
        }

        FocusObservation ObserveFocus(bool includeEngine, bool alwaysQueryEngine = false)
        {
            nint foreground = Native.GetForegroundWindow();
            WindowObservation? engine = null;
            string? engineError = null;
            if (includeEngine && (alwaysQueryEngine || foreground != o.Hwnd))
            {
                var (hwnd, error) = EngineForeground();
                engine = ObserveWindow(hwnd);
                engineError = error;
            }
            var s = Volatile.Read(ref status);
            CallbackObservation callback = s is null
                ? new CallbackObservation(null, null, 0, -1)
                : new CallbackObservation(s.Value, s.Error, s.Hwnd.ToInt64(),
                    (long)Stopwatch.GetElapsedTime(s.Qpc).TotalMilliseconds, s.Qpc, s.Sequence);
            return new FocusObservation(o.Pid, Environment.ProcessId, (long)Native.GetConsoleWindow(),
                ObserveWindow(o.Hwnd), ObserveWindow(foreground), engine, engineError, callback);
        }

        (FocusDecision Decision, FocusObservation Observation) Guard(
            FocusRequirement requirement, bool includeEngine, string purpose = "guard", bool forceLog = false)
        {
            log.Check();
            if (stopped.WaitOne(0)) throw new OperationCanceledException();
            FocusObservation observation = ObserveFocus(includeEngine);
            FocusDecision decision = FocusGuard.Evaluate(observation, requirement, o.AllowEngineOutput);
            if (!decision.Allowed || forceLog || decision.Signature != lastFocusSignature)
            {
                log.Add("focus", new
                {
                    purpose, requirement = requirement.ToString(), policy = o.FocusPolicy,
                    verdict = decision.Allowed ? "allow" : "deny", code = decision.Code,
                    foregroundKind = decision.ForegroundKind, detail = decision.Detail,
                    target = WindowData(observation.Target), foreground = WindowData(observation.Foreground),
                    engineForeground = observation.EngineForeground is null
                        ? null : WindowData(observation.EngineForeground),
                    engineError = observation.EngineError,
                    callback = CallbackData(observation.Callback),
                    probePid = observation.ProbePid, consoleHwnd = observation.ConsoleHwnd
                });
                lastFocusSignature = decision.Signature;
            }
            if (stopped.WaitOne(0)) throw new OperationCanceledException();
            if (!decision.Allowed) throw new FocusRejectedException(decision);
            return (decision, observation);
        }

        void Target(bool requireActive)
        {
            Guard(requireActive ? FocusRequirement.ActiveTarget : FocusRequirement.OwnershipOnly, requireActive);
        }

        // One bounded decision window per real activation. It never runs during an
        // ordinary active phase and never submits settings; a sustained null
        // foreground is a failure, not a new steady state.
        void Settle(string phase, long activationQpc)
        {
            long started = Stopwatch.GetTimestamp();
            string? lastCode = null;
            int samples = 0;
            log.Add("focus_settlement_begin", new
            {
                phase, windowMs = FocusSettlement.WindowMilliseconds, sampleMs = FocusSettlement.SampleMilliseconds,
                activationAgeMs = Stopwatch.GetElapsedTime(activationQpc).TotalMilliseconds
            });
            while (true)
            {
                log.Check();
                if (stopped.WaitOne(0)) throw new OperationCanceledException();
                FocusObservation observation = ObserveFocus(includeEngine: true);
                double elapsedMs = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                SettlementStep step = FocusSettlement.Evaluate(
                    observation, elapsedMs, FocusSettlement.WindowMilliseconds, o.AllowEngineOutput);
                samples++;
                if (step.Code != lastCode || step.IsTerminal)
                {
                    log.Add("focus_settlement", new
                    {
                        phase, windowMs = FocusSettlement.WindowMilliseconds,
                        sampleMs = FocusSettlement.SampleMilliseconds, sample = samples, elapsedMs,
                        activationAgeMs = Stopwatch.GetElapsedTime(activationQpc).TotalMilliseconds,
                        verdict = step.Verdict.ToString().ToLowerInvariant(), code = step.Code, detail = step.Detail,
                        target = WindowData(observation.Target), foreground = WindowData(observation.Foreground),
                        engineForeground = observation.EngineForeground is null
                            ? null : WindowData(observation.EngineForeground),
                        engineError = observation.EngineError,
                        callback = CallbackData(observation.Callback),
                        probePid = observation.ProbePid, consoleHwnd = observation.ConsoleHwnd
                    });
                    lastCode = step.Code;
                }
                if (step.Verdict == SettlementVerdict.Settled) return;
                if (step.Verdict == SettlementVerdict.Abort)
                    throw new InvalidOperationException(step.Detail + " See journal focus_settlement record.");
                if (stopped.WaitOne((int)FocusSettlement.SampleMilliseconds)) throw new OperationCanceledException();
            }
        }

        void Wait(double seconds, bool active)
        {
            long begin = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(begin).TotalSeconds < seconds)
            {
                Target(active);
                if (stopped.WaitOne(50)) throw new OperationCanceledException();
            }
        }

        static object CallbackData(CallbackObservation callback) => new
        {
            status = callback.Status, error = callback.Error, hwnd = callback.Hwnd,
            ageMs = callback.AgeMilliseconds, qpc = callback.Qpc, sequence = callback.Sequence
        };

        static CallbackObservation ToCallback(Status? observed) => observed is null
            ? new CallbackObservation(null, null, 0, -1)
            : new CallbackObservation(observed.Value, observed.Error, observed.Hwnd.ToInt64(),
                (long)Stopwatch.GetElapsedTime(observed.Qpc).TotalMilliseconds, observed.Qpc, observed.Sequence);

        // Returns the first callback strictly newer than the pre-request callback and
        // at or after the actual native call start. History overflow is rejected
        // before any item is accepted, because a dropped item could have been the
        // true first transition. A missing callback returns null at the deadline.
        Status? WaitFirstFresh(long callStartedQpc, long beforeSequence, long droppedBefore, double deadlineSeconds)
        {
            long begin = Stopwatch.GetTimestamp();
            while (true)
            {
                if (stopped.WaitOne(0)) throw new OperationCanceledException();
                if (Interlocked.Read(ref callbackHistoryDropped) != droppedBefore ||
                    Interlocked.Read(ref callbackPublicationFaults) != 0)
                    throw new InvalidOperationException(
                        "Callback history overflow or publication fault; transition evidence is incomplete.");
                lock (callbackGate)
                {
                    if (callbackHistory.TryPeek(out Status? head))
                    {
                        if (head.Sequence > beforeSequence && head.Qpc >= callStartedQpc)
                        {
                            if (callbackHistory.TryDequeue(out Status? fresh)) return fresh;
                            continue;
                        }
                        callbackHistory.TryDequeue(out _);
                        continue;
                    }
                }
                if (Stopwatch.GetElapsedTime(begin).TotalSeconds >= deadlineSeconds) return null;
                if (stopped.WaitOne(10)) throw new OperationCanceledException();
            }
        }

        List<CallbackObservation> DrainHistory(long afterSequence, long droppedBefore)
        {
            var drained = new List<CallbackObservation>();
            lock (callbackGate)
            {
                while (true)
                {
                    if (Interlocked.Read(ref callbackHistoryDropped) != droppedBefore ||
                        Interlocked.Read(ref callbackPublicationFaults) != 0)
                        throw new InvalidOperationException(
                            "Callback history overflow or publication fault; transition evidence is incomplete.");
                    if (!callbackHistory.TryDequeue(out Status? observed)) break;
                    if (observed.Sequence > afterSequence) drained.Add(ToCallback(observed));
                }
                if (Interlocked.Read(ref callbackHistoryDropped) != droppedBefore ||
                    Interlocked.Read(ref callbackPublicationFaults) != 0)
                    throw new InvalidOperationException("Callback history overflow or publication fault; transition evidence is incomplete.");
                return drained;
            }
        }

        CallResult InvokeLogged(string id, string name, Func<object?> work, object? arguments,
            bool cleanup, bool rejectFalse)
        {
            long requested = Stopwatch.GetTimestamp();
            log.Add("call_request", new { id, name, requested, arguments });
            return core!.Invoke(() =>
            {
                // Clear any pre-existing thread-local information before the focus guard,
                // so a guard query can never be attributed to this operation.
                string? priorError = Native.LastNativeError();
                if (!cleanup && stopped.WaitOne(0)) throw new OperationCanceledException();
                if (name == "ApplySettings" && !id.StartsWith("restart-")) Target(id != "initial");
                long started = Stopwatch.GetTimestamp();
                log.Add("call_start", new { id, name, requested, started, priorError, arguments });
                object? returned = null;
                Exception? failure = null;
                try { returned = work(); } catch (Exception ex) { failure = ex; }
                long ended = Stopwatch.GetTimestamp();
                // Must happen here, before dispatching another call, on the native calling thread.
                string? nativeError = Native.LastNativeError();
                log.Add("call_end", new { id, name, requested, started, ended,
                    dispatchMs = Stopwatch.GetElapsedTime(requested, started).TotalMilliseconds,
                    durationMs = Stopwatch.GetElapsedTime(started, ended).TotalMilliseconds,
                    returnKind = name is "ApplySettings" or "UnInit" ? "void" : "bool", returned, nativeError,
                    exception = failure == null ? null : new { type = failure.GetType().Name, failure.Message, failure.HResult } });
                if (failure != null) throw failure;
                if (nativeError != null) throw new InvalidOperationException("Native error information recorded; see call_end.");
                if (rejectFalse && returned is false) throw new InvalidOperationException(name + " returned false.");
                return new CallResult(returned, requested, started, ended);
            });
        }

        object? Call(string id, string name, Func<object?> work, object? arguments = null, bool cleanup = false)
            => InvokeLogged(id, name, work, arguments, cleanup, rejectFalse: true).Returned;

        // The only stop path. It exposes the call window and lets ActivateOutcome
        // decide about `false`; every other call keeps the generic rejection.
        CallResult CallStop(string id, Func<bool> work)
            => InvokeLogged(id, "Activate", () => work(),
                new { hwnd = o.Hwnd.ToInt64(), form = "explicit-target" }, cleanup: false, rejectFalse: false);

        // Restart activation keeps the generic `false` rejection and then requires a
        // fresh active callback naming the target.
        CallResult CallActivate(string id, Func<bool> work)
            => InvokeLogged(id, "Activate", () => work(),
                new { hwnd = o.Hwnd.ToInt64(), form = "explicit-target" }, cleanup: false, rejectFalse: true);

        void Apply(string id, Setting setting) => Call(id, "ApplySettings", () =>
        {
            setting.Profile(o).Apply();
            return null;
        }, setting.Arguments(o));

        // WIN-001-C9 diagnostic restart control. The stop is classified from a fresh
        // disabled callback; `false` is never accepted on its own. The guard, the
        // observed-status sequence check and the native call all execute on the STA
        // with no dispatch between them. No settlement grace is reused and the focus
        // policy is never relaxed.
        void Restart(int step)
        {
            string stopId = "restart-stop-" + step;
            long droppedBeforeStop = Interlocked.Read(ref callbackHistoryDropped);
            if (droppedBeforeStop != 0 || Interlocked.Read(ref callbackPublicationFaults) != 0)
                throw new InvalidOperationException(
                    "Callback history overflow preceded the restart stop; transition evidence is incomplete.");
            long stopNativeStart = 0;
            FocusDecision preStopDecision = null!;
            FocusObservation preStopObservation = null!;
            CallResult stop = CallStop(stopId, () =>
            {
                (preStopDecision, preStopObservation) = Guard(FocusRequirement.ActiveTarget, includeEngine: true,
                    purpose: "pre-restart-stop", forceLog: true);
                long guardSequence = preStopObservation.Callback.Sequence;
                long latestSequence = Interlocked.Read(ref callbackSequence);
                long droppedNow = Interlocked.Read(ref callbackHistoryDropped);
                log.Add("restart_stop_precheck", new
                {
                    id = stopId, purpose = "pre-restart-stop", guardSequence, latestSequence,
                    ordered = latestSequence == guardSequence, droppedBefore = droppedBeforeStop, droppedNow,
                    before = CallbackData(preStopObservation.Callback), target = WindowData(preStopObservation.Target),
                    precheck = preStopDecision.Code
                });
                // Re-read after the journal write so the only work between this check
                // and the native call is the timestamp and the call itself.
                long checkedSequence, checkedDropped;
                lock (callbackGate)
                {
                    checkedSequence = callbackSequence;
                    checkedDropped = callbackHistoryDropped;
                }
                if (checkedDropped != droppedBeforeStop || Interlocked.Read(ref callbackPublicationFaults) != 0 || Volatile.Read(ref callbacksInFlight) != 0)
                    throw new InvalidOperationException(
                        "Callback history overflow on the native thread immediately before the restart stop; " +
                        "transition evidence is incomplete.");
                if (checkedSequence != guardSequence)
                    throw new InvalidOperationException(
                        "Observed status changed between the pre-stop focus evaluation and the stop call on the " +
                        "native thread; retry the guard instead of bypassing it.");
                stopNativeStart = Stopwatch.GetTimestamp();
                return Native.Activate(o.Hwnd);
            });

            Status? afterStop = WaitFirstFresh(stopNativeStart, preStopObservation.Callback.Sequence,
                droppedBeforeStop, RestartCallbackSeconds);
            if (afterStop is not null) Wait(1, false); // exploratory teardown interval; not a completion signal
            List<CallbackObservation> lateStop = DrainHistory(
                afterStop?.Sequence ?? preStopObservation.Callback.Sequence, droppedBeforeStop);
            double stopElapsed = afterStop is null
                ? double.PositiveInfinity
                : Stopwatch.GetElapsedTime(stopNativeStart, afterStop.Qpc).TotalMilliseconds;
            ActivateDecision stopDecision = ActivateOutcome.Evaluate(new ActivateEvidence(
                ActivateIntent.Disengage, (bool)stop.Returned!, NativeError: null, ObserveWindow(o.Hwnd), o.Pid,
                preStopDecision, preStopObservation.Callback, ToCallback(afterStop), lateStop, stopNativeStart,
                stopElapsed, RestartCallbackSeconds * 1000));
            object stopEvidence = new
            {
                id = stopId, returned = stop.Returned, accepted = stopDecision.Accepted, code = stopDecision.Code,
                detail = stopDecision.Detail, callStartedQpc = stopNativeStart, elapsedMs = stopElapsed,
                deadlineMs = RestartCallbackSeconds * 1000,
                before = CallbackData(preStopObservation.Callback), after = CallbackData(ToCallback(afterStop)),
                late = lateStop.Select(item => CallbackData(item)).ToArray(),
                target = WindowData(ObserveWindow(o.Hwnd)), precheck = preStopDecision.Code
            };
            if (!stopDecision.Accepted)
            {
                log.Add("restart_stop_rejected", stopEvidence);
                throw new InvalidOperationException(stopDecision.Detail + " See restart_stop_rejected record.");
            }
            log.Add("restart_stop", stopEvidence);

            // The restart apply keeps an explicit target-identity check; the generic
            // ApplySettings branch skips it for restart-prefixed ids.
            Guard(FocusRequirement.OwnershipOnly, includeEngine: false, purpose: "pre-restart-apply", forceLog: true);
            Call("restart-apply-" + step, "ApplySettings",
                () => { trial.Initial.Profile(o).Apply(); return null; }, trial.Initial.Arguments(o));

            long restartWatermark;
            lock (callbackGate)
            {
                long stoppedSequence = lateStop.Count == 0 ? afterStop!.Sequence : lateStop[^1].Sequence;
                if (callbackSequence != stoppedSequence || callbackHistoryDropped != droppedBeforeStop ||
                    Interlocked.Read(ref callbackPublicationFaults) != 0 ||
                    Volatile.Read(ref callbacksInFlight) != 0 ||
                    status is not { Value: 0, Error: 0, Hwnd: 0 })
                    throw new InvalidOperationException("Callback evidence changed after the classified restart stop.");
                restartWatermark = callbackSequence;
                Volatile.Write(ref status, null);
            }
            long droppedBeforeStart = Interlocked.Read(ref callbackHistoryDropped);
            if (droppedBeforeStart != 0 || Interlocked.Read(ref callbackPublicationFaults) != 0)
                throw new InvalidOperationException(
                    "Callback history overflow preceded the restart activation; transition evidence is incomplete.");
            long startNativeStart = 0;
            long startBeforeSequence = 0;
            FocusDecision startPreDecision = null!;
            FocusObservation startPreObservation = null!;
            CallResult start = CallActivate("restart-start-" + step, () =>
            {
                // Restart activation requires the exact target foreground. This is the
                // ordinary strict pre-activation requirement: no settlement grace and
                // no relaxed foreground kind is substituted.
                (startPreDecision, startPreObservation) = Guard(FocusRequirement.TargetForeground,
                    includeEngine: false, purpose: "pre-restart-start", forceLog: true);
                if (startPreObservation.Target != preStopObservation.Target)
                    throw new InvalidOperationException("Target identity changed across restart.");
                lock (callbackGate)
                {
                    startBeforeSequence = callbackSequence;
                    if (callbackHistoryDropped != droppedBeforeStart || Interlocked.Read(ref callbackPublicationFaults) != 0 || Volatile.Read(ref callbacksInFlight) != 0 ||
                        (status is not null && status.Sequence != startPreObservation.Callback.Sequence) ||
                        startBeforeSequence != restartWatermark)
                        throw new InvalidOperationException("Callback evidence changed before restart activation.");
                }
                if (stopped.WaitOne(0)) throw new OperationCanceledException();
                startNativeStart = Stopwatch.GetTimestamp();
                return Native.Activate(o.Hwnd);
            });
            Status? afterStart = WaitFirstFresh(startNativeStart, startBeforeSequence,
                droppedBeforeStart, RestartCallbackSeconds);
            List<CallbackObservation> lateStart = DrainHistory(
                afterStart?.Sequence ?? startBeforeSequence, droppedBeforeStart);
            double startElapsed = afterStart is null
                ? double.PositiveInfinity
                : Stopwatch.GetElapsedTime(startNativeStart, afterStart.Qpc).TotalMilliseconds;
            ActivateDecision startDecision = ActivateOutcome.Evaluate(new ActivateEvidence(
                ActivateIntent.Engage, (bool)start.Returned!, NativeError: null, ObserveWindow(o.Hwnd), o.Pid,
                startPreDecision, new CallbackObservation(null, null, 0, -1, 0, startBeforeSequence),
                ToCallback(afterStart), lateStart, startNativeStart, startElapsed, RestartCallbackSeconds * 1000));
            object startEvidence = new
            {
                id = "restart-start-" + step, returned = start.Returned, accepted = startDecision.Accepted,
                code = startDecision.Code, detail = startDecision.Detail, callStartedQpc = startNativeStart,
                elapsedMs = startElapsed, deadlineMs = RestartCallbackSeconds * 1000,
                beforeSequence = startBeforeSequence, after = CallbackData(ToCallback(afterStart)),
                late = lateStart.Select(item => CallbackData(item)).ToArray(),
                target = WindowData(ObserveWindow(o.Hwnd)), precheck = startPreDecision.Code,
                precheckTarget = WindowData(startPreObservation.Target)
            };
            if (!startDecision.Accepted)
            {
                log.Add("restart_start_rejected", startEvidence);
                throw new InvalidOperationException(startDecision.Detail + " See restart_start_rejected record.");
            }
            // No settlement grace is reused: the ordinary active policy must hold
            // immediately. This runs before the accepted record so an acceptance is
            // never followed by a focus denial.
            log.Add("restart_engagement", startEvidence); // engagement is separate from focus acceptance
            try
            {
                Guard(FocusRequirement.ActiveTarget, includeEngine: true, purpose: "post-restart-start", forceLog: true);
            }
            catch (FocusRejectedException ex) when (ex.Decision.Code is
                "foreground-not-target" or "engine-output-focused-strict-policy")
            {
                // The ordinary guard has already journaled denial. This always throws
                // again, even if diagnostics subsequently observe allowed focus.
                log.Add("restart_start_rejected", new { id = "restart-start-" + step, accepted = false,
                    code = ex.Decision.Code, detail = ex.Decision.Detail, engagementObserved = true });
                try
                {
                    ObserveRejectedRestart(start, startNativeStart, startBeforeSequence,
                        startPreObservation.Target, afterStart!, lateStart, step);
                }
                catch (Exception diagnosticError)
                {
                    log.Add("restart_stability_error", new { step, diagnosticError.Message, diagnosticOnly = true, failedTrial = true, rejectionRetained = true });
                }
                throw;
            }
            log.Add("restart_start", startEvidence);
        }

        // WIN-001-C11 diagnostic-only stability observation. It never accepts the
        // restart: the original exception is rethrown and normal cleanup follows.
        // Only read-only foreground/window/engine queries run here.
        void ObserveRejectedRestart(CallResult start, long nativeStart, long beforeSequence,
            WindowObservation originalTarget, Status first, List<CallbackObservation> tail, int step)
        {
            long deadline = checked(start.Ended +
                Stopwatch.Frequency * RestartStabilityObservation.WindowMilliseconds / 1000);
            long minimumSeparationQpc = RestartStabilityObservation.MinimumSeparationQpc(Stopwatch.Frequency);
            var all = new List<CallbackObservation> { ToCallback(first) };
            all.AddRange(tail);
            string reason = "observation-error";
            int sample = 0;
            var state = RestartStabilityState.Initial;
            log.Add("restart_stability_begin", new
            {
                step, restartReturnedQpc = start.Ended, deadlineQpc = deadline,
                windowMs = RestartStabilityObservation.WindowMilliseconds,
                sampleMs = RestartStabilityObservation.SampleMilliseconds,
                requiredSamples = RestartStabilityObservation.RequiredSamples,
                minimumSeparationMs = RestartStabilityObservation.MinimumSampleSeparationMilliseconds,
                diagnosticOnly = true, failedTrial = true, rejectionRetained = true,
                originalRejection = "restart_start_rejected", nativeCalls = "diagnostic-queries-only"
            });
            try
            {
                while (true)
                {
                    log.Check();
                    if (stopped.WaitOne(0)) { reason = "cancelled"; break; }
                    if (Stopwatch.GetTimestamp() >= deadline) { reason = "deadline"; break; }
                    var observed = core!.Invoke(() =>
                    {
                        long begin = Stopwatch.GetTimestamp();
                        if (begin >= deadline || stopped.WaitOne(0))
                            return (Begin: begin, End: begin, Focus: (FocusObservation?)null);
                        var focus = ObserveFocus(includeEngine: true, alwaysQueryEngine: true);
                        return (Begin: begin, End: Stopwatch.GetTimestamp(), Focus: (FocusObservation?)focus);
                    });
                    if (observed.Focus is null)
                    { reason = stopped.WaitOne(0) ? "cancelled" : "deadline"; break; }
                    long watermark, dropped, publicationFaults;
                    int inFlight;
                    bool tailOverflow = false;
                    CallbackObservation latest;
                    lock (callbackGate)
                    {
                        while (callbackHistory.TryDequeue(out Status? item))
                        {
                            if (all.Count >= CallbackHistoryLimit) { tailOverflow = true; break; }
                            all.Add(ToCallback(item));
                        }
                        watermark = callbackSequence;
                        inFlight = Volatile.Read(ref callbacksInFlight);
                        dropped = callbackHistoryDropped;
                        publicationFaults = Interlocked.Read(ref callbackPublicationFaults);
                        latest = ToCallback(status);
                    }
                    // The callback snapshot follows the window interval. If a callback
                    // arrived in between, fail closed rather than invent atomicity.
                    var focusSnapshot = observed.Focus with { Callback = latest };
                    var decision = RestartStabilityObservation.Evaluate(state, focusSnapshot, originalTarget, all,
                        beforeSequence, watermark, nativeStart, observed.Begin, observed.End, deadline,
                        dropped + publicationFaults + log.DroppedRecords + (tailOverflow || inFlight != 0 ? 1 : 0),
                        stopped.WaitOne(0), o.AllowEngineOutput, minimumSeparationQpc);
                    state = decision.State;
                    sample++;
                    log.Add("restart_stability_sample", new { step, sample, intervalStartQpc = observed.Begin,
                        intervalEndQpc = observed.End, restartReturnedQpc = start.Ended, deadlineQpc = deadline,
                        elapsedMs = Stopwatch.GetElapsedTime(start.Ended, observed.End).TotalMilliseconds,
                        verdict = decision.Verdict.ToString().ToLowerInvariant(), code = decision.Code,
                        terminal = decision.Terminal, consecutive = state.ConsecutiveSamples,
                        requiredSamples = RestartStabilityObservation.RequiredSamples,
                        minimumSeparationMs = RestartStabilityObservation.MinimumSampleSeparationMilliseconds,
                        candidate = state.Candidate is null ? null : WindowData(state.Candidate),
                        foregroundKind = decision.ForegroundKind,
                        rawForegroundKind = RestartStabilityObservation.Kind(focusSnapshot.Foreground),
                        target = WindowData(focusSnapshot.Target), originalTarget = WindowData(originalTarget),
                        foreground = WindowData(focusSnapshot.Foreground),
                        engineForeground = focusSnapshot.EngineForeground is null ? null : WindowData(focusSnapshot.EngineForeground),
                        engineError = focusSnapshot.EngineError, beforeSequence, watermark,
                        callback = CallbackData(latest), tailCount = all.Count, tail = all.Select(CallbackData).ToArray(),
                        callbackPublicationInFlight = inFlight, publicationFaults, contradicted = decision.Code == "callback-contradicted",
                        callbackDropped = dropped, tailOverflow, journalDropped = log.DroppedRecords,
                        diagnosticOnly = true, failedTrial = true, rejectionRetained = true });
                    reason = decision.Code;
                    if (decision.Terminal) break;
                    double remaining = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), deadline).TotalMilliseconds;
                    if (remaining <= 0) { reason = "deadline"; break; }
                    if (stopped.WaitOne((int)Math.Min(RestartStabilityObservation.SampleMilliseconds, Math.Ceiling(remaining))))
                    { reason = "cancelled"; break; }
                }
            }
            catch
            {
                reason = "observation-error";
                throw;
            }
            finally
            {
                log.Add("restart_stability_end", new { step, samples = sample, reason,
                    confirmedSamples = state.ConsecutiveSamples, requiredSamples = RestartStabilityObservation.RequiredSamples,
                    candidate = state.Candidate is null ? null : WindowData(state.Candidate),
                    deadlineQpc = deadline, endedQpc = Stopwatch.GetTimestamp(),
                    diagnosticOnly = true, failedTrial = true, rejectionRetained = true, cleanupFollows = true,
                    watermark = Interlocked.Read(ref callbackSequence), tailCount = all.Count,
                    callbackDropped = Interlocked.Read(ref callbackHistoryDropped),
                    publicationFaults = Interlocked.Read(ref callbackPublicationFaults), journalDropped = log.DroppedRecords });
            }
        }

        try
        {
            using var dll = File.OpenRead(o.Dll);
            string engineHash = Convert.ToHexString(SHA256.HashData(dll));
            var version = FileVersionInfo.GetVersionInfo(o.Dll);
            string assemblyHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Assembly.GetExecutingAssembly().Location)));
            log.Add("session", new { schema = 1, frequency = Stopwatch.Frequency, outputPid = Environment.ProcessId,
                sourcePid = o.Pid, hwnd = o.Hwnd.ToInt64(), engineSha256 = engineHash, version.FileVersion, version.ProductVersion,
                probeSha256 = assemblyHash, os = RuntimeInformation.OSDescription, runtime = RuntimeInformation.FrameworkDescription,
                o.Capture, o.Trial, o.FocusPolicy, o.DelaySeconds, o.BaselineSeconds, o.HoldSeconds,
                initial = trial.Initial.Arguments(o), changed = trial.Changed.Arguments(o),
                settingsAdoption = "unverified", internalCaptureContinuity = "unobservable via declared ABI" });
            nint module = Native.LoadCore(o.Dll);
            if (module == 0) throw new InvalidOperationException("LoadCore Win32 error " + Marshal.GetLastWin32Error());
            // Bind every shared Lossless.dll import to exactly the hashed module, never an accidental local DLL.
            NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,
                (name, _, _) => name == "Lossless.dll" ? module : 0);
            string? missing = Native.VerifyExports(module);
            log.Add("exports", new { missing, names = Native.AllExports, signatureCompatibility = "unverified" });
            if (missing != null) throw new InvalidOperationException("Missing export " + missing);
            core = new CoreThread();
            core.Start();
            callback = (value, hwnd, iw, ih, ow, oh, resized, scale, error) =>
            {
                // Timestamp entry, not publication: a callback waiting for the gate
                // must never acquire false post-request freshness. Overlap poisons
                // restart evidence rather than claiming an undocumented native order.
                long arrived = Stopwatch.GetTimestamp();
                if (Interlocked.Increment(ref callbacksInFlight) != 1)
                    Interlocked.Increment(ref callbackPublicationFaults);
                try
                {
                    lock (callbackGate)
                    {
                        long sequence = Interlocked.Increment(ref callbackSequence);
                        var observed = new Status(value, hwnd, error, arrived, sequence);
                        Volatile.Write(ref status, observed);
                        // Bounded history is transition evidence only; an overflow is a
                        // hard failure because the first fresh callback may have been lost.
                        callbackHistory.Enqueue(observed);
                        while (callbackHistory.Count > CallbackHistoryLimit)
                            if (callbackHistory.TryDequeue(out _)) Interlocked.Increment(ref callbackHistoryDropped);
                        log.Add("callback", new { status = value, hwnd = hwnd.ToInt64(), inputWidth = iw, inputHeight = ih,
                            outputWidth = ow, outputHeight = oh, resized, scale, error, sequence, qpc = observed.Qpc });
                    }
                }
                catch { Interlocked.Increment(ref callbackPublicationFaults); /* Never cross the native callback ABI. */ }
                finally { Interlocked.Decrement(ref callbacksInFlight); }
            };
            Call("init", "Init", () => Native.Init(callback));
            initialized = true;
            log.Add("focus_delay", new { seconds = o.DelaySeconds });
            Console.WriteLine($"Probe PID {Environment.ProcessId}; focus target now. Trial {o.Trial}; Ctrl+C stops.");
            Wait(o.DelaySeconds, false);
            // The engine has not been activated yet, so only the exact target is accepted.
            Guard(FocusRequirement.TargetForeground, includeEngine: false);
            Apply("initial", trial.Initial);
            // Drop Init status; an active callback from this activation is required.
            Volatile.Write(ref status, null);
            Call("activate", "Activate", () => { Target(false); return Native.Activate(o.Hwnd); });
            long activation = Stopwatch.GetTimestamp();
            while (Volatile.Read(ref status) is not { Value: 2, Error: 0 } s || s.Hwnd != o.Hwnd)
            {
                if (Stopwatch.GetElapsedTime(activation).TotalSeconds > 15) throw new TimeoutException("No matching active callback.");
                Wait(0.05, false);
            }
            // The active requirement begins here; allow only this bounded, identity-checked
            // settlement for the transient null Win32 foreground observed after activation.
            Settle("post-activation", activation);
            log.Add("phase", new { name = "baseline", baselineOutput = "requires external trace/content review" });
            Wait(o.BaselineSeconds, true);
            for (int step = 1; step <= 2; step++)
            {
                Target(true);
                log.Add("phase", new { name = "change-" + step });
                if (o.Trial == "restart")
                {
                    Restart(step);
                }
                else if (o.Trial != "baseline") Apply("change-" + step, step == 1 ? trial.Changed : trial.Initial);
                // Continue observing after settings submit; do not stop early solely because the core pauses/goes off.
                // That status is evidence. The next live submission still requires active/foreground state.
                Wait(o.HoldSeconds, false);
            }
            log.Add("observation_end", new { settingsAdoption = "requires external evidence", continuity = "unclassified" });
            result = 0;
        }
        catch (Exception ex)
        {
            bool cancelled = stopped.WaitOne(0) || ex is OperationCanceledException;
            log.Add(cancelled ? "cancelled" : "failure", new { type = ex.GetType().Name, ex.Message, ex.HResult });
            result = cancelled ? 4 : 3;
        }
        finally
        {
            if (initialized && core != null)
            {
                try { Call("uninit", "UnInit", () => { Native.UnInit(); return null; }, cleanup: true); uninitReturned = true; }
                catch (Exception ex) { log.Add("cleanup_failure", new { ex.Message }); result = 3; }
            }
            if (core != null) core.Dispose();
            log.Add("session_end", new { exitCode = result, uninitReturned, latestStatus = Volatile.Read(ref status)?.Value });
            Console.CancelKeyPress -= cancel;
            GC.KeepAlive(callback);
        }
        return result;
    }
}
