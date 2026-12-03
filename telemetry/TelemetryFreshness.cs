namespace OpenLs.Telemetry;

/// <summary>Read-time freshness in the snapshot's monotonic clock domain.</summary>
public static class TelemetryFreshness
{
    /// <summary>
    /// Read-time freshness. Both budgets are required: the confirmed budget guards
    /// measurement validity, while the provisional budget is a separate, explicit
    /// contract (R-5) that must never silently default. Provisional numbers are
    /// suppressed rather than repaired when either budget or a delivery gate fails.
    /// </summary>
    public static TelemetrySnapshot AtRead(TelemetrySnapshot snapshot, IMonotonicClock clock, double maximumAgeSeconds,
        double maximumProvisionalAgeSeconds)
    {
        if (!double.IsFinite(maximumAgeSeconds) || maximumAgeSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumAgeSeconds));
        if (!double.IsFinite(maximumProvisionalAgeSeconds) || maximumProvisionalAgeSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumProvisionalAgeSeconds));
        if (snapshot.Provisional is {} fast)
        {
            double age = (clock.Timestamp - fast.Timestamp) / (double)snapshot.Frequency;
            bool fault = snapshot.Health != TelemetryHealth.Running || snapshot.Frequency <= 0 || clock.Frequency != snapshot.Frequency ||
                age < 0 || fast.MeasurementTimestamp > fast.Timestamp;
            ProvisionalStream ReadFast(ProvisionalStream stream) => fault || age > maximumProvisionalAgeSeconds ||
                fast.LossCheckAgeSeconds == null || fast.LossCheckAgeSeconds + age > maximumProvisionalAgeSeconds ||
                stream.LastEventAgeSeconds + age > maximumProvisionalAgeSeconds ? stream with
                {
                    PresentsPerSecond = null,
                    Status = fault ? ProvisionalStatus.Fault : ProvisionalStatus.DeliveryUncertain
                } : stream;
            var native = ReadFast(fast.Native); var output = ReadFast(fast.Output);
            if (!ReferenceEquals(native, fast.Native) || !ReferenceEquals(output, fast.Output))
                snapshot = snapshot with { Provisional = fast with
                {
                    Native = native, Output = output,
                    Confidence = native.Status == ProvisionalStatus.Available || output.Status == ProvisionalStatus.Available
                        ? MeasurementConfidence.Provisional : MeasurementConfidence.Unavailable
                } };
        }
        if (snapshot.Health != TelemetryHealth.Running) return snapshot;

        long now = clock.Timestamp;
        MeasurementValidity? invalid = null;
        if (clock.Frequency <= 0 || snapshot.Frequency != clock.Frequency ||
            now < snapshot.Timestamp || snapshot.MeasurementTimestamp > snapshot.Timestamp)
            invalid = MeasurementValidity.ClockError;
        else if (((double)now - snapshot.MeasurementTimestamp) / snapshot.Frequency > maximumAgeSeconds)
            invalid = MeasurementValidity.Stale;

        double publicationAge = ((double)now - snapshot.Timestamp) / snapshot.Frequency;
        if (invalid == MeasurementValidity.ClockError && snapshot.Provisional is {} inconsistent)
            snapshot = snapshot with { Provisional = inconsistent with
            {
                Confidence = MeasurementConfidence.Unavailable,
                Native = inconsistent.Native with { PresentsPerSecond = null, Status = ProvisionalStatus.Fault },
                Output = inconsistent.Output with { PresentsPerSecond = null, Status = ProvisionalStatus.Fault }
            } };
        StreamMeasurement ReadStream(StreamMeasurement stream)
        {
            var reason = invalid;
            if (reason == null && stream.Validity is MeasurementValidity.Valid or MeasurementValidity.ZeroActivity &&
                stream.LastEventAgeSeconds is double age && age + publicationAge > maximumAgeSeconds)
                reason = MeasurementValidity.Stale;
            return reason is MeasurementValidity validity ? stream with
            {
                PresentsPerSecond = null, Validity = validity, FrameTimes = null
            } : stream;
        }
        WindowMeasurement ReadWindow(WindowMeasurement window)
        {
            var native = ReadStream(window.Native);
            var output = ReadStream(window.Output);
            return ReferenceEquals(native, window.Native) && ReferenceEquals(output, window.Output) ? window : window with
            {
                Native = native, Output = output, EffectiveRatio = null
            };
        }

        var shortWindow = ReadWindow(snapshot.Short);
        var medium = ReadWindow(snapshot.Medium);
        var longWindow = ReadWindow(snapshot.Long);
        if (ReferenceEquals(shortWindow, snapshot.Short) && ReferenceEquals(medium, snapshot.Medium) &&
            ReferenceEquals(longWindow, snapshot.Long)) return snapshot;
        return snapshot with
        {
            Health = invalid == MeasurementValidity.ClockError ? TelemetryHealth.ClockError : snapshot.Health,
            Short = shortWindow, Medium = medium, Long = longWindow
        };
    }
}
