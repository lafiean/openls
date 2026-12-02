namespace OpenLs.Telemetry;

/// <summary>Diagnostic threshold timing only, not controller policy. An already-crossed
/// or missing pre-step baseline cannot establish response to an actual workload step.</summary>
public sealed class ResponseTrial
{
    private readonly long _step, _frequency;
    private readonly double _threshold;
    private readonly bool _below;
    private long _baselineRead;
    private double? _baseline;
    public bool? Eligible { get; private set; }
    public long? ResponseTicks { get; private set; }
    public ResponseTrial(long step, bool below, double threshold, long frequency)
    {
        if (step <= 0 || frequency <= 0 || !double.IsFinite(threshold) || threshold <= 0)
            throw new ArgumentOutOfRangeException(nameof(step));
        _step = step; _below = below; _threshold = threshold; _frequency = frequency;
    }
    private bool Crossed(double value) => _below ? value < _threshold : value >= _threshold;
    public void Observe(long read, long endpoint, double? rate, bool available)
    {
        available &= rate.HasValue && double.IsFinite(rate.Value) && rate.Value >= 0;
        if (read < _step)
        {
            _baseline = available ? rate : null;
            _baselineRead = read;
            return;
        }
        Eligible ??= _baseline.HasValue && !Crossed(_baseline.Value) &&
            (_step - _baselineRead) / (double)_frequency <= .1;
        if (Eligible == true && ResponseTicks == null && endpoint > _step && endpoint <= read &&
            available && Crossed(rate!.Value)) ResponseTicks = read - _step;
    }
}
