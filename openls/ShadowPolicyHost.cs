using System.Diagnostics;
using System.Globalization;
using OpenLs.Controller;
using OpenLs.Policy;
using OpenLs.Telemetry;

namespace OpenLs;

public sealed class ShadowPolicyHost : IDisposable
{
    private readonly EtwFps _fps;
    private readonly ShadowPolicyController _controller;
    private readonly Action<string> _log;
    private readonly Thread _thread;
    private readonly ShadowLogThrottle _logThrottle = new(TimeSpan.FromSeconds(1));
    private ShadowObservation? _latest;
    private long _sequence;
    private long _targetGeneration = long.MinValue;
    private int _stopping;
    private int _started;
    private int _joined;

    public ShadowPolicyHost(EtwFps fps, PolicySettings settings, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(fps);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(log);
        _fps = fps;
        _controller = new ShadowPolicyController(settings);
        _log = log;
        _thread = new Thread(Loop) { IsBackground = true, Name = "fg-shadow-policy" };
    }

    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0)
            throw new InvalidOperationException("Shadow policy host has already started.");
        _thread.Start();
        _log("fg-shadow: policy-only observer started; callback identity is receipt-only, so delayed same-HWND callbacks cannot be distinguished.");
        _log("fg-shadow: native capability is unknown, submission is disabled, adoption remains unknown.");
    }

    public void OnStatus(int status, long window, int errorCode,
        long targetGeneration, long targetWindow)
    {
        if (!AcceptTargetGeneration(targetGeneration)) return;
        long epoch = _controller.SessionEpoch;
        var observation = new ShadowObservation(status, window, errorCode,
            Stopwatch.GetTimestamp(), Interlocked.Increment(ref _sequence),
            targetGeneration, targetWindow, epoch);
        Volatile.Write(ref _latest, observation);
    }

    public void OnUserSessionBoundary()
    {
        _controller.InvalidateSession();
        Volatile.Write(ref _latest, null);
    }

    private bool AcceptTargetGeneration(long generation)
    {
        while (true)
        {
            long previous = Volatile.Read(ref _targetGeneration);
            if (generation < previous) return false;
            if (generation == previous) return true;
            if (Interlocked.CompareExchange(ref _targetGeneration, generation, previous) != previous)
                continue;
            if (previous != long.MinValue) _controller.InvalidateSession();
            return true;
        }
    }

    private void Loop()
    {
        while (Volatile.Read(ref _stopping) == 0)
        {
            try
            {
                EvaluateOnce();
            }
            catch (ArgumentException ex)
            {
                _log("fg-shadow: evaluation rejected (" + ex.GetType().Name + ": " + ex.Message + ")");
                break;
            }
            catch (InvalidOperationException ex)
            {
                _log("fg-shadow: evaluation failed (" + ex.GetType().Name + ": " + ex.Message + ")");
                break;
            }
            Thread.Sleep(50);
        }
    }

    private void EvaluateOnce()
    {
        TelemetrySnapshot snapshot = _fps.Snapshot;
        ShadowObservation? observation = Volatile.Read(ref _latest);
        ShadowPolicyEvaluation result = _controller.Evaluate(snapshot,
            new StopwatchClock(), observation);

        if (result.Status != ShadowEvaluationStatus.Evaluated ||
            result.SessionEpoch != _controller.SessionEpoch)
            return;

        PolicyDecision? decision = result.Decision;
        string requested = decision?.RequestedOutputFps is double fps
            ? fps.ToString("0.0", CultureInfo.InvariantCulture)
            : "none";
        string target = result.Target is { } identity
            ? $"{identity.Generation}/{identity.Window:X}"
            : "unknown";
        string line = $"fg-shadow: epoch={result.SessionEpoch} target={target} intent={result.Intent} " +
            $"policy={decision?.State.Mode.ToString() ?? "none"}/{decision?.Reason.ToString() ?? "none"} " +
            $"requestedOutputFps={requested} suitable={decision?.Measurement.Suitable.ToString() ?? "false"} " +
            $"provisionalFresh={decision?.Measurement.ProvisionalFresh.ToString() ?? "false"} " +
            "callbackIdentity=receipt-only " +
            $"nativeCapability=unknown nativeSubmission={result.NativeSubmission} adoption={result.Adoption}";
        string? toLog = _logThrottle.Update(line, Stopwatch.GetTimestamp(), Stopwatch.Frequency);
        if (toLog is not null) _log(toLog);
    }

    public bool Stop()
    {
        Interlocked.Exchange(ref _stopping, 1);
        if (Volatile.Read(ref _started) == 0) return true;
        if (!_thread.Join(TimeSpan.FromSeconds(5)))
        {
            _log("fg-shadow: worker did not stop within 5 seconds; telemetry must remain alive until process exit.");
            return false;
        }
        if (Interlocked.Exchange(ref _joined, 1) == 0)
        {
            string? pending = _logThrottle.Flush();
            if (pending is not null) _log(pending);
        }
        return true;
    }

    public void Dispose()
    {
        if (!Stop())
            throw new TimeoutException("Shadow policy worker did not stop.");
    }
}

internal sealed class StopwatchClock : IMonotonicClock
{
    public long Frequency => Stopwatch.Frequency;
    public long Timestamp => Stopwatch.GetTimestamp();
}
