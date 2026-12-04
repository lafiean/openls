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
    private sealed record Status(int Value, nint Hwnd, int Error, long Qpc);
    private static Status? status;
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

        FocusObservation ObserveFocus(bool includeEngine)
        {
            nint foreground = Native.GetForegroundWindow();
            WindowObservation? engine = null;
            string? engineError = null;
            if (includeEngine && foreground != o.Hwnd)
            {
                var (hwnd, error) = EngineForeground();
                engine = ObserveWindow(hwnd);
                engineError = error;
            }
            var s = Volatile.Read(ref status);
            CallbackObservation callback = s is null
                ? new CallbackObservation(null, null, 0, -1)
                : new CallbackObservation(s.Value, s.Error, s.Hwnd.ToInt64(),
                    (long)Stopwatch.GetElapsedTime(s.Qpc).TotalMilliseconds);
            return new FocusObservation(o.Pid, Environment.ProcessId, (long)Native.GetConsoleWindow(),
                ObserveWindow(o.Hwnd), ObserveWindow(foreground), engine, engineError, callback);
        }

        void Guard(FocusRequirement requirement, bool includeEngine)
        {
            log.Check();
            if (stopped.WaitOne(0)) throw new OperationCanceledException();
            FocusObservation observation = ObserveFocus(includeEngine);
            FocusDecision decision = FocusGuard.Evaluate(observation, requirement, o.AllowEngineOutput);
            if (!decision.Allowed || decision.Signature != lastFocusSignature)
            {
                log.Add("focus", new
                {
                    requirement = requirement.ToString(), policy = o.FocusPolicy,
                    verdict = decision.Allowed ? "allow" : "deny", code = decision.Code,
                    foregroundKind = decision.ForegroundKind, detail = decision.Detail,
                    target = WindowData(observation.Target), foreground = WindowData(observation.Foreground),
                    engineForeground = observation.EngineForeground is null
                        ? null : WindowData(observation.EngineForeground),
                    engineError = observation.EngineError,
                    callback = new
                    {
                        status = observation.Callback.Status, error = observation.Callback.Error,
                        hwnd = observation.Callback.Hwnd, ageMs = observation.Callback.AgeMilliseconds
                    },
                    probePid = observation.ProbePid, consoleHwnd = observation.ConsoleHwnd
                });
                lastFocusSignature = decision.Signature;
            }
            if (stopped.WaitOne(0)) throw new OperationCanceledException();
            if (!decision.Allowed) throw new InvalidOperationException(decision.Detail + " See journal focus record.");
        }

        void Target(bool requireActive) =>
            Guard(requireActive ? FocusRequirement.ActiveTarget : FocusRequirement.OwnershipOnly, requireActive);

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
                        callback = new
                        {
                            status = observation.Callback.Status, error = observation.Callback.Error,
                            hwnd = observation.Callback.Hwnd, ageMs = observation.Callback.AgeMilliseconds
                        },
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

        object? Call(string id, string name, Func<object?> work, object? arguments = null, bool cleanup = false)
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
                if (returned is false) throw new InvalidOperationException(name + " returned false.");
                return returned;
            });
        }

        void Apply(string id, Setting setting) => Call(id, "ApplySettings", () =>
        {
            setting.Profile(o).Apply();
            return null;
        }, setting.Arguments(o));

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
                try
                {
                    Volatile.Write(ref status, new Status(value, hwnd, error, Stopwatch.GetTimestamp()));
                    log.Add("callback", new { status = value, hwnd = hwnd.ToInt64(), inputWidth = iw, inputHeight = ih,
                        outputWidth = ow, outputHeight = oh, resized, scale, error });
                }
                catch { /* Never propagate a managed exception across the native callback ABI. */ }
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
                    Call("restart-stop-" + step, "Activate", () => Native.Activate(o.Hwnd));
                    Wait(1, false); // Separate restart control only; waits run on main, never the STA.
                    Call("restart-apply-" + step, "ApplySettings", () => { trial.Initial.Profile(o).Apply(); return null; }, trial.Initial.Arguments(o));
                    Volatile.Write(ref status, null);
                    // Restart activation is a separate control: its post-activation waits are
                    // ownership-only, so no settlement grace is reused here. The ordinary active
                    // guard re-engages at the next live submission.
                    Call("restart-start-" + step, "Activate", () => { Target(false); return Native.Activate(o.Hwnd); });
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
