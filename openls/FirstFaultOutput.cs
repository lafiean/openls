using System.Text.Json;
using System.Text.Json.Serialization;
using OpenLs.Telemetry;

namespace OpenLs;

// Independent worker: console backpressure never executes on ETW, sampler or status callback.
internal sealed class FirstFaultOutput : IDisposable
{
    private readonly EtwFps _fps;
    private readonly Action<string> _log;
    private readonly Thread _worker;
    private readonly bool _started;
    private readonly ManualResetEventSlim _stop = new(false);
    private readonly FaultScope?[] _seen = new FaultScope?[9];
    private readonly PublishedFault?[,] _emitted = new PublishedFault?[9, 9];
    private readonly long[] _omitted = new long[9];
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private sealed record Status(long Qpc, int Code, int Error, long Window, bool SnapshotTargetAvailable);
    private Status? _status;
    private long _stopRequestedQpc, _emittedStopQpc;
    private Status? _emittedStatus;
    public FirstFaultOutput(EtwFps fps, Action<string> log, bool startWorker = true)
    {
        _fps = fps; _log = log;
        _worker = new Thread(Run) { IsBackground = true, Name = "etw-first-fault-output" };
        _started = startWorker;
        if (_started) _worker.Start();
    }
    public void ObserveStatus(int code, int error, long window) =>
        Volatile.Write(ref _status, new(System.Diagnostics.Stopwatch.GetTimestamp(), code, error, window,
            _fps.Snapshot.Target != null));
    public void ObserveStopRequest() => Interlocked.Exchange(ref _stopRequestedQpc, System.Diagnostics.Stopwatch.GetTimestamp());
    private void Run()
    {
        try
        {
            _log("etw-first-fault-schema: v1; null=unavailable; context fields are cross-owner observations, not an atomic transaction; first=reservation order; output=best effort; human stop origin unverified");
            do { Emit(); } while (!_stop.Wait(1000));
            Emit();
        }
        catch { /* Diagnostic sink failure never changes application/telemetry health. */ }
    }
    private void Emit()
    {
        if (_fps.FirstFaults is not {} journal) return;
        var latestStatus = Volatile.Read(ref _status);
        long latestStop = Volatile.Read(ref _stopRequestedQpc);
        if (!ReferenceEquals(latestStatus, _emittedStatus) || latestStop != _emittedStopQpc)
        {
            _log("etw-first-fault-status: " + JsonSerializer.Serialize(new {
                journal.Session, LatestStatusObservation = latestStatus,
                LatestStatusEvidence = latestStatus == null ? "Unavailable" : FirstFaultDiagnostics.StopEvidence(false,
                    latestStatus.Code, latestStatus.Error, latestStatus.SnapshotTargetAvailable),
                ExplicitStopRequestQpc = latestStop == 0 ? (long?)null : latestStop,
                ExplicitStopEvidence = latestStop == 0 ? "Unavailable" : FirstFaultDiagnostics.StopEvidence(true, 0, 0, false)
            }, Json));
            _emittedStatus = latestStatus; _emittedStopQpc = latestStop;
        }
        for (int i = 0; i < 9; i++)
        {
            var scope = i == 0 ? journal.SessionScope : journal.ReadEpoch(i - 1);
            if (scope == null) continue;
            if (!ReferenceEquals(_seen[i], scope))
            {
                _seen[i] = scope; _omitted[i] = 0;
                for (int j = 0; j < 9; j++) _emitted[i, j] = null;
            }
            for (int j = 0; j < 9; j++)
            {
                var entry = scope.Read(j);
                if (entry == null || ReferenceEquals(entry, _emitted[i, j])) continue;
                var status = Volatile.Read(ref _status);
                long stopRequest = Volatile.Read(ref _stopRequestedQpc);
                _log("etw-first-fault: " + JsonSerializer.Serialize(new {
                    Kind = j == 0 ? "first" : "later", Epoch = scope.Epoch, Record = entry,
                    LatestStatusObservation = status,
                    LatestStatusEvidence = status == null ? "Unavailable" : FirstFaultDiagnostics.StopEvidence(false, status.Code, status.Error, status.SnapshotTargetAvailable),
                    ExplicitStopEvidence = stopRequest == 0 ? "Unavailable" : FirstFaultDiagnostics.StopEvidence(true, 0, 0, false),
                    ExplicitStopRequestQpc = stopRequest != 0 ? (long?)stopRequest : null,
                    EvictedEpochs = journal.EvictedEpochs
                }, Json));
                _emitted[i, j] = entry;
            }
            if (scope.Omitted != _omitted[i])
            {
                _omitted[i] = scope.Omitted;
                _log("etw-first-fault-omitted: " + JsonSerializer.Serialize(new {
                    journal.Session, scope.Epoch, scope.Omitted, journal.EvictedEpochs,
                    ReasonCounts = Enum.GetValues<FaultReason>().ToDictionary(reason => reason.ToString(), scope.Count) }, Json));
            }
        }
    }
    public void Dispose()
    {
        _stop.Set();
        // Bounded wait; blocked sinks may outlive shutdown and lose un-emitted evidence.
        if (_started) _worker.Join(100);
    }
}
