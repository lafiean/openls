namespace OpenLs.Telemetry;

public sealed record DeliveryOptions(
    int ExplicitFlushMilliseconds = 20, int DrainMilliseconds = 10,
    int ProvisionalPublishMilliseconds = 25, double MaximumDeliverySeconds = .1,
    int BufferKilobytes = 64, bool Diagnostics = false)
{
    public void Validate(TelemetryOptions measurement)
    {
        measurement.Validate();
        if ((ExplicitFlushMilliseconds != 0 && ExplicitFlushMilliseconds is < 10 or > 1000) ||
            DrainMilliseconds is < 5 or > 100 || ProvisionalPublishMilliseconds is < 10 or > 100 ||
            ProvisionalPublishMilliseconds < DrainMilliseconds ||
            ProvisionalPublishMilliseconds / 1000.0 > measurement.ShortSeconds ||
            !double.IsFinite(MaximumDeliverySeconds) || MaximumDeliverySeconds is < .025 or > 1 ||
            MaximumDeliverySeconds < ProvisionalPublishMilliseconds / 1000.0 ||
            BufferKilobytes is < 4 or > 64)
            throw new ArgumentOutOfRangeException(nameof(DeliveryOptions));
    }
}

public enum MeasurementConfidence { Unavailable, Provisional }
public enum ProvisionalStatus { Warmup, Available, Unsupported, DeliveryUncertain, Stopped, Fault }
public sealed record ProvisionalStream(double? PresentsPerSecond, int Samples, Attribution Attribution,
    double? LastEventAgeSeconds, ProvisionalStatus Status);
public sealed record ProvisionalMeasurement(long Timestamp, long MeasurementTimestamp, double Seconds,
    MeasurementConfidence Confidence, ProvisionalStream Native, ProvisionalStream Output,
    double MaximumObservedDeliverySeconds, double? LossCheckAgeSeconds,
    long ReorderedEvents, long AmbiguousEvents, long LateEvents, int PendingEvents)
{
    public long PublishedTimestamp { get; init; } = Timestamp;
}
