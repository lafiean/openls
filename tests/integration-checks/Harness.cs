using OpenLs.Policy;
using OpenLs.Telemetry;

namespace OpenLs.Validation;

/// <summary>Deterministic simulated monotonic clock. Not a Windows scheduling model.</summary>
public sealed class SimulationClock : IMonotonicClock
{
    public long Now;
    public long Frequency => 1_000_000;
    public long Timestamp => Now;
}

/// <summary>
/// One simulated workload segment. Rates are present starts per second; delivery delay
/// is the model's event-to-callback latency, not a measured Windows value.
/// </summary>
public readonly record struct SimulationPhase(
    int DurationMilliseconds, double NativeFps, double OutputFps,
    int DeliveryDelayMilliseconds, UserIntent Intent = UserIntent.Running);

public sealed record PolicySample(long Milliseconds, PolicyReason Reason, PolicyMode Mode,
    double? ConfirmedNativeFps, double? ProvisionalNativeFps, double? RequestedOutputFps,
    bool ProvisionalProtective, TelemetrySnapshot Snapshot);

/// <summary>
/// Single-threaded model of the real collector and policy sample loop: raw present
/// events are queued, delivered after a configured delay, drained into the confirmed
/// aggregator at a frozen endpoint, published at 100 ms (confirmed) / 25 ms
/// (provisional), and evaluated by the pure policy every 25 ms.
///
/// This is a deterministic simulation. It does not model Windows ETW scheduling,
/// GPU presentation, callback thread priority, input latency or native actuation.
/// </summary>
public sealed class DeliverySimulation
{
    private readonly Queue<(long Timestamp, long Arrival, PresentStream Stream)> _pending = new();
    private readonly long _generation;

    public SimulationClock Clock { get; } = new();
    public DeliveryMeasurements Flow { get; }
    public TargetIdentity Target { get; }
    public TelemetryOptions Telemetry { get; }
    public DeliveryOptions Delivery { get; }

    public DeliverySimulation(TelemetryOptions telemetry, DeliveryOptions delivery, long generation = 1)
    {
        _generation = generation;
        Telemetry = telemetry;
        Delivery = delivery;
        delivery.Validate(telemetry);
        Flow = new DeliveryMeasurements(Clock, telemetry, delivery);
        Target = new(generation, generation, new(10, 100), new(20, 200));
        Clock.Now = 0;
        Flow.Begin(Target);
        Flow.LossChecked(Clock.Now);
    }

    public IReadOnlyList<PolicySample> Run(PolicySettings settings, IReadOnlyList<SimulationPhase> phases,
        int tickMilliseconds = 5, int evaluationMilliseconds = 25, int lossCheckMilliseconds = 20)
    {
        settings.Validate();
        if (tickMilliseconds <= 0 || evaluationMilliseconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(tickMilliseconds));
        var samples = new List<PolicySample>();
        var state = new PolicyState();
        long elapsed = 0;
        foreach (var phase in phases)
        {
            double nativeNext = elapsed, outputNext = elapsed;
            long end = elapsed + phase.DurationMilliseconds;
            while (elapsed < end)
            {
                elapsed += tickMilliseconds;
                Clock.Now = elapsed * 1000L;
                // Accumulate from the scheduled time so the tick quantisation does not
                // silently lower the simulated rate; never emit twice in one tick
                // because equal event-time keys are ambiguous to the collector.
                if (phase.NativeFps > 0 && elapsed >= nativeNext)
                {
                    Present(PresentStream.Native, phase.DeliveryDelayMilliseconds);
                    nativeNext += 1000.0 / phase.NativeFps;
                    if (nativeNext <= elapsed) nativeNext = elapsed + 1000.0 / phase.NativeFps;
                }
                if (phase.OutputFps > 0 && elapsed >= outputNext)
                {
                    Present(PresentStream.Output, phase.DeliveryDelayMilliseconds);
                    outputNext += 1000.0 / phase.OutputFps;
                    if (outputNext <= elapsed) outputNext = elapsed + 1000.0 / phase.OutputFps;
                }
                DeliverDue();
                if (lossCheckMilliseconds > 0 && elapsed % lossCheckMilliseconds == 0) Flow.LossChecked(Clock.Now);
                if (elapsed % 100 == 0) Flow.Publish(confirmed: true);
                else if (elapsed % 25 == 0) Flow.Publish(confirmed: false);
                if (elapsed % evaluationMilliseconds == 0)
                {
                    var decision = ResponsivenessPolicy.Evaluate(settings, state, Flow.Latest, Clock, phase.Intent, Target);
                    state = decision.State;
                    var snapshot = Flow.Latest;
                    samples.Add(new PolicySample(elapsed, decision.Reason, state.Mode,
                        snapshot.Short.Native.PresentsPerSecond, decision.Measurement.ProvisionalNativeFps,
                        decision.RequestedOutputFps, decision.Measurement.ProvisionalProtective, snapshot));
                }
            }
        }
        return samples;
    }

    /// <summary>Delivers one present now; the callback arrives after the delay.</summary>
    public void Present(PresentStream stream, int delayMilliseconds) =>
        _pending.Enqueue((Clock.Now, Clock.Now + delayMilliseconds * 1000L, stream));

    public void DeliverDue()
    {
        while (_pending.TryPeek(out var e) && e.Arrival <= Clock.Now)
        {
            _pending.Dequeue();
            Flow.Add(new PresentEvent(_generation, e.Stream, e.Timestamp, e.Arrival));
        }
    }

    public static PolicySample? First(IEnumerable<PolicySample> samples, Func<PolicySample, bool> predicate) =>
        samples.FirstOrDefault(predicate);
}
