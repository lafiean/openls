namespace OpenLs.Telemetry;

/// <summary>Single owner, bounded reordering before the conservative confirmed endpoint.
/// The revisable fast view counts delivered event times up to now and is ALWAYS provisional.
/// Neither flushing nor observing small delays proves that all records have arrived.</summary>
public sealed class DeliveryMeasurements
{
    private readonly IMonotonicClock _clock;
    private readonly DeliveryOptions _delivery;
    private readonly OrderedHistory[] _pending, _fast;
    private readonly long[] _lastEvent = new long[2];
    private readonly long[] _uncertainUntil = new long[2];
    private readonly PipelineDiagnostics? _diagnostics;
    private readonly Action<MeasurementFault>? _fault;
    private long _generation, _start, _lastNow, _confirmedThrough, _lastPublish, _reordered, _ambiguous, _late;
    private long _lossChecked;
    private long _confirmedPublication;
    private bool _hasLossCheck;
    private double _maximumDelay;
    private TelemetrySnapshot _latest;
    public FrameAggregator Confirmed { get; }
    public TelemetrySnapshot Latest => Volatile.Read(ref _latest);

    public DeliveryMeasurements(IMonotonicClock clock, TelemetryOptions options, DeliveryOptions? delivery = null,
        PipelineDiagnostics? diagnostics = null, Action<MeasurementFault>? fault = null)
    {
        _delivery = delivery ?? new();
        _delivery.Validate(options);
        _clock = clock;
        _fault = fault;
        Confirmed = new(clock, options, fault);
        _diagnostics = diagnostics;
        _pending = [new(options.HistoryCapacity), new(options.HistoryCapacity)];
        _fast = [new(options.HistoryCapacity), new(options.HistoryCapacity)];
        _lastNow = clock.Timestamp;
        _latest = Confirmed.Latest;
    }

    public void Begin(TargetIdentity target)
    {
        Confirmed.Begin(target);
        _generation = target.Generation;
        _start = Confirmed.StartTimestamp;
        _lastNow = _clock.Timestamp;
        _confirmedThrough = Confirmed.Latest.MeasurementTimestamp;
        _lastPublish = _start;
        _maximumDelay = 0;
        for (int i = 0; i < 2; i++) { _pending[i].Clear(); _fast[i].Clear(); _lastEvent[i] = _uncertainUntil[i] = 0; }
        Publish();
    }

    public void Stop()
    {
        Confirmed.Stop();
        // Stop published its own final endpoint; keep the delivery view's drained
        // endpoint in step so the following publication cannot regress it.
        _confirmedThrough = Confirmed.Latest.MeasurementTimestamp;
        foreach (var h in _pending) h.Clear();
        foreach (var h in _fast) h.Clear();
        Publish();
    }
    public void SetHealth(TelemetryHealth health) => ApplyHealth(health, 0, 0, reportLoss: false);
    public void ReportLoss(long events, long buffers = 0) =>
        ApplyHealth(TelemetryHealth.EventLoss, events, buffers, reportLoss: true);

    /// <summary>
    /// R-7 invariant: every publication that advances the confirmed endpoint must
    /// first drain the records that are already eligible for that frozen endpoint.
    /// Health and loss reports therefore freeze the endpoint, drain while the epoch
    /// is still healthy, then latch and publish at that same endpoint.
    /// </summary>
    private void ApplyHealth(TelemetryHealth health, long events, long buffers, bool reportLoss)
    {
        if (!reportLoss && Confirmed.Health == health) return;
        bool healthy = Confirmed.Health == TelemetryHealth.Running;
        long end = _confirmedThrough;
        if (healthy)
        {
            end = Endpoint(Now());
            Drain(end);
        }
        if (reportLoss) Confirmed.ReportLoss(events, buffers, publish: false);
        else Confirmed.SetHealth(health, publish: false);
        PublishConfirmed(end, healthy);
        Publish(confirmed: false);
    }
    // A successful QUERY, not a flush-completion/consumer-progress barrier.
    public void LossChecked(long timestamp) { _lossChecked = timestamp; _hasLossCheck = true; }

    public void Add(PresentEvent e)
    {
        long now = Now();
        if (Confirmed.Health != TelemetryHealth.Running || e.Generation != _generation || e.Timestamp <= _start)
            return;
        if (e.Stream is not (PresentStream.Native or PresentStream.Output) || e.Timestamp > e.CallbackTimestamp ||
            e.CallbackTimestamp > now)
        { Fault(FaultReason.ClockFailure, e, now); SetHealth(TelemetryHealth.ClockError); return; }
        int i = (int)e.Stream;
        _diagnostics?.CallbackToQueue.Record(now - e.CallbackTimestamp);
        _diagnostics?.Consumed(now);
        double delay = (e.CallbackTimestamp - e.Timestamp) / (double)_clock.Frequency;
        _maximumDelay = Math.Max(_maximumDelay, delay);
        if ((now - e.Timestamp) / (double)_clock.Frequency > _delivery.MaximumDeliverySeconds)
            _uncertainUntil[i] = now + (long)(Confirmed.Options.ShortSeconds * _clock.Frequency);
        if (e.Timestamp <= _confirmedThrough)
        { _late++; Fault(FaultReason.LateEvent, e, now); ReportLoss(1); return; }
        // Equal event-time keys within a process are ambiguous without a provider sequence ID.
        // Fail closed, rather than guessing whether a duplicate or two real presents occurred.
        if (_pending[i].Contains(e.Timestamp) || _fast[i].Contains(e.Timestamp))
        { _ambiguous++; Fault(FaultReason.EqualTimestamp, e, now); ReportLoss(1); return; }
        if (_lastEvent[i] > e.Timestamp) _reordered++;
        _lastEvent[i] = Math.Max(_lastEvent[i], e.Timestamp);
        var item = new TimedPresent(e.Timestamp, now);
        _fast[i].Prune(now - (long)(Confirmed.Options.ShortSeconds * _clock.Frequency));
        if (!_pending[i].Insert(item))
        { Fault(FaultReason.PendingCapacity, e, now, _pending[i].Count); ReportLoss(1); }
        else if (!_fast[i].Insert(item))
        { Fault(FaultReason.FastCapacity, e, now, _fast[i].Count); ReportLoss(1); }
    }

    public TelemetrySnapshot Publish(bool confirmed = true, bool queueBacklog = false)
    {
        long now = Now();
        if ((now - _lastPublish) / (double)_clock.Frequency > _delivery.MaximumDeliverySeconds)
            for (int i = 0; i < 2; i++) _uncertainUntil[i] = now + (long)(Confirmed.Options.ShortSeconds * _clock.Frequency);
        _lastPublish = now;
        if (confirmed)
        {
            long end = Endpoint(now);
            bool healthy = Confirmed.Health == TelemetryHealth.Running;
            if (healthy) Drain(end);
            // Freeze the endpoint used for draining. The real clock can advance while
            // this loop runs; publishing a later endpoint would strand pending records.
            PublishConfirmed(healthy ? end : _confirmedThrough, healthy);
        }
        double? lossAge = _hasLossCheck ? (now - _lossChecked) / (double)_clock.Frequency : null;
        ProvisionalStream Stream(int i)
        {
            _fast[i].Prune(now - (long)(Confirmed.Options.ShortSeconds * _clock.Frequency));
            double? age = _lastEvent[i] > 0 ? (now - _lastEvent[i]) / (double)_clock.Frequency : null;
            var health = Confirmed.Health;
            var status = health == TelemetryHealth.Stopped ? ProvisionalStatus.Stopped
                : health != TelemetryHealth.Running ? ProvisionalStatus.Fault
                // Automatic-only delivery (`--flush-ms 0`) is a confirmed-only mode:
                // never present a fast estimate whose tolerance the flush cannot meet.
                : !_delivery.ExplicitFlushingEnabled ? ProvisionalStatus.AutomaticOnly
                : (now - _start) / (double)_clock.Frequency < Confirmed.Options.ShortSeconds ? ProvisionalStatus.Warmup
                : age == null ? ProvisionalStatus.Unsupported
                : queueBacklog || now < _uncertainUntil[i] || lossAge == null || lossAge < 0 ||
                    lossAge > _delivery.MaximumDeliverySeconds || age > _delivery.MaximumDeliverySeconds
                    ? ProvisionalStatus.DeliveryUncertain : ProvisionalStatus.Available;
            return new(status == ProvisionalStatus.Available ? _fast[i].Count / Confirmed.Options.ShortSeconds : null,
                _fast[i].Count, age == null ? Attribution.Unsupported : Attribution.ProcessAggregate, age, status);
        }
        var native = Stream(0); var output = Stream(1);
        long published = _clock.Timestamp;
        var fast = new ProvisionalMeasurement(now, now, Confirmed.Options.ShortSeconds,
            native.Status == ProvisionalStatus.Available || output.Status == ProvisionalStatus.Available
                ? MeasurementConfidence.Provisional : MeasurementConfidence.Unavailable,
            native, output, _maximumDelay, lossAge, _reordered, _ambiguous, _late,
            _pending[0].Count + _pending[1].Count) { PublishedTimestamp = published };
        var result = Confirmed.Latest with { Provisional = fast, PublishedTimestamp = _confirmedPublication };
        Volatile.Write(ref _latest, result);
        _diagnostics?.Published(_clock.Timestamp);
        return result;
    }

    private void Fault(FaultReason reason, PresentEvent e, long now, int? occupancy = null) =>
        _fault?.Invoke(new(reason, Confirmed.Health, e.Timestamp, e.CallbackTimestamp, now, e.Stream,
            _confirmedThrough, _late, _ambiguous, occupancy, occupancy.HasValue ? Confirmed.Options.HistoryCapacity : null));

    private long Now()
    {
        long now = _clock.Timestamp;
        // Latch without publishing: the caller publishes at the drained endpoint, so a
        // clock fault must not advance the confirmed endpoint ahead of pending records.
        if (now < _lastNow) { if (Confirmed.Health != TelemetryHealth.ClockError) _fault?.Invoke(new(FaultReason.ClockFailure, Confirmed.Health, ConsumeQpc: now, ConfirmedEndpoint: _confirmedThrough, LateEvents: _late, AmbiguousEvents: _ambiguous)); Confirmed.SetHealth(TelemetryHealth.ClockError, publish: false); return _lastNow; }
        _lastNow = now;
        return now;
    }

    private long Endpoint(long now) =>
        Math.Max(_start, now - (long)(Confirmed.Options.MeasurementDelaySeconds * _clock.Frequency));

    private void Drain(long end)
    {
        for (int i = 0; i < 2; i++)
            while (Confirmed.Health == TelemetryHealth.Running && _pending[i].Count > 0 &&
                _pending[i].At(0).Timestamp <= end)
            {
                var e = _pending[i].RemoveFirst();
                Confirmed.Add(_generation, (PresentStream)i, e.Timestamp, retentionEndpoint: end);
                _diagnostics?.ConfirmedConsumed(e.ConsumedAt);
            }
    }

    private void PublishConfirmed(long end, bool drained)
    {
        // Only advance the confirmed endpoint past records this call actually drained.
        // A failed epoch cannot drain, so it keeps its last published endpoint.
        Confirmed.Publish(drained ? end : _confirmedThrough);
        _confirmedThrough = Confirmed.Latest.MeasurementTimestamp;
        _confirmedPublication = _clock.Timestamp;
        _diagnostics?.ConfirmedPublished(_confirmedPublication);
    }

    private readonly record struct TimedPresent(long Timestamp, long ConsumedAt);
    // Append is O(1), search O(log n); only reordered inserts shift bounded storage.
    private sealed class OrderedHistory(int capacity)
    {
        private readonly TimedPresent[] _items = new TimedPresent[capacity];
        private int _head;
        public int Count { get; private set; }
        public TimedPresent At(int i) => _items[(_head + i) % _items.Length];
        private void Put(int i, TimedPresent e) => _items[(_head + i) % _items.Length] = e;
        public void Clear() { _head = Count = 0; }
        public TimedPresent RemoveFirst() { var e = At(0); _head = (_head + 1) % _items.Length; Count--; return e; }
        public void Prune(long cutoff) { while (Count > 0 && At(0).Timestamp <= cutoff) RemoveFirst(); }
        private int Find(long timestamp)
        {
            int lo = 0, hi = Count;
            while (lo < hi) { int mid = lo + (hi - lo) / 2; if (At(mid).Timestamp < timestamp) lo = mid + 1; else hi = mid; }
            return lo;
        }
        public bool Contains(long timestamp)
        {
            if (Count == 0 || At(Count - 1).Timestamp < timestamp) return false;
            int i = Find(timestamp); return i < Count && At(i).Timestamp == timestamp;
        }
        public bool Insert(TimedPresent item)
        {
            if (Count == _items.Length) return false;
            int at = Count == 0 || At(Count - 1).Timestamp < item.Timestamp ? Count : Find(item.Timestamp);
            for (int i = Count; i > at; i--) Put(i, At(i - 1));
            Put(at, item); Count++; return true;
        }
    }
}
