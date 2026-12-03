using OpenLs.Policy;
using OpenLs.Telemetry;
using OpenLs.Validation;

// Reproducible deterministic timing simulation for the INT-002 protective contract.
// It drives the real single-writer collector and the pure policy with a simulated
// event-delivery delay. It is NOT Windows ETW, GPU, scheduling or input-latency
// evidence, and none of these numbers is a production budget.

const int DropAt = 3000, RestoreAt = 5000, EndAt = 9000;
const double DropFps = 20, BaseFps = 60;

var phases = new[]
{
    new SimulationPhase(DropAt, BaseFps, BaseFps, 0),
    new SimulationPhase(RestoreAt - DropAt, DropFps, DropFps, 0),
    new SimulationPhase(EndAt - RestoreAt, BaseFps, BaseFps, 0)
};

Console.WriteLine("Deterministic policy/collector timing simulation (managed, simulated time).");
Console.WriteLine($"Profile: {BaseFps} native FPS -> {DropFps} at {DropAt} ms -> {BaseFps} at {RestoreAt} ms.");
Console.WriteLine("Model: 5 ms ticks, 25 ms provisional publication, 100 ms confirmed publication,");
Console.WriteLine("0.25 s windows, 20 ms explicit flush, 0.3 s recovery persistence, immediate flush.");
Console.WriteLine("Simulation only: these are not Windows runtime measurements or budgets.");
Console.WriteLine();
Console.WriteLine("holdback  delivery  provisional  protection  recovery  note");
Console.WriteLine("   (ms)      (ms)     protected      (ms)       (ms)");

foreach (int holdback in new[] { 0, 1250 })
{
    foreach (int delay in new[] { 0, 20, 50, 100, 250 })
    {
        // Delivery delay is applied to the queued phase instances below; rebuild the
        // phase list so the configured delay reaches every segment.
        var delayed = phases.Select(p => p with { DeliveryDelayMilliseconds = delay }).ToArray();
        var measurement = new TelemetryOptions(ShortSeconds: .25, MediumSeconds: .5, LongSeconds: 1,
            SnapshotSeconds: .1, StaleSeconds: 2, MeasurementDelaySeconds: holdback / 1000.0);
        var delivery = new DeliveryOptions(MaximumDeliverySeconds: .1);
        // R-4: the confirmed budget must cover the structural holdback plus one cadence.
        var settings = new PolicySettings(measurement, Math.Max(.5, holdback / 1000.0 + .1), .1,
            RecoverySeconds: .3, MinimumDwellSeconds: 0, MaximumRecoveryGapSeconds: .2);
        var simulation = new DeliverySimulation(measurement, delivery);
        var samples = simulation.Run(settings, delayed);

        var protection = samples.FirstOrDefault(s =>
            s.Milliseconds > DropAt && s.Reason == PolicyReason.ProvisionalProtection);
        var confirmedProtection = samples.FirstOrDefault(s =>
            s.Milliseconds > DropAt && s.Reason == PolicyReason.BelowNativeFloor);
        var unavailable = samples.Any(s => s.Milliseconds > DropAt && s.Reason == PolicyReason.TelemetryUnavailable);
        var recovery = samples.FirstOrDefault(s => s.Milliseconds > RestoreAt && s.Mode == PolicyMode.Generating);
        var generatedBeforeDrop = samples.Any(s => s.Milliseconds < DropAt && s.Mode == PolicyMode.Generating);
        var provisionalEver = samples.Any(s => s.ProvisionalNativeFps is not null);
        string note =
            unavailable && !generatedBeforeDrop ? "failed closed (no valid measurement)"
            : protection is not null ? "provisional protection"
            : confirmedProtection is not null ? "confirmed-only protection"
            : unavailable ? "failed closed after protection"
            : generatedBeforeDrop ? "no protective decision"
            : "never eligible";
        string protectionText = protection is not null ? (protection.Milliseconds - DropAt).ToString()
            : confirmedProtection is not null ? $"{(confirmedProtection.Milliseconds - DropAt)} (conf)"
            : "none";
        string recoveryText = recovery is not null ? (recovery.Milliseconds - RestoreAt).ToString() : "none";
        Console.WriteLine($"{holdback,8}  {delay,8}  {(provisionalEver ? "yes" : "no"),11}  {protectionText,10}  {recoveryText,8}  {note}");
    }
}

Console.WriteLine();
Console.WriteLine("Automatic-only diagnostic condition (--flush-ms 0, documented Windows comparison):");
Console.WriteLine("the provisional view is explicitly unavailable; only confirmed evidence decides.");
Console.WriteLine("holdback  delivery  provisional  protection  recovery  note");
Console.WriteLine("   (ms)      (ms)     protected      (ms)       (ms)");
foreach (int holdback in new[] { 0, 1250 })
{
    foreach (int delay in new[] { 0, 100 })
    {
        var delayed = phases.Select(p => p with { DeliveryDelayMilliseconds = delay }).ToArray();
        var measurement = new TelemetryOptions(ShortSeconds: .25, MediumSeconds: .5, LongSeconds: 1,
            SnapshotSeconds: .1, StaleSeconds: 2, MeasurementDelaySeconds: holdback / 1000.0);
        var settings = new PolicySettings(measurement, Math.Max(.5, holdback / 1000.0 + .1), .1,
            RecoverySeconds: .3, MinimumDwellSeconds: 0, MaximumRecoveryGapSeconds: .2);
        var simulation = new DeliverySimulation(measurement, new DeliveryOptions(ExplicitFlushMilliseconds: 0));
        var samples = simulation.Run(settings, delayed);
        var provisional = samples.FirstOrDefault(s => s.Reason == PolicyReason.ProvisionalProtection);
        var confirmed = samples.FirstOrDefault(s => s.Milliseconds > DropAt && s.Reason == PolicyReason.BelowNativeFloor);
        var recovery = samples.FirstOrDefault(s => s.Milliseconds > RestoreAt && s.Mode == PolicyMode.Generating);
        string protectionText = provisional is null && confirmed is null ? "none"
            : confirmed is not null ? $"{(confirmed.Milliseconds - DropAt)} (conf)" : "provisional";
        string recoveryText = recovery is not null ? (recovery.Milliseconds - RestoreAt).ToString() : "none";
        Console.WriteLine($"{holdback,8}  {delay,8}  {(provisional is null ? "no" : "unexpected"),11}  {protectionText,10}  {recoveryText,8}  confirmed-only");
    }
}
Console.WriteLine();
Console.WriteLine("Reading: a delivery delay beyond the 100 ms provisional tolerance suppresses the");
Console.WriteLine("provisional view (no fast protection), while a delay beyond the confirmed holdback");
Console.WriteLine("fails closed instead of reporting low FPS. Recovery always includes the confirmed");
Console.WriteLine("holdback because post-protection confirmed evidence is required (D-036).");
