using OpenLs.Policy;
using OpenLs.Telemetry;

namespace OpenLs.Controller;

/// <summary>
/// The only execution seam the controller uses. Production wraps CoreThread (STA/OLE
/// owner); tests use a deterministic FIFO queue. The controller never blocks the
/// dispatcher and never calls native code itself.
/// </summary>
public interface ISerializedDispatcher
{
    /// <summary>Queue work on the single serialized owner. FIFO; work must not overlap.</summary>
    void Post(Action work);
}

/// <summary>
/// Profile application seam. Implementations must submit the complete 33-argument
/// profile and must not start/stop capture. <c>ApplySettings</c> is void upstream, so a
/// normal return is "call returned", never "adoption confirmed".
/// </summary>
public interface IActuator
{
    void Submit(ProfileSnapshot profile);
}

public enum NativeObservationError
{
    None = 0,
    ResizeFailed = 1,
    LargeOffset = 2,
    CaptureFailed = 3
}

/// <summary>
/// Immutable snapshot of the native status callback (OpenLs.Native.StatusListener,
/// source-verified at 598f3b9). The callback thread only publishes this object; it must
/// never evaluate policy, take controller locks or call into the dispatcher.
/// <see cref="Pid"/> is the owning process of <see cref="Window"/> as resolved off the
/// control path; 0 means unknown and is never sufficient for adoption.
/// </summary>
public sealed record NativeObservation(
    int Status, long Window, int Pid, int ErrorCode, long ObservedAtTicks, long Sequence)
{
    public bool Error => ErrorCode != 0;
    public bool Active => ErrorCode == 0 && Status is 1 or 2;
}

/// <summary>
/// Lock-free single-writer/multi-reader observation box. <see cref="Publish"/> performs one
/// volatile reference write plus a counter increment: no locks, no blocking, no allocation
/// on the publish path (the caller constructs the immutable record).
/// </summary>
public sealed class ObservationBox
{
    private NativeObservation? _latest;
    private long _published;

    public long Published => Interlocked.Read(ref _published);

    public void Publish(NativeObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        Volatile.Write(ref _latest, observation);
        Interlocked.Increment(ref _published);
    }

    public bool TryRead(out NativeObservation observation)
    {
        var value = Volatile.Read(ref _latest);
        observation = value!;
        return value is not null;
    }

    /// <summary>
    /// Drop the retained observation on a capture-session change. A status callback is
    /// edge-triggered, so the last observation can be arbitrarily old while capture is
    /// active; keeping it across a manual stop/start would let a pre-stop "active" record
    /// authorize intent in the new (not yet confirmed) session.
    /// </summary>
    public void Clear() => Volatile.Write(ref _latest, null);
}

public enum ActuationResultKind { Submitted, Aborted, AbortedPartial, Failed }

/// <summary>Outcome published by the dispatcher thread and consumed by the evaluation owner.</summary>
public sealed record ActuationResult(
    ActuationToken Token, ActuationResultKind Kind, ProfileSnapshot? Profile,
    long CompletedAtTicks, string? Detail);

/// <summary>Bounded result channel: dispatcher thread writes, evaluation owner drains.</summary>
public sealed class ResultQueue
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<ActuationResult> _results = new();
    private readonly int _capacity;

    public ResultQueue(int capacity = 64)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
    }

    public int Count => _results.Count;

    public void Publish(ActuationResult result)
    {
        _results.Enqueue(result);
        // Bounded: dropping the oldest result can only lose an abort/result notice, never
        // invent a submission. Capacity cannot be reached at the controller's one-post-per-
        // tick cadence because every tick drains the queue first; it exists as a hard bound.
        while (_results.Count > _capacity) _results.TryDequeue(out _);
    }

    public bool TryDequeue(out ActuationResult result) => _results.TryDequeue(out result!);
}
