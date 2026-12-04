using OpenLs.Telemetry;

namespace OpenLs.Controller;

/// <summary>
/// Identity of one proposed actuation. Every field must still match the registry when
/// the queued work runs; a mismatch aborts before (or immediately after) the native call.
/// </summary>
public readonly record struct ActuationToken(
    long Epoch, TargetIdentity? Target, long ProfileVersion, ulong ProfileDigest);

/// <summary>
/// Single atomic source of session identity. Writers are the evaluation owner (target
/// change), the user-intent paths (stop/start), and shutdown. Readers are the dispatch
/// body, so the check is lock-free and cannot be starved by a slow tick.
/// </summary>
/// <remarks>
/// The session flag is part of the same lock-protected state as the epoch. That is what
/// closes the stop-vs-dispatch race: a tick that already passed its stopped check cannot
/// claim a token after <see cref="StopSession"/> ran in the same lock, and a token claimed
/// before it is staled by the epoch bump. A user thread therefore never has to wait for
/// the dispatcher lock.
/// </remarks>
public sealed class ActuationRegistry
{
    private sealed record State(long Epoch, TargetIdentity? Target, long ProfileVersion, bool GateOpen, bool SessionOpen);

    private readonly object _write = new();
    private State _state;

    public ActuationRegistry(long epoch, TargetIdentity? target)
    {
        if (epoch < 0) throw new ArgumentOutOfRangeException(nameof(epoch));
        _state = new State(epoch, target, 0, true, true);
    }

    private State Read() => Volatile.Read(ref _state);
    public long Epoch => Read().Epoch;
    public TargetIdentity? Target => Read().Target;
    public long ProfileVersion => Read().ProfileVersion;
    public bool GateOpen => Read().GateOpen;
    /// <summary>False between a manual stop and the next manual start; no token may be claimed.</summary>
    public bool SessionOpen => Read().SessionOpen;

    /// <summary>
    /// Claim the next profile version, only while the gate and the session are open and
    /// the epoch is still the one the caller evaluated under. The returned token is the
    /// only live one and binds this exact profile's digest.
    /// </summary>
    /// <remarks>
    /// The <paramref name="expectedEpoch"/> precondition closes the stop/start race that the
    /// session flag alone cannot: a tick that read "not stopped", then lost the CPU while a
    /// manual stop *and* a manual start ran, would otherwise claim a token in the new session
    /// using decisions (policy state, telemetry, target) derived from the old one. Requiring
    /// the exact epoch forces that tick to discard its work instead of actuating on it.
    /// </remarks>
    public bool TryBeginDispatch(long expectedEpoch, ProfileSnapshot profile, out ActuationToken token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        lock (_write)
        {
            var s = _state;
            if (!s.GateOpen || !s.SessionOpen || s.Epoch != expectedEpoch) { token = default; return false; }
            var next = s with { ProfileVersion = s.ProfileVersion + 1 };
            _state = next;
            token = new ActuationToken(next.Epoch, next.Target, next.ProfileVersion, profile.Digest());
            return true;
        }
    }

    /// <summary>
    /// Invalidate every token issued so far and (optionally) replace the target identity.
    /// Target replacement is a new session identity but not a user stop: the session state
    /// is preserved so an automatic bypass/recovery decision may still be dispatched.
    /// </summary>
    public long Invalidate(TargetIdentity? target = null, bool updateTarget = false)
    {
        lock (_write)
        {
            var s = _state;
            _state = new State(s.Epoch + 1, updateTarget ? target : s.Target, s.ProfileVersion, s.GateOpen, s.SessionOpen);
            return _state.Epoch;
        }
    }

    /// <summary>Target replacement (window or owning process identity changed).</summary>
    public long SetTarget(TargetIdentity? target) => Invalidate(target, updateTarget: true);

    /// <summary>
    /// Manual stop. Invalidate every token and close the session in one atomic step, on the
    /// thread that accepted the user intent and before the manual native call. Closing the
    /// session (not just bumping the epoch) means a tick that races the stop cannot claim a
    /// fresh token in the new epoch and act after the stop.
    /// </summary>
    public long StopSession()
    {
        lock (_write)
        {
            var s = _state;
            _state = new State(s.Epoch + 1, s.Target, s.ProfileVersion, s.GateOpen, false);
            return _state.Epoch;
        }
    }

    /// <summary>Manual start (off → on): a new capture session re-opens dispatch under a new epoch.</summary>
    public long StartSession(TargetIdentity? target)
    {
        lock (_write)
        {
            var s = _state;
            _state = new State(s.Epoch + 1, target, s.ProfileVersion, s.GateOpen, true);
            return _state.Epoch;
        }
    }

    /// <summary>Final closure for shutdown. The gate never reopens in a process run.</summary>
    public long CloseGate()
    {
        lock (_write)
        {
            var s = _state;
            _state = new State(s.Epoch + 1, s.Target, s.ProfileVersion, false, false);
            return _state.Epoch;
        }
    }

    public bool IsCurrent(in ActuationToken token)
    {
        var s = Read();
        return s.GateOpen && s.SessionOpen && token.Epoch == s.Epoch &&
            token.ProfileVersion == s.ProfileVersion && Equals(token.Target, s.Target);
    }
}

public enum CapabilityOperation
{
    ApplyInactiveProfile,
    ApplyLiveActive,
    FgDisable,
    MultiplierOne,
    MultiplierFractional,
    TargetAdaptive,
    CapturePreservedOnFgChange
}

public static class CapabilityOperations
{
    public static string Name(CapabilityOperation operation) => operation switch
    {
        CapabilityOperation.ApplyInactiveProfile => "apply.inactive-profile",
        CapabilityOperation.ApplyLiveActive => "apply.live-active",
        CapabilityOperation.FgDisable => "fg.disable",
        CapabilityOperation.MultiplierOne => "fg.multiplier.one",
        CapabilityOperation.MultiplierFractional => "fg.multiplier.fractional",
        CapabilityOperation.TargetAdaptive => "fg.target.adaptive",
        CapabilityOperation.CapturePreservedOnFgChange => "capture.preserved-on-fg-change",
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    public static IReadOnlyList<CapabilityOperation> All { get; } = Enum.GetValues<CapabilityOperation>();
}
