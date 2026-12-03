namespace OpenLs.Telemetry;

public sealed record DeliveryOptions(
    int ExplicitFlushMilliseconds = 20, int DrainMilliseconds = 10,
    int ProvisionalPublishMilliseconds = 25, double MaximumDeliverySeconds = .1,
    int BufferKilobytes = 64, bool Diagnostics = false)
{
    /// <summary>
    /// Validates the delivery contract together with the measurement options it
    /// depends on. Explicit flushing is the primary path. The integer automatic
    /// <c>EtwFlushSeconds</c> timer is only a fallback: when explicit flushing is
    /// enabled it must not be faster than the primary request, and when explicit
    /// flushing is disabled it becomes the only flush path, so its period must fit
    /// inside the delivery tolerance (R-6). Flush ownership is separate from the
    /// confirmed holdback: <c>MeasurementDelaySeconds</c> is structural and is not
    /// derived from, or widened by, this tolerance (R-3/D-036).
    /// </summary>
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
        double automaticFlushSeconds = measurement.EtwFlushSeconds;
        if (ExplicitFlushMilliseconds == 0)
        {
            // The automatic timer is primary here. A tolerance shorter than one flush
            // period would leave the provisional view permanently DeliveryUncertain.
            if (automaticFlushSeconds > MaximumDeliverySeconds)
                throw new ArgumentOutOfRangeException(nameof(DeliveryOptions),
                    "Explicit flushing is disabled but the automatic flush period exceeds the delivery tolerance.");
        }
        else if (automaticFlushSeconds * 1000 < ExplicitFlushMilliseconds)
            throw new ArgumentOutOfRangeException(nameof(DeliveryOptions),
                "The automatic fallback flush must not be faster than the explicit primary request.");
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
