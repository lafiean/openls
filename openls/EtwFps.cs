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
    private readonly PresentEventQueue _events;
    private readonly string _sessionName = $"openlsFps-{Environment.ProcessId}-{Guid.NewGuid():N}";
    private readonly ConcurrentDictionary<(Guid, int), long> _dumpCounts = new();
    private readonly ConcurrentDictionary<int, long> _dumpPresents = new();
    private readonly CancellationTokenSource _cancel = new();
    private EventRecordCallback? _callback;
    private ulong _session, _trace = InvalidHandle;
    private IntPtr _loggerName;
    private Thread? _processThread;
    private Task? _sampler;
    private bool _started, _stopped;
    private int _traceHealth = (int)TelemetryHealth.Stopped;
    private string? _error;
    private Request _request = new(0, 0);
    private Binding? _binding;
    private long _dumpStart, _sampledGeneration = -1;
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
            var s = TelemetryFreshness.AtRead(_frames.Latest, _clock, _frames.Options.StaleSeconds);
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
            if (invalid is not MeasurementValidity validity) return s;
            static WindowMeasurement Invalidate(WindowMeasurement w, MeasurementValidity v) => w with
            {
                Native = w.Native with { PresentsPerSecond = null, Validity = v, FrameTimes = null },
                Output = w.Output with { PresentsPerSecond = null, Validity = v, FrameTimes = null },
                EffectiveRatio = null
            };
            return s with
            {
                Health = health, Target = s.Target?.Generation == request.Generation ? s.Target : null,
                Short = Invalidate(s.Short, validity), Medium = Invalidate(s.Medium, validity), Long = Invalidate(s.Long, validity)
            };
        }
    }
    private sealed record Request(long Generation, long Window);
    private sealed record Binding(long Generation, int NativePid, int OutputPid, long Start);

    // Windows delivery allowance is experimental, independent of the 100ms publication cadence.
    public EtwFps(double windowSeconds = 5, bool dump = false, TelemetryOptions? options = null)
    {
        _dump = dump;
        options ??= new(Math.Min(.25, windowSeconds), Math.Min(1, windowSeconds), windowSeconds,
            Math.Min(.1, windowSeconds), MeasurementDelaySeconds: 1.25);
        _frames = new(_clock, options);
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
                _sampler = Task.Run(SampleLoop);
                return true;
            }
            catch (Exception ex)
            {
                Volatile.Write(ref _error, "ETW startup: " + ex.GetType().Name);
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
                    ? TelemetryHealth.PermissionFailure : TelemetryHealth.TraceFailure);
        }
        catch (Exception ex) { if (!_cancel.IsCancellationRequested) Fail("ProcessTrace: " + ex.GetType().Name); }
    }

    private void Fail(string message, TelemetryHealth health = TelemetryHealth.TraceFailure)
    {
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
        if (pid == binding.NativePid)
            _events.TryWrite(new(binding.Generation, PresentStream.Native, timestamp));
        else if (pid == binding.OutputPid)
            _events.TryWrite(new(binding.Generation, PresentStream.Output, timestamp));
    }

    private async Task SampleLoop()
    {
        Request? active = null;
        Process? native = null, output = null;
        long seenLoss = 0, lastQuery = _clock.Timestamp;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(_frames.Options.SnapshotSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(_cancel.Token).ConfigureAwait(false))
            {
                var request = Volatile.Read(ref _request);
                if (request != active)
                {
                    Volatile.Write(ref _binding, null);
                    native?.Dispose(); output?.Dispose(); native = output = null;
                    active = request;
                    _frames.Stop();
                    if (request.Window != 0 && Running)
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
                            _frames.Begin(target);
                            Volatile.Write(ref _binding, new(request.Generation, pid, Environment.ProcessId, _frames.Latest.Timestamp));
                        }
                        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 5)
                        { _frames.SetHealth(TelemetryHealth.PermissionFailure); }
                        catch (ArgumentException) { _frames.SetHealth(TelemetryHealth.TargetExited); }
                        catch (InvalidOperationException) { _frames.SetHealth(TelemetryHealth.TargetExited); }
                        if (_frames.Latest.Health != TelemetryHealth.Running)
                        {
                            native?.Dispose(); output?.Dispose(); native = output = null;
                        }
                    }
                }
                if (native != null && (native.HasExited || Native.WindowPid(new IntPtr(request.Window)) != native.Id))
                {
                    Volatile.Write(ref _binding, null);
                    _frames.SetHealth(TelemetryHealth.TargetExited);
                    native.Dispose(); native = null;
                }
                // Bound draining even under an ongoing producer; this owner never overlaps itself.
                for (int i = 0; i < _frames.Options.QueueCapacity && _events.TryRead(out var e); i++)
                    _frames.Add(e.Generation, e.Stream, e.Timestamp);
                long loss = _events.Dropped;
                if (loss != seenLoss) { _frames.ReportLoss(loss - seenLoss); seenLoss = loss; }
                if (!Running) _frames.SetHealth((TelemetryHealth)Volatile.Read(ref _traceHealth));
                long now = _clock.Timestamp;
                if ((now - lastQuery) / (double)_clock.Frequency >= 1)
                {
                    QueryLoss(); lastQuery = now;
                    if (!Running) _frames.SetHealth((TelemetryHealth)Volatile.Read(ref _traceHealth));
                }
                _frames.Publish();
                if (_frames.Latest.Health != TelemetryHealth.Running) Volatile.Write(ref _binding, null);
                Volatile.Write(ref _sampledGeneration, request.Generation);
            }
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested) { }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == ERROR_ACCESS_DENIED)
        { Fail("Telemetry sampler: process access denied", TelemetryHealth.PermissionFailure); _frames.SetHealth(TelemetryHealth.PermissionFailure); }
        catch (Exception ex) { Fail("Telemetry sampler: " + ex.GetType().Name); _frames.SetHealth(TelemetryHealth.TraceFailure); }
        finally
        {
            Volatile.Write(ref _binding, null);
            native?.Dispose(); output?.Dispose();
            if (_cancel.IsCancellationRequested) _frames.Stop();
        }
    }

    private void QueryLoss()
    {
        if (_session == 0 || !Running) return;
        IntPtr props = Properties();
        try
        {
            int rc = ControlTraceW(_session, null, props, 0); // EVENT_TRACE_CONTROL_QUERY
            if (rc != 0)
            {
                Fail($"ControlTrace(QUERY): Win32 {rc}", rc == ERROR_ACCESS_DENIED
                    ? TelemetryHealth.PermissionFailure : TelemetryHealth.TraceFailure);
                return;
            }
            var p = Marshal.PtrToStructure<EVENT_TRACE_PROPERTIES>(props);
            long loss = (long)p.EventsLost + p.LogBuffersLost + p.RealTimeBuffersLost;
            if (loss != 0)
            {
                Volatile.Write(ref _error, $"ETW lost events/buffers: {loss}");
                Volatile.Write(ref _traceHealth, (int)TelemetryHealth.EventLoss);
                _frames.ReportLoss(p.EventsLost, (long)p.LogBuffersLost + p.RealTimeBuffersLost);
                Volatile.Write(ref _binding, null);
            }
        }
        finally { Marshal.FreeHGlobal(props); }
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
            BufferSize = 64, MinimumBuffers = 8, MaximumBuffers = 64,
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
                Volatile.Write(ref _error, $"ControlTrace(STOP): Win32 {rc}; owned session {_sessionName} may need manual cleanup.");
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
            _sampler?.GetAwaiter().GetResult();
            StopOwnedSession();
            if (_trace != InvalidHandle) CloseTrace(_trace);
            if (_processThread != null && !_processThread.Join(TimeSpan.FromSeconds(3)))
            {
                // The thread roots this instance and its delegate; never free callback state early.
                Volatile.Write(ref _error, "ETW consumer did not exit within 3 seconds; callback state retained.");
            }
            else
            {
                if (_loggerName != IntPtr.Zero) Marshal.FreeHGlobal(_loggerName);
                _loggerName = IntPtr.Zero;
                _callback = null;
            }
            _frames.Stop();
            Volatile.Write(ref _traceHealth, (int)TelemetryHealth.Stopped);
            _cancel.Dispose();
        }
    }
}
