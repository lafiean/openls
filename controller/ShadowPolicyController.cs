using System.Diagnostics;
using OpenLs.Policy;
using OpenLs.Telemetry;

namespace OpenLs.Controller;

public enum ShadowEvaluationStatus { Evaluated, SkippedInFlight, Cancelled }
public enum ShadowNativeSubmission { NotAttempted }
public enum ShadowAdoption { Unknown }

/// <summary>
/// Callback receipt metadata. The native status callback exposes no origin timestamp,
/// owning PID, or session token, so receipt time cannot establish callback identity.
/// </summary>
public sealed record ShadowObservation(
    int Status,
    long Window,
    int ErrorCode,
    long ReceivedAtTicks,
    long Sequence,
    long TargetGeneration,
    long TargetWindow,
    long SessionEpoch);

public sealed record ShadowPolicyEvaluation(
    ShadowEvaluationStatus Status,
    long SessionEpoch,
    TargetIdentity? Target,
    UserIntent Intent,
    PolicyDecision? Decision,
    ShadowNativeSubmission NativeSubmission,
    ShadowAdoption Adoption);

/// <summary>
/// Serialized, portable shadow evaluation. This type has no actuator, dispatcher,
/// capability-to-actuation path, profile mapping, or capture lifecycle dependency.
/// </summary>
public sealed class ShadowPolicyController
{
    private readonly PolicySettings _settings;
    private PolicyState _state = new();
    private TargetIdentity? _target;
    private long _stateEpoch = 1;
    private long _sessionEpoch = 1;
    private long _lastObservationSequence;
    private int _evaluating;

    public ShadowPolicyController(PolicySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        settings.Validate();
        _settings = settings;
    }

    public long SessionEpoch => Interlocked.Read(ref _sessionEpoch);

    public long InvalidateSession() => Interlocked.Increment(ref _sessionEpoch);

    public ShadowPolicyEvaluation Evaluate(TelemetrySnapshot snapshot, IMonotonicClock clock,
        ShadowObservation? observation)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(clock);

        long session = SessionEpoch;
        if (Interlocked.CompareExchange(ref _evaluating, 1, 0) != 0)
            return Result(ShadowEvaluationStatus.SkippedInFlight, session, snapshot.Target,
                UserIntent.Stopped, null);

        try
        {
            TargetIdentity? target = snapshot.Target;
            if (_stateEpoch != session || _target != target)
            {
                _state = new PolicyState();
                _stateEpoch = session;
                _target = target;
                _lastObservationSequence = 0;
            }

            long now = clock.Timestamp;
            UserIntent intent = ResolveIntent(observation, target, session, now);
            PolicyDecision decision = ResponsivenessPolicy.Evaluate(
                _settings, _state, snapshot, clock, intent, target);

            if (SessionEpoch != session)
                return Result(ShadowEvaluationStatus.Cancelled, SessionEpoch, target,
                    UserIntent.Stopped, null);

            _state = decision.State;
            return Result(ShadowEvaluationStatus.Evaluated, session, target, intent, decision);
        }
        finally
        {
            Volatile.Write(ref _evaluating, 0);
        }
    }

    private UserIntent ResolveIntent(ShadowObservation? observation, TargetIdentity? target,
        long session, long now)
    {
        if (observation is not { } value || target is not { } identity ||
            value.SessionEpoch != session || value.TargetGeneration != identity.Generation ||
            value.TargetWindow != identity.Window || value.Window != identity.Window ||
            value.Sequence <= 0 || value.Sequence < _lastObservationSequence ||
            value.ReceivedAtTicks > now || value.ErrorCode != 0)
            return UserIntent.Stopped;

        _lastObservationSequence = Math.Max(_lastObservationSequence, value.Sequence);
        return value.Status switch
        {
            1 => UserIntent.Paused,
            2 => UserIntent.Running,
            _ => UserIntent.Stopped
        };
    }

    private static ShadowPolicyEvaluation Result(ShadowEvaluationStatus status, long session,
        TargetIdentity? target, UserIntent intent, PolicyDecision? decision) =>
        new(status, session, target, intent, decision,
            ShadowNativeSubmission.NotAttempted, ShadowAdoption.Unknown);
}

public sealed class ShadowLogThrottle
{
    private readonly long _intervalTicks;
    private string? _lastKey;
    private string? _pendingKey;
    private long? _lastEmission;
    private int _suppressed;

    public ShadowLogThrottle(TimeSpan interval)
    {
        if (interval <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(interval));
        _intervalTicks = (long)Math.Ceiling(interval.TotalSeconds * Stopwatch.Frequency);
    }

    public string? Update(string key, long timestamp, long frequency)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (timestamp < 0 || frequency <= 0)
            throw new ArgumentOutOfRangeException(nameof(timestamp));

        if (!string.Equals(key, _lastKey, StringComparison.Ordinal))
        {
            _lastKey = key;
            _pendingKey = key;
        }

        if (_pendingKey is null)
            return null;
        if (_lastEmission is long last)
        {
            if (timestamp < last)
                throw new InvalidOperationException("Shadow log clock moved backwards.");
            if ((double)(timestamp - last) / frequency < _intervalTicks / (double)Stopwatch.Frequency)
            {
                _suppressed++;
                return null;
            }
        }

        string output = _pendingKey;
        if (_suppressed > 0) output += $" (suppressed {_suppressed} changes)";
        _pendingKey = null;
        _suppressed = 0;
        _lastEmission = timestamp;
        return output;
    }

    public string? Flush()
    {
        if (_pendingKey is null) return null;
        string output = _pendingKey;
        if (_suppressed > 0) output += $" (suppressed {_suppressed} changes)";
        _pendingKey = null;
        _suppressed = 0;
        return output;
    }
}
