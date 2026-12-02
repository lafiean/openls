namespace OpenLs.Telemetry;

// Optional fixed-memory histograms. Updates are allocation-free and thread-safe;
// percentile extraction/serialization belongs to the diagnostic caller, outside callbacks.
public sealed record LatencyDistribution(long Count, double? MedianUpperMs, double? P95UpperMs,
    double? P99UpperMs, double? MaximumMs, long OverflowAbove10Seconds);

public sealed class LatencyHistogram(long frequency)
{
    private readonly long _frequency = frequency > 0 ? frequency : throw new ArgumentOutOfRangeException(nameof(frequency));
    private readonly long[] _bins = new long[10002]; // 0..10000ms upper bounds, then >10s overflow
    private long _count, _maximum;
    public void Record(long ticks)
    {
        if (ticks < 0) return;
        int bin = (int)Math.Min(10001, Math.Ceiling(ticks * 1000.0 / _frequency));
        Interlocked.Increment(ref _bins[bin]);
        long old = Volatile.Read(ref _maximum);
        while (ticks > old) { long seen = Interlocked.CompareExchange(ref _maximum, ticks, old); if (seen == old) break; old = seen; }
        Interlocked.Increment(ref _count);
    }
    public LatencyDistribution Read()
    {
        long count = Volatile.Read(ref _count);
        double? Percentile(double p, int required)
        {
            if (count < required) return null;
            long rank = (long)Math.Ceiling(p * count), n = 0;
            for (int i = 0; i < _bins.Length; i++)
            {
                n += Volatile.Read(ref _bins[i]);
                if (n >= rank) return i == 10001 ? null : i;
            }
            return null; // concurrent report; take the final report after stopping for consistency
        }
        return new(count, Percentile(.5, 20), Percentile(.95, 100), Percentile(.99, 1000),
            count == 0 ? null : Volatile.Read(ref _maximum) * 1000.0 / _frequency, Volatile.Read(ref _bins[10001]));
    }
}

public sealed class PipelineDiagnostics
{
    public LatencyHistogram EventToCallback { get; }
    public LatencyHistogram CallbackToQueue { get; }
    public LatencyHistogram ConsumedToProvisional { get; }
    public LatencyHistogram ConsumedToConfirmed { get; }
    public LatencyHistogram ProvisionalPublicationToRead { get; }
    public LatencyHistogram ConfirmedPublicationToRead { get; }
    public LatencyHistogram ProvisionalEndpointAge { get; }
    public LatencyHistogram ConfirmedEndpointAge { get; }
    public LatencyHistogram FlushDuration { get; }
    public LatencyHistogram FlushInterval { get; }
    private readonly long[] _consumed;
    private readonly long[] _confirmedConsumed;
    private int _count, _confirmedCount;
    private long _lastRead = -1;
    private long _lastConfirmedRead = -1;
    public long DiagnosticDrops, FlushCalls, FlushErrors, EventsLost, BuffersLost, QueueDrops, MaximumQueueDepth;
    public long LateDeliveries;
    public long EffectiveBufferKilobytes, EffectiveMinimumBuffers, EffectiveMaximumBuffers, AllocatedBuffers, BuffersWritten;
    public PipelineDiagnostics(long frequency, int capacity)
    {
        if (frequency <= 0 || capacity is < 16 or > 131072) throw new ArgumentOutOfRangeException(nameof(capacity));
        EventToCallback = new(frequency); CallbackToQueue = new(frequency);
        ConsumedToProvisional = new(frequency); ConsumedToConfirmed = new(frequency);
        ProvisionalPublicationToRead = new(frequency); ConfirmedPublicationToRead = new(frequency);
        ProvisionalEndpointAge = new(frequency); ConfirmedEndpointAge = new(frequency);
        FlushDuration = new(frequency); FlushInterval = new(frequency);
        _consumed = new long[capacity];
        _confirmedConsumed = new long[capacity];
    }
    // These two methods are sampler-owned.
    public void Consumed(long timestamp)
    {
        if (_count == _consumed.Length) { Interlocked.Increment(ref DiagnosticDrops); return; }
        _consumed[_count++] = timestamp;
    }
    public void Published(long now)
    {
        for (int i = 0; i < _count; i++) ConsumedToProvisional.Record(now - _consumed[i]);
        _count = 0;
    }
    public void ConfirmedConsumed(long timestamp)
    {
        if (_confirmedCount == _confirmedConsumed.Length) { Interlocked.Increment(ref DiagnosticDrops); return; }
        _confirmedConsumed[_confirmedCount++] = timestamp;
    }
    public void ConfirmedPublished(long now)
    {
        for (int i = 0; i < _confirmedCount; i++) ConsumedToConfirmed.Record(now - _confirmedConsumed[i]);
        _confirmedCount = 0;
    }
    // Hook for a future controller; currently records Snapshot reads by diagnostics/legacy consumers.
    public void ObserveRead(TelemetrySnapshot snapshot, long now)
    {
        long publication = snapshot.Provisional?.PublishedTimestamp ?? snapshot.PublishedTimestamp;
        if (Advance(ref _lastConfirmedRead, snapshot.PublishedTimestamp))
        {
            ConfirmedPublicationToRead.Record(now - snapshot.PublishedTimestamp);
            ConfirmedEndpointAge.Record(now - snapshot.MeasurementTimestamp);
        }
        if (!Advance(ref _lastRead, publication)) return;
        ProvisionalPublicationToRead.Record(now - publication);
        if (snapshot.Provisional is {} fast) ProvisionalEndpointAge.Record(now - fast.MeasurementTimestamp);
    }
    private static bool Advance(ref long last, long publication)
    {
        long old = Volatile.Read(ref last);
        while (publication > old)
        {
            long seen = Interlocked.CompareExchange(ref last, publication, old);
            if (seen == old) return true;
            old = seen;
        }
        return false;
    }
    public object Report() => new
    {
        EventToCallback = EventToCallback.Read(), CallbackToQueue = CallbackToQueue.Read(),
        ConsumedToProvisional = ConsumedToProvisional.Read(), ConsumedToConfirmed = ConsumedToConfirmed.Read(),
        ProvisionalPublicationToRead = ProvisionalPublicationToRead.Read(), ConfirmedPublicationToRead = ConfirmedPublicationToRead.Read(),
        ProvisionalEndpointAge = ProvisionalEndpointAge.Read(),
        ConfirmedEndpointAge = ConfirmedEndpointAge.Read(), FlushDuration = FlushDuration.Read(), FlushInterval = FlushInterval.Read(),
        DiagnosticDrops = Volatile.Read(ref DiagnosticDrops), FlushCalls = Volatile.Read(ref FlushCalls),
        FlushErrors = Volatile.Read(ref FlushErrors), LateDeliveries = Volatile.Read(ref LateDeliveries),
        EventsLost = Volatile.Read(ref EventsLost), BuffersLost = Volatile.Read(ref BuffersLost),
        QueueDrops = Volatile.Read(ref QueueDrops), MaximumQueueDepth = Volatile.Read(ref MaximumQueueDepth),
        EffectiveBufferKilobytes, EffectiveMinimumBuffers, EffectiveMaximumBuffers, AllocatedBuffers, BuffersWritten
    };
}
