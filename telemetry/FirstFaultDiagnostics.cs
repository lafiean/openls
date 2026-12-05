namespace OpenLs.Telemetry;

public enum FaultReason
{
    TraceLoss, QueueOverflow, LateEvent, EqualTimestamp, PendingCapacity, FastCapacity,
    ConfirmedCapacity, ClockFailure, PermissionFailure, TraceFailure, TraceResourceBudget, TargetUnavailable
}

// All nullable fields mean unavailable, never zero. Event fields exist only at a fault site.
public readonly record struct MeasurementFault(FaultReason Reason, TelemetryHealth HealthBefore,
    long? EventQpc = null, long? CallbackQpc = null, long? ConsumeQpc = null,
    PresentStream? Stream = null, long? ConfirmedEndpoint = null, long? LateEvents = null,
    long? AmbiguousEvents = null, int? Occupancy = null, int? Capacity = null);
public sealed record RawTraceLoss(long QueryQpc, uint EventsLost, uint LogBuffersLost, uint RealTimeBuffersLost);
public sealed record FaultEvidence(string Session, ulong? OwnedTraceSessionHandle, long Frequency, long ObservedQpc,
    long RequestedGeneration, long RequestedWindow, long? BoundGeneration,
    TelemetryHealth TraceHealthBefore, TelemetryHealth MeasurementHealthObserved,
    RawTraceLoss? RawTraceLoss, long QueueDrops, int QueueDepth,
    MeasurementFault Fault, string? Operation, int? Win32Code,
    long MeasurementEndpointObserved, long? MeasurementTargetGenerationObserved,
    long? LateEventsObserved, long? AmbiguousEventsObserved);
public sealed record PublishedFault(long Attempt, FaultEvidence Evidence);

/// <summary>Fixed first slot plus eight later failures. Producers never wait, format or call a sink.
/// First means first reservation by Interlocked, not earliest physical event. A reserved slot
/// can briefly be unavailable to the reader. Later overflow is counted, never overwrites first.</summary>
public sealed class FaultScope(long epoch)
{
    public long Epoch { get; } = epoch;
    private readonly PublishedFault?[] _records = new PublishedFault?[9];
    private long _attempts;
    private readonly long[] _reasonCounts = new long[Enum.GetValues<FaultReason>().Length];
    public long Count(FaultReason reason) => Volatile.Read(ref _reasonCounts[(int)reason]);
    public long Attempts => Volatile.Read(ref _attempts);
    public long Omitted => Math.Max(0, Attempts - _records.Length);
    public PublishedFault? Read(int slot) => Volatile.Read(ref _records[slot]);
    public void Record(in FaultEvidence evidence)
    {
        long attempt = Reserve(evidence.Fault.Reason);
        if (attempt is >= 1 and <= 9)
            Interlocked.CompareExchange(ref _records[(int)attempt - 1], new(attempt, evidence), null);
    }
    // Reserve before constructing evidence, keeping fault storms allocation bounded.
    public long Reserve(FaultReason? reason = null)
    {
        if (reason is {} value) Interlocked.Increment(ref _reasonCounts[(int)value]);
        return Interlocked.Increment(ref _attempts);
    }
    public bool Retains(long attempt) => attempt is >= 1 and <= 9;
    public void Publish(long attempt, FaultEvidence evidence)
    {
        if (Retains(attempt)) Interlocked.CompareExchange(ref _records[(int)attempt - 1], new(attempt, evidence), null);
    }
}

/// <summary>One session scope and last eight measurement epochs. Begin is sampler-owned.
/// Epoch references captured by a producer remain valid after replacement, so old faults cannot
/// be relabeled into the new epoch. Eviction is explicit; this is bounded diagnostic retention.</summary>
public sealed class FirstFaultDiagnostics(string session, long frequency)
{
    public string Session { get; } = session;
    public long Frequency { get; } = frequency;
    public FaultScope SessionScope { get; } = new(0);
    private readonly FaultScope?[] _epochs = new FaultScope?[8];
    private long _begun;
    public long EvictedEpochs => Math.Max(0, Volatile.Read(ref _begun) - _epochs.Length);
    public FaultScope Begin(long generation)
    {
        var scope = new FaultScope(generation);
        long index = Interlocked.Increment(ref _begun) - 1;
        Volatile.Write(ref _epochs[index % _epochs.Length], scope);
        return scope;
    }
    public FaultScope? ReadEpoch(int slot) => Volatile.Read(ref _epochs[slot]);
    public static string StopEvidence(bool explicitUserStop, int status, int error, bool targetAvailable) =>
        explicitUserStop ? "ExplicitStopRequestedHumanOriginUnverified" : error != 0 ? "CallbackError"
        : status == 0 ? "CoreOffObservedCauseUnknown" : !targetAvailable ? "TargetUnavailable" : "TargetAvailable";
}
