namespace OpenLs.Telemetry;

public sealed record DeliveryOptions(
    int ExplicitFlushMilliseconds = 20, int DrainMilliseconds = 10,
    int ProvisionalPublishMilliseconds = 25, double MaximumDeliverySeconds = .1,
    int BufferKilobytes = 64, bool Diagnostics = false)
{
    /// <summary>
    /// False when explicit flushing is disabled (<c>--flush-ms 0</c>). The automatic
    /// timer then owns delivery, so the collector must not publish an "available"
    /// provisional estimate: its 100 ms delivery tolerance cannot be met by a
    /// one-second-or-slower flush. This preserves confirmed-only diagnostic runs
    /// without widening the provisional tolerance or implying fast telemetry.
    /// </summary>
    public bool ExplicitFlushingEnabled => ExplicitFlushMilliseconds != 0;

    /// <summary>
    /// Validates the delivery contract together with the measurement options it
    /// depends on. Explicit flushing is the primary path; the integer automatic
    /// <c>EtwFlushSeconds</c> timer is the fallback. Automatic-only operation is a
    /// supported confirmed-only diagnostic mode: the provisional view is marked
    /// unavailable instead of having its tolerance silently widened. Flush ownership
    /// is separate from the confirmed holdback: <c>MeasurementDelaySeconds</c> is
    /// structural and is not derived from, or widened by, this tolerance (R-3/D-036).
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
        // With explicit flushing enabled the automatic timer is only a fallback and
        // must not be faster than the primary request. Automatic-only mode keeps the
        // provisional tolerance independent and marks the fast view unavailable.
        if (ExplicitFlushingEnabled && measurement.EtwFlushSeconds * 1000 < ExplicitFlushMilliseconds)
            throw new ArgumentOutOfRangeException(nameof(DeliveryOptions),
                "The automatic fallback flush must not be faster than the explicit primary request.");
    }
}

public enum MeasurementConfidence { Unavailable, Provisional }
public enum ProvisionalStatus { Warmup, Available, Unsupported, DeliveryUncertain, Stopped, Fault, AutomaticOnly }
public sealed record ProvisionalStream(double? PresentsPerSecond, int Samples, Attribution Attribution,
    double? LastEventAgeSeconds, ProvisionalStatus Status);
public sealed record ProvisionalMeasurement(long Timestamp, long MeasurementTimestamp, double Seconds,
    MeasurementConfidence Confidence, ProvisionalStream Native, ProvisionalStream Output,
    double MaximumObservedDeliverySeconds, double? LossCheckAgeSeconds,
    long ReorderedEvents, long AmbiguousEvents, long LateEvents, int PendingEvents)
{
    public long PublishedTimestamp { get; init; } = Timestamp;
}
