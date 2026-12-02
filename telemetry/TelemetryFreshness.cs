namespace OpenLs.Telemetry;

/// <summary>Read-time freshness in the snapshot's monotonic clock domain.</summary>
public static class TelemetryFreshness
{
    public static TelemetrySnapshot AtRead(TelemetrySnapshot snapshot, IMonotonicClock clock, double maximumAgeSeconds)
    {
        if (!double.IsFinite(maximumAgeSeconds) || maximumAgeSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumAgeSeconds));
        if (snapshot.Health != TelemetryHealth.Running) return snapshot;

        long now = clock.Timestamp;
        MeasurementValidity? invalid = null;
        if (clock.Frequency <= 0 || snapshot.Frequency != clock.Frequency ||
            now < snapshot.Timestamp || snapshot.MeasurementTimestamp > snapshot.Timestamp)
            invalid = MeasurementValidity.ClockError;
        else if (((double)now - snapshot.MeasurementTimestamp) / snapshot.Frequency > maximumAgeSeconds)
            invalid = MeasurementValidity.Stale;

        double publicationAge = ((double)now - snapshot.Timestamp) / snapshot.Frequency;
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
