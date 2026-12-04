using OpenLs.Policy;
using OpenLs.Telemetry;

namespace OpenLs.Controller;

public enum ControllerTickState { Evaluated, SkippedInFlight, GateClosed }

/// <summary>
/// What is actually known about the last actuation. <see cref="ObservedActive"/> means the
/// native status callback reported the expected target active after submission. It still
/// does not prove the profile was adopted: ApplySettings has no acknowledgment (Q-006).
/// </summary>
public enum ActuationEvidence { NotSubmitted, Submitted, ObservedActive, Unconfirmed, Failed, Blocked }

public sealed record ActuationCommand(
    ProfileSnapshot Profile, ActuationToken Token, CapabilityOperation Operation,
    bool Provisional, string Reason);

public sealed record ControllerTick(
    ControllerTickState TickState, PolicyDecision? Decision, ActuationCommand? Command,
    ActuationEvidence Evidence, string? Reason, long Epoch);

public sealed record ControllerOptions(
    double DeliveryToleranceSeconds = .1, double AdoptionWindowSeconds = .25)
{
    public void Validate()
    {
        if (!double.IsFinite(DeliveryToleranceSeconds) || DeliveryToleranceSeconds is < .001 or > 1)
            throw new ArgumentOutOfRangeException(nameof(DeliveryToleranceSeconds));
        if (!double.IsFinite(AdoptionWindowSeconds) || AdoptionWindowSeconds is < .05 or > 30)
            throw new ArgumentOutOfRangeException(nameof(AdoptionWindowSeconds));
    }
}

/// <summary>
/// Portable frame-generation controller. It owns the desired FG state, the last submitted
/// profile and adoption evidence; it has no Activate/Deactivate member, so an automatic
/// capture restart is unrepresentable. Native application happens only through
/// <see cref="IActuator"/> on the serialized dispatcher, and only after the token and
/// profile digest are re-checked there.
/// </summary>
public sealed class FrameGenController
{
    private readonly PolicySettings _settings;
    private readonly CapabilityGate _capabilities;
    private readonly ProfileSnapshot _baseProfile;
    private readonly IActuator _actuator;
    private readonly ISerializedDispatcher _dispatcher;
    private readonly IMonotonicClock _clock;
    private readonly ControllerOptions _options;
    private readonly ActuationRegistry _registry;
    private readonly ResultQueue _results = new();
    private readonly object _dispatchGate = new();

    // Written by the evaluation owner and read by the user-intent thread
    // (PreActivationProfile / DesiredMode): volatile reference fields, atomic and ordered.
    private volatile PolicyState _policyState = new();
    private volatile FgDesired _desired = FgDesired.Bypass;
    private ProfileSnapshot? _applied;              // cross-thread (user toggle clears it)
    private ProfileSnapshot? _pendingProfile;        // evaluation owner only
    private ActuationToken? _pendingToken;           // evaluation owner only
    private ActuationToken? _awaitingToken;          // cross-thread invalidation via registry only
    private ActuationEvidence _evidence = ActuationEvidence.NotSubmitted;
    private long _submittedAtTicks;
    private long _lastSubmitTicks = long.MinValue;
    private long _lastObservationSequence;
    private long _evaluatedEpoch = long.MinValue;    // evaluation owner only
    private long _unconfirmedEpoch = -1;
    private long _failedEpoch = -1;
    private bool _lastCoreActive;
    private int _evaluating;
    private int _userStopped;
    private int _gateClosed;
    private long _submitted;
    private long _aborted;
    private long _abortedPartial;
    private long _failed;
    private long _posted;

    public FrameGenController(PolicySettings settings, CapabilityGate capabilities,
        ProfileSnapshot legacyBaseProfile, long epoch, TargetIdentity? target,
        IActuator actuator, ISerializedDispatcher dispatcher, IMonotonicClock clock,
        ControllerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(capabilities);
        ArgumentNullException.ThrowIfNull(legacyBaseProfile);
        ArgumentNullException.ThrowIfNull(actuator);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(clock);
        settings.Validate();
        legacyBaseProfile.Validate();
        _options = options ?? new();
        _options.Validate();
        _settings = settings;
        _capabilities = capabilities;
        _baseProfile = legacyBaseProfile;
        _actuator = actuator;
        _dispatcher = dispatcher;
        _clock = clock;
        _registry = new ActuationRegistry(epoch, target);
    }

    public CapabilityGate Capabilities => _capabilities;
    public PolicyMode DesiredMode => _policyState.Mode;
    public ActuationEvidence Evidence => _evidence;
    public CapabilityOperation LastOperation { get; private set; } = CapabilityOperation.ApplyInactiveProfile;

    public ActuationCommand? PendingCommand =>
        _pendingProfile is null || _pendingToken is not { } token
            ? null
            : new ActuationCommand(_pendingProfile, token, LastOperation, false, "pending");
    public long Epoch => _registry.Epoch;
    public long SubmittedCount => Interlocked.Read(ref _submitted);
    public long AbortedCount => Interlocked.Read(ref _aborted);
    public long AbortedPartialCount => Interlocked.Read(ref _abortedPartial);
    public long FailedCount => Interlocked.Read(ref _failed);
    public long PostedCount => Interlocked.Read(ref _posted);
    public bool GateClosed => Volatile.Read(ref _gateClosed) != 0;

    /// <summary>
    /// Effective provisional budget (F-11): the production facade already pre-ages the
    /// provisional view with the delivery tolerance, so a larger policy budget cannot be
    /// honored. The controller re-applies the minimum explicitly instead of relying on a
    /// documented trap.
    /// </summary>
    public double EffectiveProvisionalSeconds =>
        Math.Min(_options.DeliveryToleranceSeconds, _settings.MaximumProvisionalAgeSeconds);

    /// <summary>Pre-activation profile for the S3 user-toggle path. The controller never activates.</summary>
    public ProfileSnapshot PreActivationProfile(InitialProfiles profiles, bool policyHasSuitableDecision)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        var target = policyHasSuitableDecision ? _baseProfile.WithFg(_desired) : profiles.StaticCli;
        target.Validate();
        return target;
    }

    /// <summary>
    /// Manual stop path. Must be called on the thread that accepts the user intent,
    /// synchronously before the manual native call. The registry closes the session and
    /// bumps the epoch under its own lock, so neither queued work nor a tick that already
    /// passed its stopped check can actuate after this point.
    /// </summary>
    public void InvalidateForUserStop()
    {
        Volatile.Write(ref _userStopped, 1);
        Volatile.Write(ref _applied, null);       // the toggle path owns the next profile apply
        _desired = FgDesired.Bypass;              // no stale target survives the session
        _registry.StopSession();
    }

    /// <summary>Manual activation (off → on). A new capture session re-opens dispatch.</summary>
    public void NotifyUserStarted(TargetIdentity? target)
    {
        Volatile.Write(ref _applied, null);
        _desired = FgDesired.Bypass;
        _registry.StartSession(target);
        Volatile.Write(ref _userStopped, 0);
    }

    /// <summary>Target replacement: window, owning PID or creation identity changed (F-7).</summary>
    public void InvalidateForTargetChange(TargetIdentity? target) => _registry.SetTarget(target);

    /// <summary>
    /// Close the gate: no new actuation can be posted and every token becomes stale,
    /// atomically with respect to <see cref="Tick"/>. Shutdown callers may close early
    /// (before disposing telemetry) and post the final native call later.
    /// </summary>
    public long CloseGate()
    {
        lock (_dispatchGate)
        {
            Volatile.Write(ref _gateClosed, 1);
            return _registry.CloseGate();
        }
    }

    /// <summary>
    /// Post the final native call under the same lock that guards posting. With the gate
    /// already closed no actuation can be enqueued after it; the queue is FIFO, so every
    /// earlier submission runs (and aborts) first. The caller performs the bounded wait.
    /// </summary>
    public long PostFinal(Action final)
    {
        ArgumentNullException.ThrowIfNull(final);
        lock (_dispatchGate)
        {
            _dispatcher.Post(final);
            return _registry.Epoch;
        }
    }

    /// <summary>Convenience for tests: close and post the final call in one step.</summary>
    public ShutdownSequence EnqueueShutdown(Action uninit)
    {
        ArgumentNullException.ThrowIfNull(uninit);
        long epoch = CloseGate();
        PostFinal(uninit);
        return new ShutdownSequence(true, epoch, true, Interlocked.Read(ref _submitted));
    }

    public sealed record ShutdownSequence(bool GateClosed, long EpochAtClose, bool UninitEnqueued,
        long SubmittedBeforeClose);

    /// <summary>Test/host hook: the single-evaluation-owner guard.</summary>
    public bool TryEnterEvaluation() => Interlocked.CompareExchange(ref _evaluating, 1, 0) == 0;

    public void ExitEvaluation() => Volatile.Write(ref _evaluating, 0);

    public ControllerTick Tick(TelemetrySnapshot snapshot, IMonotonicClock clock, UserIntent intent,
        TargetIdentity? expectedTarget, NativeObservation? observation, bool coreAvailable)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(clock);
        if (clock.Frequency != _clock.Frequency)
            throw new ArgumentException("Tick and dispatch timestamps must share one clock domain.", nameof(clock));
        if (Volatile.Read(ref _gateClosed) != 0)
            return new(ControllerTickState.GateClosed, null, null, _evidence, "gate-closed", _registry.Epoch);
        if (!TryEnterEvaluation())
            return new(ControllerTickState.SkippedInFlight, null, null, _evidence, "evaluation-in-flight", _registry.Epoch);
        try
        {
            return EvaluateTick(snapshot, clock, intent, expectedTarget, observation, coreAvailable);
        }
        finally
        {
            ExitEvaluation();
        }
    }

    private ControllerTick EvaluateTick(TelemetrySnapshot snapshot, IMonotonicClock clock, UserIntent intent,
        TargetIdentity? expectedTarget, NativeObservation? observation, bool coreAvailable)
    {
        // A target identity change is a session change: invalidate before anything else.
        if (!Equals(expectedTarget, _registry.Target)) InvalidateForTargetChange(expectedTarget);

        // Any epoch change since the last evaluation (manual stop, manual start, target
        // replacement, shutdown) ends the previous session. Evaluation-owner state from
        // that session must not be carried into this one: a stale awaiting submission would
        // otherwise time out into Unconfirmed *in the new epoch* and block generation for
        // the whole session, and a stale applied/pending profile would suppress a redispatch.
        long epoch = _registry.Epoch;
        if (epoch != _evaluatedEpoch) ResetSessionState(epoch);

        DrainResults();

        // F-11: apply the effective provisional budget before the policy sees the snapshot.
        snapshot = TelemetryFreshness.AtRead(snapshot, clock, _settings.Telemetry.StaleSeconds,
            EffectiveProvisionalSeconds);

        bool stopped = Volatile.Read(ref _userStopped) != 0 || intent == UserIntent.Stopped;
        var decision = ResponsivenessPolicy.Evaluate(_settings, _policyState, snapshot, clock, intent, expectedTarget);
        _policyState = decision.State;

        UpdateAdoption(observation, clock);

        var (desired, mappingReason) = MapDesired(decision, snapshot);
        _desired = desired;

        if (!coreAvailable) return Report(decision, null, "core-not-ready");
        if (stopped) return Report(decision, null, "user-stopped");
        if (mappingReason is not null) return Report(decision, null, mappingReason);
        if (desired.Generate && decision.Reason != PolicyReason.Generating)
            return Report(decision, null, "not-confirmed-generating");

        bool coreActive = observation is { Active: true } && coreAvailable;
        // Capture activation is user-driven and its profile apply is outside the controller.
        // On the rising edge the applied profile becomes unknown: never deduce "already
        // bypassed" from a pre-activation submission.
        if (coreActive && !_lastCoreActive) Volatile.Write(ref _applied, null);
        _lastCoreActive = coreActive;
        var operation = SelectOperation(desired, coreActive, out string? noOpReason);
        if (operation is null) return Report(decision, null, noOpReason ?? "no-operation");

        var capability = CheckCapability(operation.Value);
        if (capability is not null) return Report(decision, null, capability);

        var profile = _baseProfile.WithFg(desired);
        try { profile.Validate(); }
        catch (ArgumentOutOfRangeException ex) { return Report(decision, null, "invalid-profile:" + ex.ParamName); }
        var capabilityCheck = profile.ValidateCapability(_capabilities);
        if (!capabilityCheck.Ok) return Report(decision, null, "invalid-profile:" + capabilityCheck.Reason);

        var applied = Volatile.Read(ref _applied);
        if (applied is not null && applied.FgRelevantEquals(profile))
            return Report(decision, null, "already-applied");
        if (_pendingProfile is not null && _pendingProfile.FgRelevantEquals(profile))
            return Report(decision, null, "already-pending");

        long now = clock.Timestamp;
        // Protective bypass pre-empts spacing; generation changes respect the dwell.
        if (desired.Generate && _lastSubmitTicks != long.MinValue &&
            (now - _lastSubmitTicks) / (double)clock.Frequency < _settings.MinimumDwellSeconds)
            return Report(decision, null, "minimum-dwell");
        // No retry and no escalation after unconfirmed/failed actuation. Only a new session
        // epoch (manual stop/restart or target replacement) re-authorizes generation work.
        if (desired.Generate && _evidence == ActuationEvidence.Unconfirmed && _unconfirmedEpoch == _registry.Epoch)
            return Report(decision, null, "adoption-unconfirmed");
        if (desired.Generate && _evidence == ActuationEvidence.Failed && _failedEpoch == _registry.Epoch)
            return Report(decision, null, "actuation-failed");

        ActuationCommand? command = null;
        lock (_dispatchGate)
        {
            // The epoch claim is atomic with the gate/session check: a stop or a target
            // replacement that happened after this tick's checks makes the claim fail.
            if (!_registry.TryBeginDispatch(epoch, profile, out var token))
                return Report(decision, null, "session-changed");
            _pendingProfile = profile;
            _pendingToken = token;
            _evidence = ActuationEvidence.NotSubmitted;
            LastOperation = operation.Value;
            Interlocked.Increment(ref _posted);
            var postedProfile = profile;
            var postedToken = token;
            bool provisional = decision.Reason == PolicyReason.ProvisionalProtection;
            _dispatcher.Post(() => Execute(postedProfile, postedToken));
            command = new ActuationCommand(postedProfile, postedToken, operation.Value, provisional,
                decision.Reason.ToString());
        }
        return Report(decision, command, "submitted");
    }

    private ControllerTick Report(PolicyDecision decision, ActuationCommand? command, string reason) =>
        new(ControllerTickState.Evaluated, decision, command, _evidence, reason, _registry.Epoch);

    /// <summary>
    /// Discard evaluation-owner state that belongs to a session epoch that has ended.
    /// Never touches <see cref="_policyState"/>: the policy's own Stopped/warmup handling
    /// (not a state reset) is what a new session must observe.
    /// </summary>
    private void ResetSessionState(long epoch)
    {
        _evaluatedEpoch = epoch;
        _pendingProfile = null;
        _pendingToken = null;
        _awaitingToken = null;
        _evidence = ActuationEvidence.NotSubmitted;
        _unconfirmedEpoch = -1;
        _failedEpoch = -1;
        _lastSubmitTicks = long.MinValue;
        _lastCoreActive = false;
        Volatile.Write(ref _applied, null); // the new session has no known applied profile
    }

    /// <summary>
    /// Test seam: run one dispatch body exactly as the queue would, with an explicit
    /// (profile, token) pair. Internal so production cannot fabricate identity; the public
    /// path always mints the token from the same immutable snapshot it posts.
    /// </summary>
    internal void DispatchForTest(ProfileSnapshot profile, ActuationToken token) => Execute(profile, token);

    private void UpdateAdoption(NativeObservation? observation, IMonotonicClock clock)
    {
        if (observation is { } obs && obs.Sequence > _lastObservationSequence)
        {
            _lastObservationSequence = obs.Sequence;
            if (_awaitingToken is { } awaiting && obs.ObservedAtTicks >= _submittedAtTicks)
            {
                if (obs.Error)
                {
                    _evidence = ActuationEvidence.Failed;
                    _failedEpoch = _registry.Epoch;
                    _awaitingToken = null;
                }
                else if (obs.Active && _registry.IsCurrent(awaiting) && Matches(obs, awaiting) is (true, true))
                {
                    _evidence = ActuationEvidence.ObservedActive;
                    _awaitingToken = null;
                }
            }
        }
        if (_awaitingToken is not null &&
            (clock.Timestamp - _submittedAtTicks) / (double)clock.Frequency >= _options.AdoptionWindowSeconds)
        {
            _evidence = ActuationEvidence.Unconfirmed; // no retry, no escalation, no restart fallback
            _unconfirmedEpoch = _registry.Epoch;
            _awaitingToken = null;
        }
    }

    private static (bool Window, bool Process) Matches(NativeObservation observation, ActuationToken token)
    {
        if (token.Target is not { } target) return (false, false);
        bool window = observation.Window == target.Window;
        bool process = observation.Pid > 0 && observation.Pid == target.Native.Pid;
        return (window, process);
    }

    private void DrainResults()
    {
        while (_results.TryDequeue(out var result))
        {
            // Every result is tagged with the epoch that produced it. A result from a
            // session that has since ended cannot describe this session, so it is dropped
            // instead of being allowed to mark the new epoch failed/unconfirmed. It can
            // still release the pending marker it was posted for.
            if (result.Token.Epoch != _registry.Epoch)
            {
                if (_pendingToken == result.Token) { _pendingProfile = null; _pendingToken = null; }
                continue;
            }
            switch (result.Kind)
            {
                case ActuationResultKind.Submitted:
                    if (!_registry.IsCurrent(result.Token)) continue; // stale success never credits
                    if (_pendingToken == result.Token)
                    {
                        _pendingProfile = null;
                        _pendingToken = null;
                    }
                    Volatile.Write(ref _applied, result.Profile);
                    _awaitingToken = result.Token;
                    _submittedAtTicks = result.CompletedAtTicks;
                    _lastSubmitTicks = result.CompletedAtTicks;
                    _evidence = ActuationEvidence.Submitted;
                    break;
                case ActuationResultKind.Aborted:
                    if (_pendingToken == result.Token) { _pendingProfile = null; _pendingToken = null; }
                    break;
                case ActuationResultKind.AbortedPartial:
                    if (_pendingToken == result.Token) { _pendingProfile = null; _pendingToken = null; }
                    _evidence = ActuationEvidence.NotSubmitted; // the call happened, adoption is not proven
                    break;
                case ActuationResultKind.Failed:
                    if (_pendingToken == result.Token) { _pendingProfile = null; _pendingToken = null; }
                    _awaitingToken = null;
                    _evidence = ActuationEvidence.Failed;
                    _failedEpoch = _registry.Epoch;
                    break;
            }
        }
    }

    /// <summary>
    /// Desired → profile intent. Only a confirmed <see cref="PolicyReason.Generating"/>
    /// decision may request output frames; every provisional reason maps to bypass only.
    /// The requested-FPS → multiplier choice is an explicit, unverified adapter (F-10).
    /// </summary>
    private (FgDesired Desired, string? Reason) MapDesired(PolicyDecision decision, TelemetrySnapshot snapshot)
    {
        if (decision.Reason != PolicyReason.Generating || decision.RequestedOutputFps is not double requested)
            return (FgDesired.Bypass, null);
        if (!double.IsFinite(requested) || requested <= 0)
            return (FgDesired.Bypass, "invalid-output-request");
        if (!decision.Measurement.Suitable)
            return (FgDesired.Bypass, "unconfirmed-generating");

        var window = _settings.Window switch
        {
            AveragingWindow.Short => snapshot.Short,
            AveragingWindow.Medium => snapshot.Medium,
            _ => snapshot.Long
        };
        if (window.Native.PresentsPerSecond is not double native || !double.IsFinite(native) || native <= 0)
            return (FgDesired.Bypass, "native-rate-unavailable");

        double multiplier = Math.Clamp(requested / native, 1, _settings.MaximumEffectiveMultiplier);
        if (multiplier <= 1 + 1e-6) return (FgDesired.Bypass, "multiplier-one-unverified");
        float value = (float)multiplier;
        // Prefer the documented integer fixed modes when they fit inside the policy cap.
        float rounded = MathF.Round(value);
        if (rounded >= 2 && rounded <= _settings.MaximumEffectiveMultiplier + 1e-6) value = rounded;

        return (new FgDesired(true, FrameGeneration: 1, Lsfg2Mode: _baseProfile.Lsfg2Mode,
            Lsfg3Mode: 0, Multiplier: value, Target: (float)_settings.TargetFps,
            FlowScale: _baseProfile.LsfgFlowScale, Size: _baseProfile.LsfgSize), null);
    }

    private CapabilityOperation? SelectOperation(FgDesired desired, bool coreActive, out string? reason)
    {
        reason = null;
        if (coreActive)
        {
            if (desired.Generate) return CapabilityOperation.ApplyLiveActive;
            var applied = Volatile.Read(ref _applied);
            if (applied is not null && applied.FrameGeneration == 0 && CoversFgOff(applied))
            { reason = "already-bypassed"; return null; }
            return CapabilityOperation.FgDisable;
        }
        if (desired.Generate) return CapabilityOperation.ApplyInactiveProfile;
        reason = "already-inactive";
        return null;
    }

    private static bool CoversFgOff(ProfileSnapshot profile) => profile.FrameGeneration == 0;

    private string? CheckCapability(CapabilityOperation operation)
    {
        if (_capabilities.Verdict(operation) != CapabilityVerdict.Supported)
            return "blocked:" + CapabilityOperations.Name(operation) + ":" + _capabilities.Verdict(operation);
        // Any change while capture is active must also be recorded capture-preserving.
        if (operation is CapabilityOperation.ApplyLiveActive or CapabilityOperation.FgDisable &&
            _capabilities.Verdict(CapabilityOperation.CapturePreservedOnFgChange) != CapabilityVerdict.Supported)
            return "blocked:" + CapabilityOperations.Name(CapabilityOperation.CapturePreservedOnFgChange) + ":not-supported";
        return null;
    }

    private void Execute(ProfileSnapshot profile, ActuationToken token)
    {
        if (profile.Digest() != token.ProfileDigest)
        {
            Interlocked.Increment(ref _aborted);
            _results.Publish(new(token, ActuationResultKind.Aborted, profile, _clock.Timestamp, "profile-digest"));
            return;
        }
        if (!_registry.IsCurrent(token))
        {
            Interlocked.Increment(ref _aborted);
            _results.Publish(new(token, ActuationResultKind.Aborted, profile, _clock.Timestamp, "stale-token"));
            return;
        }
        try
        {
            _actuator.Submit(profile);
            Interlocked.Increment(ref _submitted);
        }
        catch (Exception ex)
        {
            Interlocked.Increment(ref _failed);
            _results.Publish(new(token, ActuationResultKind.Failed, profile, _clock.Timestamp,
                ex.GetType().Name + ": " + ex.Message));
            return;
        }
        if (!_registry.IsCurrent(token))
        {
            Interlocked.Increment(ref _abortedPartial);
            _results.Publish(new(token, ActuationResultKind.AbortedPartial, profile, _clock.Timestamp, "epoch-changed"));
            return;
        }
        _results.Publish(new(token, ActuationResultKind.Submitted, profile, _clock.Timestamp, null));
    }
}
