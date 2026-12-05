using System.Diagnostics;

namespace OpenLs.Telemetry;

public interface IMonotonicClock
{
    long Frequency { get; }
    long Timestamp { get; }
}

public sealed class StopwatchClock : IMonotonicClock
{
    public long Frequency => Stopwatch.Frequency;
    public long Timestamp => Stopwatch.GetTimestamp();
}

// UTC creation time is an identity token only. All durations use the monotonic clock.
public readonly record struct ProcessIdentity(int Pid, long CreationTimeUtcTicks);
public sealed record TargetIdentity(long Generation, long Window, ProcessIdentity Native, ProcessIdentity Output);
public enum PresentStream { Native, Output }
public enum Attribution { Unsupported, ProcessAggregate, SingleSwapChain }
public enum TelemetryHealth { Running, Stopped, TraceFailure, PermissionFailure, EventLoss, ClockError, TargetExited }
public enum MeasurementValidity
{
    Warmup, Valid, ZeroActivity, Stale, UnsupportedAttribution, Stopped,
    TraceFailure, PermissionFailure, EventLoss, ClockError, TargetExited
}

public sealed record TelemetryOptions(
    double ShortSeconds = .25, double MediumSeconds = 1, double LongSeconds = 5,
    double SnapshotSeconds = .1, double StaleSeconds = 2, int HistoryCapacity = 32768,
    int QueueCapacity = 8192, double MeasurementDelaySeconds = 0, int EtwFlushSeconds = 1)
{
    public void Validate()
    {
        static bool Range(double v, double min, double max) => double.IsFinite(v) && v >= min && v <= max;
        if (!Range(ShortSeconds, .05, 30) || !Range(MediumSeconds, ShortSeconds, 30) ||
            !Range(LongSeconds, MediumSeconds, 30) || !Range(SnapshotSeconds, .01, 1) ||
            SnapshotSeconds > ShortSeconds || !Range(StaleSeconds, ShortSeconds, 60) ||
            !Range(MeasurementDelaySeconds, 0, 5) ||
            EtwFlushSeconds is < 1 or > 60 ||
            HistoryCapacity is < 16 or > 131072 || QueueCapacity is < 16 or > 131072)
            throw new ArgumentOutOfRangeException(nameof(TelemetryOptions), "Invalid telemetry windows, cadence, freshness, or resource bounds.");
    }
}

public sealed record FrameTimeStatistics(int Intervals, double MeanMs, double MinimumMs, double MaximumMs, double StandardDeviationMs);
public sealed record StreamMeasurement(double? PresentsPerSecond, int Samples, double CoverageSeconds,
    double CoverageFraction, double? LastEventAgeSeconds, MeasurementValidity Validity,
    Attribution Attribution, FrameTimeStatistics? FrameTimes);
public sealed record WindowMeasurement(double Seconds, StreamMeasurement Native, StreamMeasurement Output, double? EffectiveRatio);
public sealed record TelemetrySnapshot(long Timestamp, long MeasurementTimestamp, long Frequency, TargetIdentity? Target,
    TelemetryHealth Health, WindowMeasurement Short, WindowMeasurement Medium, WindowMeasurement Long,
    long RejectedEvents, long DroppedEvents, long LostBuffers, int RetainedEvents)
{
    // Separate contract: never substituted for Short/Medium/Long or the legacy Rate facade.
    public ProvisionalMeasurement? Provisional { get; init; }
    public long PublishedTimestamp { get; init; } = Timestamp;
}

/// <summary>
/// Single writer aggregation. Call lifecycle, Add and Publish from one owner. Readers only
/// read Latest, an atomically published immutable object graph. Timestamps share the clock's
/// epoch/frequency. Windows supplies raw QPC present-start time, not callback arrival time.
/// </summary>
public sealed class FrameAggregator
{
    private readonly IMonotonicClock _clock;
    private readonly TelemetryOptions _options;
    private readonly History _native, _output;
    private readonly Action<MeasurementFault>? _fault;
    private TargetIdentity? _target;
    private TelemetryHealth _health = TelemetryHealth.Stopped;
    private long _start, _lastNow, _rejected, _dropped, _lostBuffers, _publishedThrough, _generation;
    private TelemetrySnapshot _latest;

    public FrameAggregator(IMonotonicClock clock, TelemetryOptions? options = null, Action<MeasurementFault>? fault = null)
    {
        _fault = fault;
        _options = options ?? new();
        _options.Validate();
        if (clock.Frequency is <= 0 or > 1_000_000_000_000)
            throw new ArgumentOutOfRangeException(nameof(clock));
        _clock = clock;
        _native = new(_options.HistoryCapacity);
        _output = new(_options.HistoryCapacity);
        _start = _lastNow = clock.Timestamp;
        _latest = Build(_lastNow);
    }

    public TelemetrySnapshot Latest => Volatile.Read(ref _latest);
    public TelemetryOptions Options => _options;
    public TelemetryHealth Health => _health;
    public long StartTimestamp => _start;

    public void Begin(TargetIdentity target, Attribution native = Attribution.Unsupported, Attribution output = Attribution.Unsupported)
    {
        if (target.Generation <= _generation ||
            target.Native.Pid <= 0 || target.Output.Pid <= 0 || target.Native.Pid == target.Output.Pid ||
            target.Native.CreationTimeUtcTicks <= 0 || target.Output.CreationTimeUtcTicks <= 0)
            throw new ArgumentException("Distinct, identified native and output processes are required.", nameof(target));
        long now = Now();
        if (_health == TelemetryHealth.ClockError) return;
        _target = target;
        _generation = target.Generation;
        _start = now;
        _publishedThrough = now;
        _native.Clear(native);
        _output.Clear(output);
        _health = TelemetryHealth.Running;
        Publish();
    }

    public void SetHealth(TelemetryHealth health, bool publish = true)
    {
        // Failure is latched for this measurement epoch. Begin starts a fresh epoch.
        if (_health == health) return;
        if (_health != TelemetryHealth.Running && health == TelemetryHealth.Running) return;
        _health = health;
        if (publish) Publish();
    }

    public void Stop()
    {
        _target = null;
        _native.Clear(Attribution.Unsupported);
        _output.Clear(Attribution.Unsupported);
        _health = TelemetryHealth.Stopped;
        Publish();
    }

    public void ReportLoss(long count, long lostBuffers = 0, bool publish = true)
    {
        _dropped += Math.Max(0, count);
        _lostBuffers += Math.Max(0, lostBuffers);
        SetHealth(TelemetryHealth.EventLoss, publish);
    }

    public void Add(long generation, PresentStream stream, long timestamp, long? retentionEndpoint = null)
    {
        long now = Now();
        if (retentionEndpoint is long retain && (retain < _publishedThrough || retain > End(now)))
            throw new ArgumentOutOfRangeException(nameof(retentionEndpoint));
        History h = stream == PresentStream.Native ? _native : _output;
        if (_health != TelemetryHealth.Running || _target?.Generation != generation || timestamp <= _start)
        { _rejected++; return; }
        if (timestamp > now || (h.Last is long last && timestamp < last))
        { _fault?.Invoke(new(FaultReason.ClockFailure, _health, timestamp, ConsumeQpc: now, Stream: stream, ConfirmedEndpoint: _publishedThrough)); _rejected++; SetHealth(TelemetryHealth.ClockError); return; }
        if (timestamp <= _publishedThrough)
        { _fault?.Invoke(new(FaultReason.LateEvent, _health, timestamp, ConsumeQpc: now, Stream: stream, ConfirmedEndpoint: _publishedThrough)); _rejected++; ReportLoss(1); return; }
        Prune(h, retentionEndpoint ?? End(now));
        if (!h.Add(timestamp)) { _fault?.Invoke(new(FaultReason.ConfirmedCapacity, _health, timestamp, ConsumeQpc: now, Stream: stream, ConfirmedEndpoint: _publishedThrough, Occupancy: _options.HistoryCapacity, Capacity: _options.HistoryCapacity)); ReportLoss(1); return; }
        // Observation establishes process-level DXGI activity, not a specific render chain.
        if (h.Attribution == Attribution.Unsupported) h.Attribution = Attribution.ProcessAggregate;
    }

    public TelemetrySnapshot Publish(long? measurementEndpoint = null)
    {
        long now = Now();
        long end = measurementEndpoint ?? End(now);
        if (measurementEndpoint.HasValue && (end < _publishedThrough || end > End(now)))
            throw new ArgumentOutOfRangeException(nameof(measurementEndpoint));
        Prune(_native, end);
        Prune(_output, end);
        var snapshot = Build(now, end);
        _publishedThrough = snapshot.MeasurementTimestamp;
        Volatile.Write(ref _latest, snapshot);
        return snapshot;
    }

    private long Now()
    {
        long now = _clock.Timestamp;
        if (now < _lastNow) { if (_health != TelemetryHealth.ClockError) _fault?.Invoke(new(FaultReason.ClockFailure, _health, ConsumeQpc: now, ConfirmedEndpoint: _publishedThrough)); _health = TelemetryHealth.ClockError; return _lastNow; }
        _lastNow = now;
        return now;
    }

    private void Prune(History h, long endpoint)
    {
        double cutoff = endpoint - _options.LongSeconds * _clock.Frequency;
        while (h.Count > 0 && h.At(0) <= cutoff) h.RemoveFirst();
    }

    private long End(long now) => Math.Max(_start, now - (long)(_options.MeasurementDelaySeconds * _clock.Frequency));

    private TelemetrySnapshot Build(long now, long? endpoint = null) => new(now, endpoint ?? End(now), _clock.Frequency, _target, _health,
        Window(_options.ShortSeconds, now, endpoint ?? End(now)), Window(_options.MediumSeconds, now, endpoint ?? End(now)), Window(_options.LongSeconds, now, endpoint ?? End(now)),
        _rejected, _dropped, _lostBuffers, _native.Count + _output.Count);

    private WindowMeasurement Window(double seconds, long now, long end)
    {
        var native = Measure(_native, seconds, now, end);
        var output = Measure(_output, seconds, now, end);
        double? ratio = native.PresentsPerSecond is > 0 && output.PresentsPerSecond is double rate
            ? rate / native.PresentsPerSecond.Value : null;
        return new(seconds, native, output, ratio);
    }

    private StreamMeasurement Measure(History h, double seconds, long now, long end)
    {
        double coverage = Math.Clamp((end - _start) / (double)_clock.Frequency, 0, seconds);
        double? age = h.Last is long last ? (now - last) / (double)_clock.Frequency : null;
        double cutoff = end - seconds * _clock.Frequency;
        int first = h.FirstAfter(cutoff), after = h.FirstAfter(end), count = after - first;
        MeasurementValidity validity = _health switch
        {
            TelemetryHealth.Running when coverage < seconds => MeasurementValidity.Warmup,
            TelemetryHealth.Running when h.Attribution == Attribution.Unsupported => MeasurementValidity.UnsupportedAttribution,
            TelemetryHealth.Running when age > _options.StaleSeconds => MeasurementValidity.Stale,
            TelemetryHealth.Running when count == 0 => MeasurementValidity.ZeroActivity,
            TelemetryHealth.Running => MeasurementValidity.Valid,
            TelemetryHealth.Stopped => MeasurementValidity.Stopped,
            TelemetryHealth.TraceFailure => MeasurementValidity.TraceFailure,
            TelemetryHealth.PermissionFailure => MeasurementValidity.PermissionFailure,
            TelemetryHealth.EventLoss => MeasurementValidity.EventLoss,
            TelemetryHealth.ClockError => MeasurementValidity.ClockError,
            _ => MeasurementValidity.TargetExited
        };
        bool valid = validity is MeasurementValidity.Valid or MeasurementValidity.ZeroActivity;
        FrameTimeStatistics? frames = null;
        if (valid && h.Attribution == Attribution.SingleSwapChain && count >= 2)
        {
            double mean = 0, m2 = 0, min = double.MaxValue, max = 0;
            int n = 0;
            for (int i = first + 1; i < after; i++)
            {
                double gap = (h.At(i) - h.At(i - 1)) * 1000.0 / _clock.Frequency;
                n++;
                double delta = gap - mean;
                mean += delta / n;
                m2 += delta * (gap - mean);
                min = Math.Min(min, gap); max = Math.Max(max, gap);
            }
            frames = new(n, mean, min, max, Math.Sqrt(m2 / n));
        }
        return new(valid ? count / seconds : null, count, coverage, coverage / seconds, age, validity, h.Attribution, frames);
    }

    private sealed class History(int capacity)
    {
        private readonly long[] _events = new long[capacity];
        private int _head;
        public int Count { get; private set; }
        public long? Last { get; private set; }
        public Attribution Attribution;
        public long At(int index) => _events[(_head + index) % _events.Length];
        public void Clear(Attribution attribution) { _head = Count = 0; Last = null; Attribution = attribution; }
        public void RemoveFirst() { _head = (_head + 1) % _events.Length; Count--; }
        public bool Add(long timestamp)
        {
            if (Count == _events.Length) return false;
            _events[(_head + Count++) % _events.Length] = timestamp;
            Last = timestamp;
            return true;
        }
        public int FirstAfter(double cutoff)
        {
            int lo = 0, hi = Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                if (At(mid) <= cutoff) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
    }
}
