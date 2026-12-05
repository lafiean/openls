// Windows-only collection adapter. DXGI present-start activity is a process aggregate,
// not displayed-frame timing, synthetic-frame count, or native settings readback.
// No payload/swap-chain schema is assumed. The portable measurement library owns
// all window/rate/validity logic. See docs/PHASE2_TESTING.md for the runtime gates.
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using OpenLs.Telemetry;

namespace OpenLs;

public sealed class EtwFps : IDisposable
{
    // --- providers -------------------------------------------------------

    public static readonly Guid DxgiProvider = new("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");   // Microsoft-Windows-DXGI
    public static readonly Guid DxgKrnlProvider = new("802EC45A-1E99-4B83-9920-87C98277BA9D"); // Microsoft-Windows-DxgKrnl

    // DXGI keyword 0x2 / event 42 is repository-reported. Windows validation remains required.

    // --- ETW interop -----------------------------------------------------

    private const uint EVENT_TRACE_REAL_TIME_MODE = 0x00000100;
    private const uint PROCESS_TRACE_MODE_REAL_TIME = 0x00000100;
    private const uint PROCESS_TRACE_MODE_EVENT_RECORD = 0x10000000;
    private const uint WNODE_FLAG_TRACED_GUID = 0x00020000;
    private const uint EVENT_CONTROL_CODE_ENABLE_PROVIDER = 1;
    private const uint EVENT_TRACE_CONTROL_STOP = 1;
    private const int ERROR_SUCCESS = 0;
    private const int ERROR_ACCESS_DENIED = 5;
    private const int ERROR_ALREADY_EXISTS = 183;
    private const int ERROR_WMI_INSTANCE_NOT_FOUND = 4201;
    private static readonly ulong InvalidHandle = 0xFFFFFFFFFFFFFFFFUL;

    // EVENT_TRACE_PROPERTIES: WNODE_HEADER (48 bytes) followed by the session fields.
    [StructLayout(LayoutKind.Sequential)]
    private struct EVENT_TRACE_PROPERTIES
    {
        public uint WnodeBufferSize;
        public uint WnodeProviderId;
        public ulong WnodeHistoricalContext;
        public long WnodeTimeStamp;
        public Guid WnodeGuid;
        public uint WnodeClientContext;
        public uint WnodeFlags;
        public uint BufferSize;
        public uint MinimumBuffers;
        public uint MaximumBuffers;
        public uint MaximumFileSize;
        public uint LogFileMode;
        public uint FlushTimer;
        public uint EnableFlags;
        public int AgeLimit;
        public uint NumberOfBuffers;
        public uint FreeBuffers;
        public uint EventsLost;
        public uint BuffersWritten;
        public uint LogBuffersLost;
        public uint RealTimeBuffersLost;
        public IntPtr LoggerThreadId;
        public uint LogFileNameOffset;
        public uint LoggerNameOffset;
    }

    // Only the four fields we set are named; the rest is opaque padding.
    // Offsets are the x64 layout of EVENT_TRACE_LOGFILEW:
    //   CurrentEvent (EVENT_TRACE, 88 bytes) at 32, LogfileHeader (280) at 120,
    //   BufferCallback at 400, then the callback union at 424 and Context at 440.
    [StructLayout(LayoutKind.Explicit, Size = 448)]
    private struct EVENT_TRACE_LOGFILEW
    {
        [FieldOffset(0)] public IntPtr LogFileName;
        [FieldOffset(8)] public IntPtr LoggerName;
        [FieldOffset(28)] public uint ProcessTraceMode;
        [FieldOffset(424)] public IntPtr EventRecordCallback;
        [FieldOffset(440)] public IntPtr Context;
    }

    // Offsets inside EVENT_RECORD -> EVENT_HEADER (which is 80 bytes):
    private const int OffsetProcessId = 12;   // EVENT_HEADER.ProcessId
    private const int OffsetProviderId = 24;  // EVENT_HEADER.ProviderId (GUID)
    private const int OffsetEventId = 40;     // EVENT_HEADER.EventDescriptor.Id (USHORT)

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate void EventRecordCallback(IntPtr eventRecord);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
    private static extern int StartTraceW(out ulong sessionHandle, string sessionName, IntPtr properties);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int ControlTraceW(ulong sessionHandle, string? sessionName, IntPtr properties, uint controlCode);

    [DllImport("advapi32.dll")]
    private static extern int EnableTraceEx2(ulong sessionHandle, in Guid providerId, uint controlCode,
        byte level, ulong matchAnyKeyword, ulong matchAllKeyword, uint timeout, IntPtr enableParameters);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ulong OpenTraceW(ref EVENT_TRACE_LOGFILEW logfile);

    [DllImport("advapi32.dll")]
    private static extern int ProcessTrace(ulong[] handleArray, uint handleCount, IntPtr startTime, IntPtr endTime);

    [DllImport("advapi32.dll")]
    private static extern int CloseTrace(ulong traceHandle);

    private readonly object _lifecycle = new(), _requests = new();
    private readonly bool _dump;
    private readonly IMonotonicClock _clock = new StopwatchClock();
    private readonly FrameAggregator _frames;
    private readonly DeliveryMeasurements _measurements;
    private readonly DeliveryOptions _delivery;
    public PipelineDiagnostics? Diagnostics { get; }
    public FirstFaultDiagnostics? FirstFaults { get; }
    private FaultScope? _faultEpoch;
    private RawTraceLoss? _rawTraceLoss;
    public TelemetryOptions Options => _frames.Options;
    public double DeliveryToleranceSeconds => _delivery.MaximumDeliverySeconds;
    public (long Generation, long Window) RequestedTarget
    {
        get
        {
            var request = Volatile.Read(ref _request);
            return (request.Generation, request.Window);
        }
    }
    private readonly PresentEventQueue _events;
    private readonly string _sessionName = $"openlsFps-{Environment.ProcessId}-{Guid.NewGuid():N}";
    private readonly ConcurrentDictionary<(Guid, int), long> _dumpCounts = new();
    private readonly ConcurrentDictionary<int, long> _dumpPresents = new();
    private readonly CancellationTokenSource _cancel = new();
    private EventRecordCallback? _callback;
    private ulong _session, _trace = InvalidHandle;
    private IntPtr _loggerName;
    private Thread? _processThread;
    private Thread? _sampler, _flushThread;
    private bool _started, _stopped;
    private int _traceHealth = (int)TelemetryHealth.Stopped;
    private string? _error;
    private Request _request = new(0, 0);
    private Binding? _binding;
    private long _dumpStart, _sampledGeneration = -1;
    private long _lossCheckTimestamp, _etwEventsLost, _etwBuffersLost;
    public long RawEvents;
    public int ProcessTraceRc = -1;
    public ulong TraceHandle => _trace;
    public string? StartError => Volatile.Read(ref _error);
    public bool Running => (TelemetryHealth)Volatile.Read(ref _traceHealth) == TelemetryHealth.Running;
    public TelemetrySnapshot Snapshot
    {
        get
        {
            // A new publication can describe an old event-time interval. Include delivery
            // allowance and time since publication in the freshness budget used by Rate().
            var s = TelemetryFreshness.AtRead(_measurements.Latest, _clock, _frames.Options.StaleSeconds,
                _delivery.MaximumDeliverySeconds);
            var request = Volatile.Read(ref _request);
            var health = (TelemetryHealth)Volatile.Read(ref _traceHealth);
            MeasurementValidity? invalid = null;
            if (health != TelemetryHealth.Running)
                invalid = health switch
                {
                    TelemetryHealth.Stopped => MeasurementValidity.Stopped,
                    TelemetryHealth.PermissionFailure => MeasurementValidity.PermissionFailure,
                    TelemetryHealth.EventLoss => MeasurementValidity.EventLoss,
                    _ => MeasurementValidity.TraceFailure
                };
            else if (Volatile.Read(ref _sampledGeneration) != request.Generation || request.Window == 0 ||
                (s.Target != null && s.Target.Generation != request.Generation))
                invalid = request.Window == 0 ? MeasurementValidity.Stopped : MeasurementValidity.Warmup;
            if (invalid is not MeasurementValidity validity)
            {
                Diagnostics?.ObserveRead(s, _clock.Timestamp);
                return s;
            }
            static WindowMeasurement Invalidate(WindowMeasurement w, MeasurementValidity v) => w with
            {
                Native = w.Native with { PresentsPerSecond = null, Validity = v, FrameTimes = null },
                Output = w.Output with { PresentsPerSecond = null, Validity = v, FrameTimes = null },
                EffectiveRatio = null
            };
            return s with
            {
                Health = health, Target = s.Target?.Generation == request.Generation ? s.Target : null,
                Provisional = null,
                Short = Invalidate(s.Short, validity), Medium = Invalidate(s.Medium, validity), Long = Invalidate(s.Long, validity)
            };
        }
    }
    private sealed record Request(long Generation, long Window);
    private sealed record Binding(long Generation, int NativePid, int OutputPid, long Start, FaultScope? FaultEpoch);

    // Windows delivery allowance is experimental, independent of the 100ms publication cadence.
    public EtwFps(double windowSeconds = 5, bool dump = false, TelemetryOptions? options = null,
        DeliveryOptions? delivery = null, bool firstFaultDiagnostics = false)
    {
        _dump = dump;
        options ??= new(Math.Min(.25, windowSeconds), Math.Min(1, windowSeconds), windowSeconds,
            Math.Min(.1, windowSeconds), MeasurementDelaySeconds: 1.25);
        _delivery = delivery ?? new();
        _delivery.Validate(options);
        Diagnostics = _delivery.Diagnostics ? new(_clock.Frequency, options.QueueCapacity) : null;
        FirstFaults = firstFaultDiagnostics ? new(_sessionName, _clock.Frequency) : null;
        _measurements = new(_clock, options, _delivery, Diagnostics,
            FirstFaults == null ? null : ReportMeasurementFault);
        _frames = _measurements.Confirmed;
        _events = new(options.QueueCapacity);
    }

    // Called from status observations. No process lookup, native calls or aggregation here.
    public void SetTarget(IntPtr window)
    {
        lock (_requests)
        {
            var old = _request;
            if (old.Window != window.ToInt64())
                Volatile.Write(ref _request, new(old.Generation + 1, window.ToInt64()));
        }
    }

    public bool Start()
    {
        lock (_lifecycle)
        {
            if (_started || _stopped) throw new InvalidOperationException("ETW instances are single-use.");
            _started = true;
            try
            {
                IntPtr props = Properties();
                try
                {
                    int rc = StartTraceW(out ulong session, _sessionName, props);
                    if (rc != ERROR_SUCCESS) return StartFailed("StartTrace", rc);
                    _session = session; // Only a successfully created session is ours to stop.
                    rc = EnableTraceEx2(_session, DxgiProvider, EVENT_CONTROL_CODE_ENABLE_PROVIDER, 5, 0x2, 0, 0, IntPtr.Zero);
                    if (rc != ERROR_SUCCESS) return StartFailed("EnableTraceEx2", rc);
                }
                finally { Marshal.FreeHGlobal(props); }
                _callback = OnEvent;
                _loggerName = Marshal.StringToHGlobalUni(_sessionName);
                var logfile = new EVENT_TRACE_LOGFILEW
                {
                    LoggerName = _loggerName,
                    // RAW_TIMESTAMP preserves QPC units, matching Stopwatch on Windows.
                    ProcessTraceMode = PROCESS_TRACE_MODE_REAL_TIME | PROCESS_TRACE_MODE_EVENT_RECORD | 0x1000,
                    EventRecordCallback = Marshal.GetFunctionPointerForDelegate(_callback)
                };
                _trace = OpenTraceW(ref logfile);
                if (_trace == InvalidHandle) return StartFailed("OpenTrace", Marshal.GetLastWin32Error());
                Volatile.Write(ref _traceHealth, (int)TelemetryHealth.Running);
                _dumpStart = _clock.Timestamp;
                _processThread = new Thread(Consume) { IsBackground = true, Name = "etw-fps" };
                _processThread.Start();
                _sampler = new Thread(SampleLoop) { IsBackground = true, Name = "etw-measurements" };
                _flushThread = new Thread(FlushLoop) { IsBackground = true, Name = "etw-flush" };
                _flushThread.Start();
                _sampler.Start();
                return true;
            }
            catch (Exception ex)
            {
                _cancel.Cancel();
                if (_sampler?.IsAlive == true) _sampler.Join();
                if (_flushThread?.IsAlive == true) _flushThread.Join();
                Fail("ETW startup: " + ex.GetType().Name);
                Volatile.Write(ref _traceHealth, (int)TelemetryHealth.TraceFailure);
                _frames.SetHealth(TelemetryHealth.TraceFailure);
                StopOwnedSession();
                return false;
            }
        }
    }

    private bool StartFailed(string operation, int rc)
    {
        Volatile.Write(ref _error, rc == ERROR_ACCESS_DENIED
            ? operation + ": permission denied; ETW needs administrator or Performance Log Users access. Scaling and hotkeys remain available."
            : $"{operation}: Win32 {rc}");
        var health = rc == ERROR_ACCESS_DENIED ? TelemetryHealth.PermissionFailure : TelemetryHealth.TraceFailure;
        RecordFault(FirstFaults?.SessionScope, new(health == TelemetryHealth.PermissionFailure ? FaultReason.PermissionFailure : FaultReason.TraceFailure, _frames.Health), operation, rc);
        Volatile.Write(ref _traceHealth, (int)health);
        _frames.SetHealth(health);
        StopOwnedSession();
        return false;
    }

    private void Consume()
    {
        try
        {
            ProcessTraceRc = ProcessTrace([_trace], 1, IntPtr.Zero, IntPtr.Zero);
            if (!_cancel.IsCancellationRequested)
                Fail($"ProcessTrace exited: Win32 {ProcessTraceRc}", ProcessTraceRc == ERROR_ACCESS_DENIED
                    ? TelemetryHealth.PermissionFailure : TelemetryHealth.TraceFailure, rc: ProcessTraceRc);
        }
        catch (Exception ex) { if (!_cancel.IsCancellationRequested) Fail("ProcessTrace: " + ex.GetType().Name); }
    }

    private void RecordFault(FaultScope? scope, MeasurementFault fault, string? operation = null, int? rc = null,
        Binding? callbackBinding = null)
    {
        if (FirstFaults is not {} journal || scope == null) return;
        long ticket = scope.Reserve(fault.Reason);
        if (!scope.Retains(ticket)) return;
        var request = Volatile.Read(ref _request);
        var binding = callbackBinding ?? Volatile.Read(ref _binding);
        var measurement = _measurements.Latest;
        scope.Publish(ticket, new(journal.Session, _session == 0 ? null : _session, journal.Frequency, _clock.Timestamp,
            request.Generation, request.Window, binding?.Generation,
            (TelemetryHealth)Volatile.Read(ref _traceHealth), _measurements.Latest.Health,
            Volatile.Read(ref _rawTraceLoss), _events.Dropped, _events.Count, fault, operation, rc,
            measurement.MeasurementTimestamp, measurement.Target?.Generation,
            measurement.Provisional?.LateEvents, measurement.Provisional?.AmbiguousEvents));
    }
    private void ReportMeasurementFault(MeasurementFault fault)
    {
        RecordFault(FirstFaults?.SessionScope, fault);
        RecordFault(Volatile.Read(ref _faultEpoch), fault);
    }

    private void Fail(string message, TelemetryHealth health = TelemetryHealth.TraceFailure,
        FaultReason? reason = null, int? rc = null)
    {
        var fault = new MeasurementFault(reason ?? (health == TelemetryHealth.PermissionFailure
            ? FaultReason.PermissionFailure : FaultReason.TraceFailure), _measurements.Latest.Health);
        RecordFault(FirstFaults?.SessionScope, fault, message, rc);
        RecordFault(Volatile.Read(ref _faultEpoch), fault, message, rc);
        Volatile.Write(ref _error, message);
        Volatile.Write(ref _binding, null);
        Volatile.Write(ref _traceHealth, (int)health);
    }

    private unsafe void OnEvent(IntPtr record)
    {
        if (record == IntPtr.Zero) return;
        Interlocked.Increment(ref RawEvents);
        byte* p = (byte*)record;
        Guid provider = *(Guid*)(p + OffsetProviderId);
        int id = *(ushort*)(p + OffsetEventId);
        if (_dump && (_dumpCounts.ContainsKey((provider, id)) || _dumpCounts.Count < 256))
            _dumpCounts.AddOrUpdate((provider, id), 1, static (_, n) => n + 1);
        if (!PresentFilter.Matches(provider, id)) return;
        int pid = *(int*)(p + OffsetProcessId);
        if (_dump && (_dumpPresents.ContainsKey(pid) || _dumpPresents.Count < 256))
            _dumpPresents.AddOrUpdate(pid, 1, static (_, n) => n + 1);
        var binding = Volatile.Read(ref _binding);
        if (binding == null) return;
        long timestamp = *(long*)(p + 16); // EVENT_HEADER.TimeStamp, raw QPC.
        if (timestamp <= binding.Start) return; // buffered records from a previous process/session
        if (pid != binding.NativePid && pid != binding.OutputPid) return;
        long callbackTime = _clock.Timestamp;
        if (Diagnostics is {} diagnostics)
        {
            diagnostics.EventToCallback.Record(callbackTime - timestamp);
            if ((callbackTime - timestamp) / (double)_clock.Frequency > _delivery.MaximumDeliverySeconds)
                Interlocked.Increment(ref diagnostics.LateDeliveries);
        }
        var stream = pid == binding.NativePid ? PresentStream.Native : PresentStream.Output;
        if (!_events.TryWrite(new(binding.Generation, stream, timestamp, callbackTime)))
        {
            var fault = new MeasurementFault(FaultReason.QueueOverflow, _measurements.Latest.Health,
                timestamp, callbackTime, Stream: stream, Occupancy: _events.Count, Capacity: _frames.Options.QueueCapacity);
            RecordFault(FirstFaults?.SessionScope, fault, callbackBinding: binding);
            RecordFault(binding.FaultEpoch, fault, callbackBinding: binding);
        }
    }

    private bool CanBind(Request request) => request.Window != 0 && Running;

    private void SampleLoop()
    {
        Request? active = null;
        Process? native = null, output = null;
        long seenLoss = 0, seenEtwLoss = 0, seenBuffersLost = 0;
        long lastConfirmed = _clock.Timestamp, lastFast = lastConfirmed;
        try
        {
            while (!_cancel.Token.WaitHandle.WaitOne(_delivery.DrainMilliseconds))
            {
                var request = Volatile.Read(ref _request);
                if (request != active)
                {
                    Volatile.Write(ref _binding, null);
                    native?.Dispose(); output?.Dispose(); native = output = null;
                    active = request;
                    Volatile.Write(ref _faultEpoch, null);
                    _measurements.Stop();
                    if (CanBind(request))
                    {
                        try
                        {
                            int pid = Native.WindowPid(new IntPtr(request.Window));
                            native = Process.GetProcessById(pid);
                            output = Process.GetProcessById(Environment.ProcessId);
                            // Force handles open now. Retained handles refer to this process instance,
                            // even after termination/PID reuse; no per-event process enumeration.
                            _ = native.SafeHandle; _ = output.SafeHandle;
                            var target = new TargetIdentity(request.Generation, request.Window,
                                new(pid, native.StartTime.ToUniversalTime().Ticks),
                                new(Environment.ProcessId, output.StartTime.ToUniversalTime().Ticks));
                            Volatile.Write(ref _faultEpoch, FirstFaults?.Begin(request.Generation));
                            _measurements.Begin(target);
                            Volatile.Write(ref _binding, new(request.Generation, pid, Environment.ProcessId, _frames.Latest.Timestamp, Volatile.Read(ref _faultEpoch)));
                        }
                        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 5)
                        { ReportMeasurementFault(new(FaultReason.PermissionFailure, _frames.Health)); _measurements.SetHealth(TelemetryHealth.PermissionFailure); }
                        catch (ArgumentException) { ReportMeasurementFault(new(FaultReason.TargetUnavailable, _frames.Health)); _measurements.SetHealth(TelemetryHealth.TargetExited); }
                        catch (InvalidOperationException) { ReportMeasurementFault(new(FaultReason.TargetUnavailable, _frames.Health)); _measurements.SetHealth(TelemetryHealth.TargetExited); }
                        if (_frames.Latest.Health != TelemetryHealth.Running)
                        {
                            native?.Dispose(); output?.Dispose(); native = output = null;
                        }
                    }
                }
                if (native != null && (native.HasExited || Native.WindowPid(new IntPtr(request.Window)) != native.Id))
                {
                    Volatile.Write(ref _binding, null);
                    ReportMeasurementFault(new(FaultReason.TargetUnavailable, _frames.Health));
                    _measurements.SetHealth(TelemetryHealth.TargetExited);
                    native.Dispose(); native = null;
                }
                // Bound draining even under an ongoing producer; this owner never overlaps itself.
                if (Diagnostics is {} queueStats)
                {
                    queueStats.MaximumQueueDepth = Math.Max(queueStats.MaximumQueueDepth, _events.Count);
                    queueStats.QueueDrops = _events.Dropped;
                }
                for (int i = 0; i < _frames.Options.QueueCapacity && _events.TryRead(out var e); i++)
                    _measurements.Add(e);
                long loss = _events.Dropped;
                if (loss != seenLoss) { _measurements.ReportLoss(loss - seenLoss); seenLoss = loss; }
                long etwLoss = Volatile.Read(ref _etwEventsLost), bufferLoss = Volatile.Read(ref _etwBuffersLost);
                if (etwLoss != seenEtwLoss || bufferLoss != seenBuffersLost)
                {
                    _measurements.ReportLoss(etwLoss - seenEtwLoss, bufferLoss - seenBuffersLost);
                    seenEtwLoss = etwLoss; seenBuffersLost = bufferLoss;
                }
                if (!Running) _measurements.SetHealth((TelemetryHealth)Volatile.Read(ref _traceHealth));
                long now = _clock.Timestamp;
                long checkedAt = Volatile.Read(ref _lossCheckTimestamp);
                if (checkedAt > 0) _measurements.LossChecked(checkedAt);
                bool confirmed = (now - lastConfirmed) / (double)_clock.Frequency >= _frames.Options.SnapshotSeconds;
                if (confirmed || (now - lastFast) * 1000.0 / _clock.Frequency >= _delivery.ProvisionalPublishMilliseconds)
                {
                    _measurements.Publish(confirmed, _events.Count > 0);
                    lastFast = now;
                    if (confirmed) lastConfirmed = now;
                }
                if (_frames.Latest.Health != TelemetryHealth.Running) Volatile.Write(ref _binding, null);
                Volatile.Write(ref _sampledGeneration, request.Generation);
            }
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == ERROR_ACCESS_DENIED)
        { Fail("Telemetry sampler: process access denied", TelemetryHealth.PermissionFailure); _measurements.SetHealth(TelemetryHealth.PermissionFailure); }
        catch (Exception ex) { Fail("Telemetry sampler: " + ex.GetType().Name); _measurements.SetHealth(TelemetryHealth.TraceFailure); }
        finally
        {
            Volatile.Write(ref _binding, null);
            native?.Dispose(); output?.Dispose();
            if (_cancel.IsCancellationRequested) _measurements.Stop();
        }
    }

    private void FlushLoop()
    {
        // Separate normal-priority worker: a slow ControlTrace never blocks queue draining.
        // No precision-timer changes, spinning, concurrent control calls or per-flush allocations.
        IntPtr props = IntPtr.Zero;
        try
        {
            props = Properties();
            long last = _clock.Timestamp;
            int wait = _delivery.ExplicitFlushMilliseconds == 0 ? 1000 : _delivery.ExplicitFlushMilliseconds;
            while (!_cancel.Token.WaitHandle.WaitOne(wait) && Running)
            {
                if (_delivery.ExplicitFlushMilliseconds != 0)
                {
                    long started = _clock.Timestamp;
                    if (Diagnostics is {} d)
                    {
                        Interlocked.Increment(ref d.FlushCalls);
                        d.FlushInterval.Record(started - last);
                    }
                    last = started;
                    int flushRc = ControlTraceW(_session, null, props, 3); // EVENT_TRACE_CONTROL_FLUSH
                    Diagnostics?.FlushDuration.Record(_clock.Timestamp - started);
                    if (flushRc != 0)
                    {
                        if (Diagnostics is {} failed) Interlocked.Increment(ref failed.FlushErrors);
                        Fail($"ControlTrace(FLUSH): Win32 {flushRc}",
                            reason: flushRc == ERROR_ACCESS_DENIED ? FaultReason.PermissionFailure : FaultReason.TraceFailure, rc: flushRc);
                        return;
                    }
                }
                // QUERY is deliberately distinct: a successful flush is neither a loss check
                // nor an acknowledgment that ProcessTrace delivered all earlier records.
                int rc = ControlTraceW(_session, null, props, 0);
                if (rc != 0)
                {
                    Fail($"ControlTrace(QUERY): Win32 {rc}", rc == ERROR_ACCESS_DENIED
                        ? TelemetryHealth.PermissionFailure : TelemetryHealth.TraceFailure, rc: rc);
                    return;
                }
                var p = Marshal.PtrToStructure<EVENT_TRACE_PROPERTIES>(props);
                if (!ObserveQueryResult(p)) return;
            }
        }
        catch (Exception ex) { Fail("ETW flush worker: " + ex.GetType().Name); }
        finally { if (props != IntPtr.Zero) Marshal.FreeHGlobal(props); }
    }

    // Consumes only a successful QUERY result. It is neither a recovery nor a flush barrier.
    private bool ObserveQueryResult(EVENT_TRACE_PROPERTIES p)
    {
        if (FirstFaults != null) Volatile.Write(ref _rawTraceLoss, new(_clock.Timestamp, p.EventsLost, p.LogBuffersLost, p.RealTimeBuffersLost));
        Volatile.Write(ref _etwEventsLost, p.EventsLost);
        Volatile.Write(ref _etwBuffersLost, (long)p.LogBuffersLost + p.RealTimeBuffersLost);
        Volatile.Write(ref _lossCheckTimestamp, _clock.Timestamp);
        if (Diagnostics is {} stats)
        {
            stats.EventsLost = p.EventsLost; stats.BuffersLost = (long)p.LogBuffersLost + p.RealTimeBuffersLost;
            stats.EffectiveBufferKilobytes = p.BufferSize;
            stats.EffectiveMinimumBuffers = p.MinimumBuffers; stats.EffectiveMaximumBuffers = p.MaximumBuffers;
            stats.AllocatedBuffers = p.NumberOfBuffers; stats.BuffersWritten = p.BuffersWritten;
        }
        if (p.BufferSize > 64 || p.MaximumBuffers > 1024 || p.NumberOfBuffers > 1024)
        { Fail("ETW adjusted buffer allocation beyond supported resource budget.", reason: FaultReason.TraceResourceBudget); return false; }
        if (p.EventsLost != 0 || p.LogBuffersLost != 0 || p.RealTimeBuffersLost != 0)
        { Fail("ETW reported event/buffer loss.", TelemetryHealth.EventLoss, FaultReason.TraceLoss); return false; }
        return true;
    }

    // Legacy controller facade. Snapshot checks event-time age at read, not just publication age.
    // Only the current target and a fully valid long window are eligible.
    // No adaptive policy or native setting behavior is introduced here.
    public double? Rate(int pid)
    {
        var s = Snapshot;
        var request = Volatile.Read(ref _request);
        if (!Running || s.Target?.Generation != request.Generation || request.Window == 0) return null;
        return pid == s.Target.Native.Pid ? s.Long.Native.PresentsPerSecond
            : pid == s.Target.Output.Pid ? s.Long.Output.PresentsPerSecond : null;
    }

    // Diagnostic-only PID summaries are unqualified aggregates, not controller telemetry.
    public IEnumerable<(int Pid, double? Rate, long Presents)> PerProcess()
    {
        double seconds = (_clock.Timestamp - _dumpStart) / (double)_clock.Frequency;
        return _dumpPresents.Select(kv => (kv.Key, seconds > 0 ? (double?)(kv.Value / seconds) : null, kv.Value))
            .OrderByDescending(x => x.Value).ToArray();
    }
    public IEnumerable<((Guid Provider, int EventId) Key, long Count)> DumpCounts() =>
        _dumpCounts.Select(kv => (kv.Key, kv.Value)).OrderByDescending(x => x.Value).ToArray();

    private IntPtr Properties()
    {
        int size = Marshal.SizeOf<EVENT_TRACE_PROPERTIES>();
        byte[] name = System.Text.Encoding.Unicode.GetBytes(_sessionName + "\0");
        int total = size + name.Length + 2;
        IntPtr buffer = Marshal.AllocHGlobal(total);
        for (int i = 0; i < total; i++) Marshal.WriteByte(buffer, i, 0);
        var p = new EVENT_TRACE_PROPERTIES
        {
            WnodeBufferSize = (uint)total, WnodeFlags = WNODE_FLAG_TRACED_GUID, WnodeClientContext = 1,
            BufferSize = (uint)_delivery.BufferKilobytes, MinimumBuffers = 8,
            MaximumBuffers = (uint)Math.Clamp(2 * Environment.ProcessorCount, 64, 1024),
            LogFileMode = EVENT_TRACE_REAL_TIME_MODE, FlushTimer = (uint)_frames.Options.EtwFlushSeconds, LoggerNameOffset = (uint)size
        };
        Marshal.StructureToPtr(p, buffer, false);
        Marshal.Copy(name, 0, buffer + size, name.Length);
        return buffer;
    }

    private void StopOwnedSession()
    {
        if (_session == 0) return;
        IntPtr props = Properties();
        try
        {
            int rc = ControlTraceW(_session, null, props, EVENT_TRACE_CONTROL_STOP);
            if (rc != 0 && rc != ERROR_WMI_INSTANCE_NOT_FOUND)
            {
                var fault = new MeasurementFault(rc == ERROR_ACCESS_DENIED ? FaultReason.PermissionFailure
                    : FaultReason.TraceFailure, _measurements.Latest.Health);
                RecordFault(FirstFaults?.SessionScope, fault, "ControlTrace(STOP)", rc);
                RecordFault(Volatile.Read(ref _faultEpoch), fault, "ControlTrace(STOP)", rc);
                Volatile.Write(ref _error, $"ControlTrace(STOP): Win32 {rc}; owned session {_sessionName} may need manual cleanup.");
            }
        }
        finally { Marshal.FreeHGlobal(props); _session = 0; }
    }

    public void Dispose()
    {
        lock (_lifecycle)
        {
            if (_stopped) return;
            _stopped = true;
            _cancel.Cancel();
            Volatile.Write(ref _binding, null);
            // Wait for the single sampler before changing its native session handle.
            if (_sampler?.IsAlive == true) _sampler.Join();
            if (_flushThread?.IsAlive == true) _flushThread.Join();
            StopOwnedSession();
            if (_trace != InvalidHandle) CloseTrace(_trace);
            if (_processThread?.IsAlive == true && !_processThread.Join(TimeSpan.FromSeconds(3)))
            {
                // The thread roots this instance and its delegate; never free callback state early.
                RecordFault(FirstFaults?.SessionScope, new(FaultReason.TraceFailure, _measurements.Latest.Health), "ConsumerJoinTimeout");
                Volatile.Write(ref _error, "ETW consumer did not exit within 3 seconds; callback state retained.");
            }
            else
            {
                if (_loggerName != IntPtr.Zero) Marshal.FreeHGlobal(_loggerName);
                _loggerName = IntPtr.Zero;
                _callback = null;
            }
            _measurements.Stop();
            Volatile.Write(ref _traceHealth, (int)TelemetryHealth.Stopped);
            _cancel.Dispose();
        }
    }
}
