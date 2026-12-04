using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using OpenLs.Controller;
using OpenLs.Policy;
using OpenLs.Telemetry;

// Deterministic fake-engine checks for the portable Phase 4 S1 controller.
// No Windows, no native DLL, no threads required (T-19 uses a bounded stopwatch).

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}
void Near(double actual, double expected, string message, double epsilon = 1e-4)
{
    Check(Math.Abs(actual - expected) <= epsilon, $"{message}: expected {expected}, got {actual}");
}
void ThrowsProfile(Action action, string message)
{
    try { action(); }
    catch (ArgumentException) { passed++; return; }
    throw new Exception(message);
}
void ThrowsController(Action action, string message)
{
    try { action(); }
    catch (ArgumentException) { passed++; return; }
    throw new Exception(message);
}

const long Freq = 1_000_000;
const string EngineHash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
const string ApplyInactive = "apply.inactive-profile";
const string ApplyLive = "apply.live-active";
const string FgDisableOp = "fg.disable";
const string CapturePreserved = "capture.preserved-on-fg-change";
const string Fractional = "fg.multiplier.fractional";

var clock = new FakeClock();
var target = new TargetIdentity(1, 0x1A2B, new(10, 100), new(20, 200));

var telemetryOptions = new TelemetryOptions(.25, .5, 1, .1, 2);
var settings = new PolicySettings(telemetryOptions, .2, .075, RecoverySeconds: .3,
    MinimumDwellSeconds: 0, MaximumRecoveryGapSeconds: .2);
var instant = settings with { RecoverySeconds = 0 };
ProfileSnapshot WithUserFields(ProfileSnapshot source, bool hdr, int captureApi) =>
    source with { Hdr = hdr, CaptureApi = captureApi };
PolicySettings WithProvisionalBudget(PolicySettings source, double budget) =>
    source with { MaximumProvisionalAgeSeconds = budget };

ProfileSnapshot BaseProfile() => new()
{
    ScalingMode = 0, ScalingFitMode = 1, ScaleFactor = 1.5f, ResizeBeforeScaling = false,
    ScalingType = 0, FsrType = 0, Ls1Type = 0, Lsfg2Mode = 0, Lsfg3Mode = 1,
    Lsfg3Multiplier = 2f, Lsfg3Target = 144f, LsfgFlowScale = 50, LsfgSize = 0,
    Anime4kType = 0, Sharpness = 4, Ls1Sharpness = 1, Vrs = false, FrameGeneration = 1,
    ClipCursor = true, AdjustCursorSpeed = false, HideCursor = false, ScaleCursor = false,
    SyncMode = 1, MaxFrameLatency = 3, Gsync = true, Hdr = false, DrawFps = true,
    CaptureApi = 1, QueueTarget = 1, GpuId = 0, DisplayId = 0,
    CropLeft = 0, CropTop = 0, CropRight = 0, CropBottom = 0, MultiDisplayMode = false
};

TelemetrySnapshot Snapshot(double rate, double end = 10, double delay = 0, TargetIdentity? identity = null)
{
    identity ??= target;
    var stream = new StreamMeasurement(rate, (int)(rate * .25), .25, 1, delay + .01,
        rate == 0 ? MeasurementValidity.ZeroActivity : MeasurementValidity.Valid,
        Attribution.ProcessAggregate, null);
    var shortWindow = new WindowMeasurement(.25, stream, stream, rate > 0 ? 1 : null);
    return new((long)((end + delay) * clock.Frequency), (long)(end * clock.Frequency), clock.Frequency,
        identity, TelemetryHealth.Running, shortWindow,
        shortWindow with { Seconds = .5, Native = stream with { CoverageSeconds = .5 } },
        shortWindow with { Seconds = 1, Native = stream with { CoverageSeconds = 1 } }, 0, 0, 0, 100);
}

TelemetrySnapshot WithFast(TelemetrySnapshot snapshot, double? rate,
    ProvisionalStatus status = ProvisionalStatus.Available, double publicationAge = 0, double lossAge = .01)
{
    long timestamp = snapshot.Timestamp - (long)(publicationAge * clock.Frequency);
    var stream = new ProvisionalStream(rate, rate is null ? 0 : (int)(rate.Value * .25),
        Attribution.ProcessAggregate, .01, status);
    return snapshot with
    {
        Provisional = new(timestamp, timestamp, .25,
            rate is null ? MeasurementConfidence.Unavailable : MeasurementConfidence.Provisional,
            stream, stream with { PresentsPerSecond = null, Status = ProvisionalStatus.Unsupported },
            .01, lossAge, 0, 0, 0, 0)
    };
}

string manifestDirectory = Path.Combine(AppContext.BaseDirectory, "manifests");
Directory.CreateDirectory(manifestDirectory);

string WriteManifest(string name, object body)
{
    string path = Path.Combine(manifestDirectory, name + ".json");
    File.WriteAllText(path, JsonSerializer.Serialize(body));
    return path;
}

CapabilityGate Gate(string name, params string[] supported)
{
    var operations = supported.ToDictionary(operation => operation, _ => "supported");
    string path = WriteManifest(name, new
    {
        schema = 1,
        engine = new { sha256 = EngineHash, fileVersion = "3.2.2.0" },
        captureApi = "wgc",
        recordedUtc = "2026-12-04T00:00:00Z",
        conditions = new { windowsBuild = 26300, gpu = "test", driver = "test", display = "test" },
        operations
    });
    var gate = CapabilityGate.Load(path, EngineHash, "3.2.2.0", "wgc", out string? error);
    Check(error is null, "standard manifest failed to load: " + error);
    return gate;
}

FrameGenController NewController(CapabilityGate gate, ProfileSnapshot? baseProfile = null,
    PolicySettings? options = null, ControllerOptions? controllerOptions = null,
    FakeDispatcher? dispatcher = null, FakeActuator? actuator = null)
{
    dispatcher ??= new FakeDispatcher();
    actuator ??= new FakeActuator();
    return new FrameGenController(options ?? instant, gate, baseProfile ?? BaseProfile(), epoch: 1, target,
        actuator, dispatcher, clock, controllerOptions);
}

ControllerTick TickWith(FrameGenController controller, TelemetrySnapshot snapshot, UserIntent intent = UserIntent.Running,
    TargetIdentity? expected = null, NativeObservation? observation = null, bool coreReady = true, long readDelayMs = 0)
{
    clock.Now = snapshot.Timestamp + readDelayMs * (Freq / 1000);
    return controller.Tick(snapshot, clock, intent, expected ?? target, observation, coreReady);
}

NativeObservation Observation(long sequence, int status = 2, int error = 0, long? window = null,
    int? pid = null, long? at = null) =>
    new(status, window ?? target.Window, pid ?? target.Native.Pid, error, at ?? clock.Now, sequence);

// ---------------------------------------------------------------------------
// T-00: the portable controller cannot start, stop or restart capture.
// ---------------------------------------------------------------------------
var forbiddenNames = new[] { "Activate", "Deactivate", "Restart", "Start", "Stop", "UnInit", "Uninit", "Kill" };
var publicMethods = typeof(FrameGenController)
    .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
    .Select(method => method.Name).ToArray();
var publicProperties = typeof(FrameGenController)
    .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
    .Select(property => property.Name).ToArray();
Check(!publicMethods.Concat(publicProperties)
    .Any(name => forbiddenNames.Any(forbidden => name.Equals(forbidden, StringComparison.OrdinalIgnoreCase))),
    "controller exposes a capture lifecycle member: " + string.Join(",", publicMethods));
Check(!typeof(IActuator).Assembly.GetTypes()
        .Where(type => type == typeof(IActuator) || type == typeof(ISerializedDispatcher))
        .SelectMany(type => type.GetMethods())
        .Any(method => forbiddenNames.Any(forbidden =>
            method.Name.Equals(forbidden, StringComparison.OrdinalIgnoreCase))),
    "actuation/dispatch contract exposes a capture lifecycle member");
passed++;

// ---------------------------------------------------------------------------
// T-15: complete snapshot validation and capability-scoped fractional values.
// ---------------------------------------------------------------------------
var baseline = BaseProfile();
baseline.Validate();
passed++;
foreach (var (mutated, label) in new (ProfileSnapshot, string)[]
{
    (baseline with { ScaleFactor = float.NaN }, "ScaleFactor NaN"),
    (baseline with { ScaleFactor = float.PositiveInfinity }, "ScaleFactor infinity"),
    (baseline with { Lsfg3Multiplier = float.NaN }, "multiplier NaN"),
    (baseline with { Lsfg3Multiplier = .5f }, "multiplier below 1"),
    (baseline with { Lsfg3Multiplier = 11f }, "multiplier above 10"),
    (baseline with { Lsfg3Target = 0f }, "target zero"),
    (baseline with { Lsfg3Target = 1001f }, "target above 1000"),
    (baseline with { Lsfg3Target = float.PositiveInfinity }, "target infinity"),
    (baseline with { ScalingType = 11 }, "scaling type enum"),
    (baseline with { FrameGeneration = 6 }, "frame generation enum"),
    (baseline with { CaptureApi = 3 }, "capture api enum"),
    (baseline with { CropLeft = -1 }, "negative crop"),
    (baseline with { MaxFrameLatency = -1 }, "negative latency"),
    (baseline with { SetupPhase = 1 }, "non-zero setup phase")
})
    ThrowsProfile(() => mutated.Validate(), "invalid snapshot accepted: " + label);

Check(baseline.ToNativeArguments().FgMode == 1, "adaptive derivation");
Check((baseline with { FrameGeneration = 2, Lsfg2Mode = 2 }).ToNativeArguments().FgMode == 2,
    "LSFG2 mode derivation");
Check((baseline with { ScalingType = 6, Anime4kType = 3 }).ToNativeArguments().Subtype == 3,
    "anime4k subtype derivation");
Check((baseline with { ScalingType = 2, FsrType = 1 }).ToNativeArguments().Subtype == 1,
    "fsr subtype derivation");
Check((baseline with { ScalingType = 1, Ls1Sharpness = 2 }).ToNativeArguments().Sharpness == 2,
    "ls1 sharpness derivation");
Check((baseline with { ScalingType = 0, Sharpness = 7 }).ToNativeArguments().Sharpness == 7,
    "default sharpness derivation");

var fractional = baseline with { Lsfg3Multiplier = 1.5f };
Check(fractional.RequiresFractionalMultiplier, "fractional multiplier not detected");
Check(!fractional.ValidateCapability(CapabilityGate.Empty).Ok,
    "fractional multiplier actuatable without capability");
Check(fractional.ValidateCapability(Gate("fractional", Fractional)).Ok,
    "fractional multiplier blocked with capability");
Check(!(baseline with { Lsfg3Multiplier = 1f }).ValidateCapability(CapabilityGate.Empty).Ok,
    "multiplier one treated as generating");
ThrowsController(() => NewController(CapabilityGate.Empty,
    options: settings with { MaximumMeasurementAgeSeconds = 0 }),
    "controller accepted invalid policy settings");
ThrowsController(() => NewController(CapabilityGate.Empty,
    controllerOptions: new ControllerOptions(DeliveryToleranceSeconds: 0)),
    "controller accepted invalid delivery tolerance");

// ---------------------------------------------------------------------------
// T-13 / T-14: capability manifest is fail-closed and engine-scoped.
// ---------------------------------------------------------------------------
var missingGate = CapabilityGate.Load(Path.Combine(manifestDirectory, "absent.json"),
    EngineHash, "3.2.2.0", "wgc", out string? missingError);
Check(missingError == "manifest-missing" && missingGate.Verdict(ApplyInactive) == CapabilityVerdict.Unknown,
    "missing manifest did not fail closed");

string malformedPath = Path.Combine(manifestDirectory, "malformed.json");
File.WriteAllText(malformedPath, "{ not json");
var malformedGate = CapabilityGate.Load(malformedPath, EngineHash, "3.2.2.0", "wgc", out string? malformedError);
Check(malformedError == "manifest-malformed" && malformedGate.Verdict(ApplyInactive) == CapabilityVerdict.Unknown,
    "malformed manifest did not fail closed");

string schemaPath = WriteManifest("schema2", new
{
    schema = 2, engine = new { sha256 = EngineHash }, captureApi = "wgc",
    operations = new Dictionary<string, string> { [ApplyInactive] = "supported" }
});
var schemaGate = CapabilityGate.Load(schemaPath, EngineHash, "3.2.2.0", "wgc", out string? schemaError);
Check(schemaError == "manifest-schema-unsupported" && schemaGate.Verdict(ApplyInactive) == CapabilityVerdict.Unknown,
    "unknown schema did not fail closed");

Check(CapabilityGate.Load(WriteManifest("hash", new
{
    schema = 1, engine = new { sha256 = "deadbeef" }, captureApi = "wgc",
    operations = new Dictionary<string, string> { [ApplyInactive] = "supported" }
}), EngineHash, "3.2.2.0", "wgc", out string? shortHashError).Verdict(ApplyInactive) == CapabilityVerdict.Unknown &&
    shortHashError == "manifest-engine-hash-invalid", "invalid hash did not fail closed");

string mismatchPath = WriteManifest("hash-mismatch", new
{
    schema = 1, engine = new { sha256 = new string('b', 64) }, captureApi = "wgc",
    operations = new Dictionary<string, string> { [ApplyInactive] = "supported" }
});
var mismatchGate = CapabilityGate.Load(mismatchPath, EngineHash, "3.2.2.0", "wgc", out string? mismatchError);
Check(mismatchError == "engine-hash-mismatch" && mismatchGate.Verdict(ApplyInactive) == CapabilityVerdict.Unknown,
    "engine hash mismatch did not close the gate wholesale");

string versionPath = WriteManifest("version-mismatch", new
{
    schema = 1, engine = new { sha256 = EngineHash, fileVersion = "0.0.0.1" }, captureApi = "wgc",
    operations = new Dictionary<string, string> { [ApplyInactive] = "supported" }
});
Check(CapabilityGate.Load(versionPath, EngineHash, "3.2.2.0", "wgc", out string? versionError)
        .Verdict(ApplyInactive) == CapabilityVerdict.Unknown && versionError == "engine-version-mismatch",
    "engine version mismatch did not close the gate");

string apiPath = WriteManifest("api-mismatch", new
{
    schema = 1, engine = new { sha256 = EngineHash }, captureApi = "dxgi",
    operations = new Dictionary<string, string> { [ApplyInactive] = "supported" }
});
Check(CapabilityGate.Load(apiPath, EngineHash, "3.2.2.0", "wgc", out string? apiError)
        .Verdict(ApplyInactive) == CapabilityVerdict.Unknown && apiError == "capture-api-mismatch",
    "capture api mismatch did not close the gate");

Check(CapabilityGate.Load(mismatchPath, null, "3.2.2.0", "wgc", out string? noHashError)
        .Verdict(ApplyInactive) == CapabilityVerdict.Unknown && noHashError == "loaded-engine-hash-unavailable",
    "missing loaded engine hash did not fail closed");

string valuesPath = WriteManifest("values", new
{
    schema = 1, engine = new { sha256 = EngineHash.ToUpperInvariant() }, captureApi = "WGC",
    operations = new Dictionary<string, string>
    {
        [ApplyInactive] = "supported",
        [ApplyLive] = "unsupported",
        [FgDisableOp] = "SUPPORTED",
        [Fractional] = "yes"
    }
});
var valuesGate = CapabilityGate.Load(valuesPath, EngineHash, "3.2.2.0", "wgc", out string? valuesError);
Check(valuesError is null && valuesGate.Verdict(ApplyInactive) == CapabilityVerdict.Supported,
    "supported operation rejected / case-insensitive hash");
Check(valuesGate.Verdict(ApplyLive) == CapabilityVerdict.Unsupported, "unsupported operation not recorded");
Check(valuesGate.Verdict(FgDisableOp) == CapabilityVerdict.Unknown, "unexpected verdict string accepted");
Check(valuesGate.Verdict(Fractional) == CapabilityVerdict.Unknown, "invalid verdict string accepted");
Check(valuesGate.Verdict("unknown.operation") == CapabilityVerdict.Unknown, "missing operation was not unknown");

// ---------------------------------------------------------------------------
// T-01: one command for the first suitable confirmed sample; repeats are no-ops.
// ---------------------------------------------------------------------------
{
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t01", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    var first = TickWith(controller, Snapshot(60, 10));
    Check(first.Decision!.Reason == PolicyReason.Generating, "T-01 policy did not generate");
    Check(first.Command is not null && first.Command.Operation == CapabilityOperation.ApplyInactiveProfile,
        "T-01 no pre-activation command");
    Check(first.Command!.Profile.Lsfg3Multiplier == 2f && first.Command.Profile.FrameGeneration == 1,
        "T-01 mapped profile incorrect");
    Check(dispatcher.Queue.Count == 1, "T-01 command not posted");

    var repeatedWhilePending = TickWith(controller, Snapshot(60, 10.05, .01));
    Check(repeatedWhilePending.Command is null, "T-01 duplicate command posted while pending");

    dispatcher.Drain();
    Check(actuator.Calls.Count == 1, "T-01 actuation count");

    var repeatedAfterApply = TickWith(controller, Snapshot(60, 10.1, .02));
    Check(repeatedAfterApply.Command is null && repeatedAfterApply.Reason == "already-applied",
        "T-01 duplicate command after apply: " + repeatedAfterApply.Reason);
    Check(controller.Evidence == ActuationEvidence.Submitted, "T-01 evidence after submit");
    dispatcher.Drain();
    Check(actuator.Calls.Count == 1 && controller.PostedCount == 1, "T-01 repeated actuation");
}

// ---------------------------------------------------------------------------
// T-02: a changed desired profile replaces the pending one (no stale queue).
// ---------------------------------------------------------------------------
void RunT02() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t02", ApplyInactive, Fractional), dispatcher: dispatcher, actuator: actuator);
    var first = TickWith(controller, Snapshot(100, 10));
    Check(first.Command is not null, "T-02 first command missing");
    Near(first.Command!.Profile.Lsfg3Multiplier, 1.44, "T-02 first multiplier");
    var second = TickWith(controller, Snapshot(120, 10.02, .01));
    Check(second.Command is not null, "T-02 replacement command missing");
    Near(second.Command!.Profile.Lsfg3Multiplier, 1.2, "T-02 replacement multiplier");
    Check(dispatcher.Queue.Count == 2, "T-02 both intents queued for the fake engine");
    dispatcher.Drain();
    Check(actuator.Calls.Count == 1, "T-02 stale intent reached the actuator");
    Near(actuator.Calls[0].Lsfg3Multiplier, 1.2, "T-02 applied profile was not the newest");
    Check(controller.AbortedCount == 1 && controller.SubmittedCount == 1, "T-02 coalescing counters");
}
RunT02();

// ---------------------------------------------------------------------------
// T-03: manual stop invalidates a queued command before the actuator is called.
// ---------------------------------------------------------------------------
void RunT03() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t03", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-03 command missing");
    controller.InvalidateForUserStop();
    dispatcher.Drain();
    Check(actuator.Calls.Count == 0, "T-03 manual stop did not cancel the queued command");
    Check(controller.AbortedCount == 1, "T-03 abort not recorded");
    Check(controller.Evidence != ActuationEvidence.ObservedActive, "T-03 aborted command reported engaged");
    var afterStop = TickWith(controller, Snapshot(60, 10.05, .01), intent: UserIntent.Stopped);
    Check(afterStop.Command is null && afterStop.Reason == "user-stopped", "T-03 command after stop");
    Check(controller.DesiredMode == PolicyMode.Stopped, "T-03 manual stop did not reach policy state");
}
RunT03();

// ---------------------------------------------------------------------------
// T-04: stop between submit and confirmation aborts; no reactivation, no engagement.
// ---------------------------------------------------------------------------
void RunT04() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t04", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    actuator.OnSubmit = _ => controller.InvalidateForUserStop();
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-04 command missing");
    dispatcher.Drain();
    Check(actuator.Calls.Count == 1, "T-04 actuator not called");
    Check(controller.AbortedPartialCount == 1, "T-04 mid-call invalidation not AbortedPartial");
    Check(controller.Evidence != ActuationEvidence.ObservedActive, "T-04 reported engagement after abort");
    var after = TickWith(controller, Snapshot(60, 10.05, .01), observation: Observation(1));
    Check(after.Command is null, "T-04 automatic reactivation after stop");
    Check(controller.PostedCount == 1, "T-04 new work posted after stop");
}
RunT04();

// ---------------------------------------------------------------------------
// T-05: target generation / process identity change invalidates queued work.
// ---------------------------------------------------------------------------
void RunT05() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t05", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-05 command missing");
    var replacement = new TargetIdentity(2, target.Window, new(11, 111), target.Output);
    controller.InvalidateForTargetChange(replacement);
    dispatcher.Drain();
    Check(actuator.Calls.Count == 0, "T-05 stale-target command applied");

    // Same HWND, new owning PID (F-7): the identity must include the process.
    var reusedWindow = new TargetIdentity(3, target.Window, new(12, 121), target.Output);
    Check(TickWith(controller, Snapshot(60, 10.05, .01, reusedWindow), expected: reusedWindow).Command is not null,
        "T-05 post-change command missing");
    controller.InvalidateForTargetChange(new TargetIdentity(4, target.Window, new(13, 131), target.Output));
    dispatcher.Drain();
    Check(actuator.Calls.Count == 0, "T-05 reused-HWND/new-PID command applied");
    Check(controller.AbortedCount == 2, "T-05 aborts not recorded");
}
RunT05();

// ---------------------------------------------------------------------------
// T-06: shutdown closes the gate, aborts queued work and posts UnInit last.
// ---------------------------------------------------------------------------
void RunT06() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var log = new List<string>();
    actuator.OnSubmit = profile => log.Add("submit:" + profile.Lsfg3Multiplier.ToString("0.##"));
    var controller = NewController(Gate("t06", ApplyInactive, Fractional), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-06 first command missing");
    dispatcher.Drain();
    Check(log.Count == 1, "T-06 first submission missing");

    Check(TickWith(controller, Snapshot(120, 10.02, .01)).Command is not null, "T-06 second command missing");
    var shutdown = controller.EnqueueShutdown(() => log.Add("uninit"));
    Check(shutdown.GateClosed && shutdown.UninitEnqueued, "T-06 shutdown sequence not returned");
    Check(controller.GateClosed, "T-06 gate not closed");
    var afterShutdown = TickWith(controller, Snapshot(120, 10.04, .02));
    Check(afterShutdown.TickState == ControllerTickState.GateClosed, "T-06 tick accepted after shutdown");

    // The gate check is separate from the epoch check: even a token carrying the
    // closed epoch must be rejected (defence in depth for a concurrent post).
    var registry = new ActuationRegistry(1, target);
    Check(registry.TryBeginDispatch(registry.Epoch, BaseProfile(), out var registryToken),
        "T-06 registry claim refused in an open session");
    registry.CloseGate();
    Check(!registry.IsCurrent(registryToken with { Epoch = registry.Epoch }),
        "T-06 closed gate accepted a current-epoch token");
    Check(!registry.IsCurrent(registryToken), "T-06 closed gate accepted its old token");

    // The gate is final for the process run: even a late manual start (which re-opens the
    // session) must not make a token current again. Gate-open is therefore its own check,
    // not implied by the session flag.
    registry.StartSession(target);
    Check(!registry.IsCurrent(registryToken with { Epoch = registry.Epoch }),
        "T-06 closed gate was revived by a late session start");
    Check(!registry.TryBeginDispatch(registry.Epoch, BaseProfile(), out _),
        "T-06 closed gate accepted a late dispatch claim");

    // Profile identity is bound into the token even though the immutable snapshot makes
    // a mismatch unreachable through the public path today (defence in depth).
    Check(registryToken.ProfileDigest == BaseProfile().Digest(), "T-06 profile digest not bound");
    Check(registryToken.ProfileDigest != WithUserFields(BaseProfile(), hdr: true, captureApi: 0).Digest(),
        "T-06 profile digest ignored a field change");
    dispatcher.Drain();
    Check(log.SequenceEqual(new[] { "submit:2", "uninit" }), "T-06 ordering: " + string.Join(",", log));
    Check(actuator.Calls.Count == 1 && controller.AbortedCount == 1, "T-06 queued work escaped the gate");
    Check(controller.SubmittedCount == shutdown.SubmittedBeforeClose, "T-06 submission after close");

    // Host-shaped split shutdown: the gate closes before telemetry/hotkey disposal and
    // the final native call is posted later. Nothing may be enqueued in between.
    var splitDispatcher = new FakeDispatcher();
    var splitActuator = new FakeActuator();
    var splitLog = new List<string>();
    splitActuator.OnSubmit = _ => splitLog.Add("submit");
    var splitController = NewController(Gate("t06b", ApplyInactive), dispatcher: splitDispatcher, actuator: splitActuator);
    Check(TickWith(splitController, Snapshot(60, 10)).Command is not null, "T-06 split command missing");
    splitController.CloseGate();
    var between = TickWith(splitController, Snapshot(60, 10.05, .01));
    Check(between.TickState == ControllerTickState.GateClosed, "T-06 split tick accepted after close");
    splitController.PostFinal(() => splitLog.Add("uninit"));
    splitDispatcher.Drain();
    Check(splitLog.SequenceEqual(new[] { "uninit" }), "T-06 split ordering: " + string.Join(",", splitLog));
}
RunT06();

// ---------------------------------------------------------------------------
// T-07: overlapping evaluation is skipped; only one tick owner at a time.
// ---------------------------------------------------------------------------
void RunT07() {
    var controller = NewController(Gate("t07", ApplyInactive));
    Check(controller.TryEnterEvaluation(), "T-07 guard not acquired");
    var skipped = TickWith(controller, Snapshot(60, 10));
    Check(skipped.TickState == ControllerTickState.SkippedInFlight && skipped.Command is null,
        "T-07 overlapping tick was not skipped");
    controller.ExitEvaluation();
    var evaluated = TickWith(controller, Snapshot(60, 10));
    Check(evaluated.TickState == ControllerTickState.Evaluated && evaluated.Command is not null,
        "T-07 evaluation blocked after release");
}
RunT07();

// ---------------------------------------------------------------------------
// T-08: core-not-ready, gate-closed and capability-unknown never submit.
// ---------------------------------------------------------------------------
void RunT08() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t08", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    var notReady = TickWith(controller, Snapshot(60, 10), coreReady: false);
    Check(notReady.Command is null, "T-08 command with core not ready");

    var unknownGateController = NewController(CapabilityGate.Empty);
    var unknown = TickWith(unknownGateController, Snapshot(60, 10));
    Check(unknown.Command is null && unknown.Reason == "blocked:apply.inactive-profile:Unknown",
        "T-08 unknown capability submitted: " + unknown.Reason);

    var liveUnknown = TickWith(controller, Snapshot(60, 10), observation: Observation(1));
    Check(liveUnknown.Command is null && liveUnknown.Reason == "blocked:apply.live-active:Unknown",
        "T-08 unknown live capability submitted: " + liveUnknown.Reason);
    dispatcher.Drain();
    Check(actuator.Calls.Count == 0, "T-08 actuator called");

    controller.EnqueueShutdown(() => { });
    var closed = TickWith(controller, Snapshot(60, 10));
    Check(closed.TickState == ControllerTickState.GateClosed && closed.Command is null,
        "T-08 gate-closed tick accepted");
}
RunT08();

// ---------------------------------------------------------------------------
// T-09: failed apply and missing observation fail closed with no retry.
// ---------------------------------------------------------------------------
void RunT09() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator { Throw = true };
    var controller = NewController(Gate("t09a", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-09a command missing");
    dispatcher.Drain();
    Check(controller.FailedCount == 1, "T-09a throw not recorded");
    var afterFailure = TickWith(controller, Snapshot(60, 10.05, .01));
    Check(afterFailure.Command is null && afterFailure.Reason == "actuation-failed",
        "T-09a retried after failure: " + afterFailure.Reason);
    Check(controller.Evidence == ActuationEvidence.Failed, "T-09a failure not surfaced");
    Check(controller.PostedCount == 1, "T-09a retry posted");

    var dispatcher2 = new FakeDispatcher();
    var actuator2 = new FakeActuator();
    var controller2 = NewController(Gate("t09b", ApplyInactive, Fractional), dispatcher: dispatcher2, actuator: actuator2);
    Check(TickWith(controller2, Snapshot(60, 10)).Command is not null, "T-09b command missing");
    dispatcher2.Drain();
    var observed = TickWith(controller2, Snapshot(60, 10.02, .01));
    Check(observed.Command is null, "T-09b duplicate command while awaiting observation");
    Check(controller2.Evidence == ActuationEvidence.Submitted, "T-09b not submitted");
    var timedOut = TickWith(controller2, Snapshot(60, 10.4, .01));
    Check(controller2.Evidence == ActuationEvidence.Unconfirmed, "T-09b missing observation not Unconfirmed");
    Check(timedOut.Command is null, "T-09b retried after unconfirmed adoption: " + timedOut.Reason);
    var escalated = TickWith(controller2, Snapshot(120, 10.45, .01));
    Check(escalated.Command is null && escalated.Reason == "adoption-unconfirmed",
        "T-09b escalated after unconfirmed adoption: " + escalated.Reason);
    Check(actuator2.Calls.Count == 1 && controller2.PostedCount == 1, "T-09b retry reached the actuator");
}
RunT09();

// ---------------------------------------------------------------------------
// T-10: observations for another window/process or with a native error do not count.
// ---------------------------------------------------------------------------
void RunT10() {
    var dispatcher = new FakeDispatcher();
    var controller = NewController(Gate("t10a", ApplyInactive), dispatcher: dispatcher);
    TickWith(controller, Snapshot(60, 10));
    dispatcher.Drain();
    clock.Now += 10_000;
    TickWith(controller, Snapshot(60, 10.02, .01), observation: Observation(1, window: target.Window + 1));
    Check(controller.Evidence == ActuationEvidence.Submitted, "T-10 different HWND credited adoption");
    clock.Now += 10_000;
    TickWith(controller, Snapshot(60, 10.04, .01), observation: Observation(2, pid: target.Native.Pid + 1));
    Check(controller.Evidence == ActuationEvidence.Submitted, "T-10 different PID credited adoption");
    clock.Now += 400_000;
    TickWith(controller, Snapshot(60, 10.4, .01));
    Check(controller.Evidence == ActuationEvidence.Unconfirmed, "T-10 stale observations still counted");

    var dispatcher2 = new FakeDispatcher();
    var controller2 = NewController(Gate("t10b", ApplyInactive), dispatcher: dispatcher2);
    TickWith(controller2, Snapshot(60, 10));
    dispatcher2.Drain();
    clock.Now += 10_000;
    TickWith(controller2, Snapshot(60, 10.02, .01), observation: Observation(3, error: 1));
    Check(controller2.Evidence == ActuationEvidence.Failed, "T-10 native error not recorded as failure");
}
RunT10();

// ---------------------------------------------------------------------------
// T-11: provisional protection produces desired bypass only, never a target.
// ---------------------------------------------------------------------------
void RunT11() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t11", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-11 setup command missing");
    dispatcher.Drain();

    var protective = TickWith(controller, WithFast(Snapshot(60, 10.05), 20));
    Check(protective.Decision!.Reason == PolicyReason.ProvisionalProtection,
        "T-11 not provisional protection: " + protective.Decision.Reason);
    Check(protective.Decision.RequestedOutputFps is null, "T-11 provisional decision requested a target");
    Check(protective.Command is null, "T-11 provisional protection produced a command");
    Check(controller.DesiredMode == PolicyMode.Bypassed, "T-11 provisional protection did not map to bypass");

    var activeProtective = TickWith(controller, WithFast(Snapshot(60, 10.1), 20),
        observation: Observation(1));
    Check(activeProtective.Command is null, "T-11 bypass applied without capability");
    Check(activeProtective.Reason == "blocked:fg.disable:Unknown", "T-11 unexpected reason: " + activeProtective.Reason);
    Check(actuator.Calls.Count == 1, "T-11 extra actuation");
}
RunT11();

// ---------------------------------------------------------------------------
// T-12: generation is emitted only for a confirmed Generating decision.
// ---------------------------------------------------------------------------
void RunT12() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t12", ApplyInactive, Fractional), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-12 setup command missing");
    dispatcher.Drain();

    var protective = TickWith(controller, WithFast(Snapshot(60, 10.05), 20));
    Check(protective.Decision!.Reason == PolicyReason.ProvisionalProtection && protective.Command is null,
        "T-12 protective decision produced generation");

    var pending = TickWith(controller, Snapshot(120, 10.05));
    Check(pending.Decision!.Reason is PolicyReason.RecoveryPending or PolicyReason.ProtectionRecoveryPending,
        "T-12 expected recovery pending, got " + pending.Decision.Reason);
    Check(pending.Command is null, "T-12 generation requested before confirmation");

    var confirmed = TickWith(controller, Snapshot(120, 10.15, .01));
    Check(confirmed.Decision!.Reason == PolicyReason.Generating, "T-12 confirmed recovery missing");
    Check(confirmed.Command is not null, "T-12 no generation command on confirmed decision");
    Near(confirmed.Command!.Profile.Lsfg3Multiplier, 1.2, "T-12 recovered multiplier");
    dispatcher.Drain();
    Check(actuator.Calls.Count == 2, "T-12 actuation count");
}
RunT12();

// ---------------------------------------------------------------------------
// T-16: non-FG fields are user-owned and never rewritten.
// ---------------------------------------------------------------------------
void RunT16() {
    var userOwned = BaseProfile() with
    {
        Hdr = true, CaptureApi = 0, ScalingType = 5, Sharpness = 9, Gsync = false,
        CropLeft = 4, CropRight = 8, MultiDisplayMode = true
    };
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t16", ApplyInactive), baseProfile: userOwned,
        dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-16 command missing");
    dispatcher.Drain();
    var submitted = actuator.Calls.Single();
    Check(submitted.Hdr && submitted.CaptureApi == 0 && submitted.ScalingType == 5 &&
        submitted.Sharpness == 9 && !submitted.Gsync && submitted.CropLeft == 4 &&
        submitted.CropRight == 8 && submitted.MultiDisplayMode, "T-16 non-FG fields rewritten");
    Check(submitted.FgRelevantEquals(userOwned with
    {
        FrameGeneration = 1, Lsfg3Mode = 0, Lsfg3Multiplier = 2f, Lsfg3Target = 144f
    }), "T-16 FG fields not applied");
    var differentUserFields = WithUserFields(submitted, hdr: false, captureApi: 1);
    Check(submitted.FgRelevantEquals(differentUserFields), "T-16 non-FG fields in FG equality");
    Check(submitted.Digest() != differentUserFields.Digest(), "T-16 profile identity ignored non-FG fields");
}
RunT16();

// ---------------------------------------------------------------------------
// T-17: initial desired state is Bypassed; no request without confirmed evidence.
// ---------------------------------------------------------------------------
void RunT17() {
    var dispatcher = new FakeDispatcher();
    var controller = NewController(Gate("t17", ApplyInactive, ApplyLive, CapturePreserved), dispatcher: dispatcher);
    Check(controller.DesiredMode == PolicyMode.Bypassed, "T-17 initial mode not Bypassed");
    var warmup = Snapshot(100) with
    {
        Short = Snapshot(100).Short with
        {
            Native = Snapshot(100).Short.Native with
            { PresentsPerSecond = null, Validity = MeasurementValidity.Warmup }
        }
    };
    var tick = TickWith(controller, warmup);
    Check(tick.Command is null && tick.Decision!.RequestedOutputFps is null, "T-17 request without evidence");
    Check(dispatcher.Queue.Count == 0 && controller.PostedCount == 0, "T-17 posted without evidence");
}
RunT17();

// ---------------------------------------------------------------------------
// T-18: CLI values propagate into the initial profiles exactly once.
// ---------------------------------------------------------------------------
void RunT18() {
    var profiles = InitialProfiles.Create(BaseProfile(), 120);
    Check(profiles.Desired.FrameGeneration == 0 && profiles.Desired.Lsfg3Target == 120,
        "T-18 desired initial profile");
    Check(profiles.StaticCli.FrameGeneration == 1 && profiles.StaticCli.Lsfg3Target == 120,
        "T-18 static CLI profile");
    profiles.Desired.Validate();
    profiles.StaticCli.Validate();
    passed++;
    var controller = NewController(Gate("t18", ApplyInactive));
    Check(controller.PreActivationProfile(profiles, policyHasSuitableDecision: false) == profiles.StaticCli,
        "T-18 pre-activation fallback");
    Check(controller.PreActivationProfile(profiles, policyHasSuitableDecision: true).FrameGeneration == 0,
        "T-18 pre-activation desired profile");
    var later = InitialProfiles.Create(BaseProfile(), 144);
    Check(profiles.Desired.Lsfg3Target == 120 && later.Desired.Lsfg3Target == 144,
        "T-18 CLI propagation not immutable");
    ThrowsController(() => InitialProfiles.Create(BaseProfile(), float.NaN), "T-18 accepted NaN target");
}
RunT18();

// ---------------------------------------------------------------------------
// T-19: observation publication is lock-free and non-blocking.
// ---------------------------------------------------------------------------
void RunT19() {
    var box = new ObservationBox();
    Check(!box.TryRead(out _), "T-19 empty box reported a value");
    var stopwatch = Stopwatch.StartNew();
    for (int i = 0; i < 10_000; i++) box.Publish(new NativeObservation(2, target.Window, target.Native.Pid, 0, i, i));
    stopwatch.Stop();
    Check(box.Published == 10_000, "T-19 publish count");
    Check(box.TryRead(out var latest) && latest.Sequence == 9_999, "T-19 latest observation");
    Check(stopwatch.ElapsedMilliseconds < 1_000, "T-19 publish path blocked");

    var controller = NewController(Gate("t19", ApplyInactive));
    Check(controller.TryEnterEvaluation(), "T-19 guard not acquired");
    box.Publish(new NativeObservation(2, target.Window, target.Native.Pid, 0, 11_000, 10_000));
    Check(box.Published == 10_001, "T-19 publish blocked by controller evaluation");
    controller.ExitEvaluation();
}
RunT19();

// ---------------------------------------------------------------------------
// T-20: effective provisional budget is min(delivery, policy).
// ---------------------------------------------------------------------------
void RunT20() {
    var widePolicy = WithProvisionalBudget(instant, .2);
    var slowFacade = NewController(Gate("t20a", ApplyInactive), options: widePolicy,
        controllerOptions: new ControllerOptions(DeliveryToleranceSeconds: .1));
    Check(slowFacade.EffectiveProvisionalSeconds == .1, "T-20 effective budget (delivery smaller)");
    var fastFacade = NewController(Gate("t20b", ApplyInactive), options: widePolicy,
        controllerOptions: new ControllerOptions(DeliveryToleranceSeconds: .3));
    Check(fastFacade.EffectiveProvisionalSeconds == .2, "T-20 effective budget (policy smaller)");

    var slowTick = TickWith(slowFacade, WithFast(Snapshot(60, 10), 20, publicationAge: .15));
    Check(slowTick.Decision!.Reason == PolicyReason.Generating,
        "T-20 150ms provisional age survived a 100ms facade");
    Check(!slowTick.Decision.Measurement.ProvisionalFresh, "T-20 stale provisional reported fresh");

    var generousTick = TickWith(fastFacade, WithFast(Snapshot(60, 10), 20, publicationAge: .15));
    Check(generousTick.Decision!.Reason == PolicyReason.ProvisionalProtection,
        "T-20 fresh provisional protection within min budget: " + generousTick.Decision.Reason);
    Check(generousTick.Decision.Measurement.ProvisionalFresh, "T-20 fresh provisional not reported");
}
RunT20();

// ---------------------------------------------------------------------------
// T-21: clock fault or regression emits no command and corrupts no state.
// ---------------------------------------------------------------------------
void RunT21() {
    var dispatcher = new FakeDispatcher();
    var controller = NewController(Gate("t21", ApplyInactive, Fractional), dispatcher: dispatcher);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-21 setup command missing");
    dispatcher.Drain();
    long postedBefore = controller.PostedCount;
    var fault = Snapshot(60, 10.05, .01) with { Frequency = Freq * 2 };
    var faultTick = TickWith(controller, fault);
    Check(faultTick.Command is null && faultTick.Decision!.Reason == PolicyReason.ClockError,
        "T-21 clock fault produced a command");
    Check(controller.DesiredMode == PolicyMode.Bypassed && controller.PostedCount == postedBefore,
        "T-21 clock fault mutated controller state");

    var good = TickWith(controller, Snapshot(120, 10.1, .02));
    Check(good.Command is not null, "T-21 controller did not recover after a clock fault");
    dispatcher.Drain();
}
RunT21();

// ---------------------------------------------------------------------------
// T-22: paused focus state neither stops capture nor clears the target.
// ---------------------------------------------------------------------------
void RunT22() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t22", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-22 setup command missing");
    dispatcher.Drain();
    long epoch = controller.Epoch;
    var paused = TickWith(controller, Snapshot(60, 10.05, .01), intent: UserIntent.Paused,
        observation: Observation(1));
    Check(paused.Decision!.Reason == PolicyReason.UserPaused, "T-22 paused reason");
    Check(controller.DesiredMode == PolicyMode.Paused, "T-22 paused mode");
    Check(paused.Command is null && paused.Reason == "blocked:fg.disable:Unknown",
        "T-22 paused tick actuated: " + paused.Reason);
    Check(controller.Epoch == epoch, "T-22 pause changed the session/target epoch");
    var resumed = TickWith(controller, Snapshot(60, 10.1, .01), intent: UserIntent.Running);
    Check(resumed.TickState == ControllerTickState.Evaluated, "T-22 resume blocked");
    Check(controller.Epoch == epoch, "T-22 resume changed the epoch");
    dispatcher.Drain();
}
RunT22();

// ---------------------------------------------------------------------------
// T-23: a new capture session discards the previous session's adoption/pending state.
// ---------------------------------------------------------------------------
void RunT23() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t23", ApplyInactive, Fractional), dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-23 setup command missing");
    dispatcher.Drain();
    TickWith(controller, Snapshot(60, 10.02, .01)); // rejoins the queued result
    Check(controller.Evidence == ActuationEvidence.Submitted, "T-23 setup not submitted");

    // Manual stop then start: a new session whose submission was never observed. That
    // submission cannot be credited (its token is stale), so it must not time out into
    // Unconfirmed *inside the new epoch* and suppress generation for the whole session.
    controller.InvalidateForUserStop();
    controller.NotifyUserStarted(target);
    var restarted = TickWith(controller, Snapshot(120, 12, .01));
    Check(restarted.Command is not null,
        "T-23 stale submission blocked the new session: " + restarted.Reason);
    Near(restarted.Command!.Profile.Lsfg3Multiplier, 1.2, "T-23 recovered multiplier");
    Check(controller.Evidence == ActuationEvidence.NotSubmitted,
        "T-23 new session started with stale adoption evidence");

    // The new submission is joined normally in the new session.
    dispatcher.Drain();
    TickWith(controller, Snapshot(120, 12.02, .01));
    Check(controller.Evidence == ActuationEvidence.Submitted,
        "T-23 new-session submission not rejoined");

    // A result published while the old session was live but drained after the restart
    // (the dispatcher failed the call, the user stopped before the next tick) is tagged
    // with the old epoch. It must be dropped, not relabelled as a failure of the new one.
    var dispatcher2 = new FakeDispatcher();
    var actuator2 = new FakeActuator();
    var controller2 = NewController(Gate("t23b", ApplyInactive, Fractional),
        dispatcher: dispatcher2, actuator: actuator2);
    Check(TickWith(controller2, Snapshot(60, 20)).Command is not null, "T-23b setup command missing");
    actuator2.Throw = true;
    dispatcher2.Drain(); // the call fails and publishes a Failed result in the old epoch
    controller2.InvalidateForUserStop();
    controller2.NotifyUserStarted(target);
    var afterStaleFailure = TickWith(controller2, Snapshot(120, 22, .01));
    Check(afterStaleFailure.Command is not null,
        "T-23b stale failure poisoned the new session: " + afterStaleFailure.Reason);
    Check(afterStaleFailure.Evidence != ActuationEvidence.Failed,
        "T-23b new session carries the previous session's failure");
}
RunT23();

// ---------------------------------------------------------------------------
// T-24: a dispatch claim is bound to the epoch the evaluation was made under.
// ---------------------------------------------------------------------------
void RunT24() {
    var registry = new ActuationRegistry(5, target);
    long evaluatedEpoch = registry.Epoch;

    // A tick that read "not stopped" must not claim in a *later* session that was already
    // stopped and started again while it was descheduled.
    registry.StopSession();
    registry.StartSession(target);
    Check(!registry.TryBeginDispatch(evaluatedEpoch, BaseProfile(), out _),
        "T-24 stale-epoch claim accepted after stop/start");
    Check(registry.ProfileVersion == 0, "T-24 stale claim consumed a profile version");

    Check(registry.TryBeginDispatch(registry.Epoch, BaseProfile(), out var fresh),
        "T-24 current-epoch claim refused");
    Check(fresh.Epoch == registry.Epoch && fresh.ProfileVersion == 1, "T-24 fresh token identity");

    // A closed session refuses a current-epoch claim; only a start re-opens it.
    registry.StopSession();
    Check(!registry.TryBeginDispatch(registry.Epoch, BaseProfile(), out _),
        "T-24 closed session accepted a claim");
    registry.StartSession(target);
    Check(registry.TryBeginDispatch(registry.Epoch, BaseProfile(), out _),
        "T-24 restarted session refused a claim");
}
RunT24();

// ---------------------------------------------------------------------------
// T-25: the dispatch body re-checks the profile digest (M10).
// ---------------------------------------------------------------------------
void RunT25() {
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t25", ApplyInactive), dispatcher: dispatcher, actuator: actuator);
    var first = TickWith(controller, Snapshot(60, 10));
    Check(first.Command is not null, "T-25 setup command missing");
    dispatcher.Drain();
    Check(actuator.Calls.Count == 1, "T-25 setup actuation missing");

    // Exactly the pair the production path cannot construct: current epoch, target and
    // profile version, but a digest that does not belong to the posted snapshot.
    var forged = first.Command!.Token with
    { ProfileDigest = first.Command.Token.ProfileDigest ^ 0x01UL };
    Check(forged.ProfileDigest != first.Command.Profile.Digest(), "T-25 forgery was not a mismatch");
    controller.DispatchForTest(first.Command.Profile, forged);
    Check(actuator.Calls.Count == 1, "T-25 digest-mismatched profile reached the actuator");
    Check(controller.AbortedCount == 1, "T-25 digest mismatch not aborted before the call");

    // The guard is an identity check, not a blanket refusal.
    controller.DispatchForTest(first.Command.Profile, first.Command.Token);
    Check(actuator.Calls.Count == 2, "T-25 matching identity refused");
    Check(controller.SubmittedCount == 2, "T-25 matching identity not recorded");
}
RunT25();

// ---------------------------------------------------------------------------
// T-26: an unreadable manifest closes the gate instead of throwing.
// ---------------------------------------------------------------------------
void RunT26() {
    // An existing but unreadable file must close the gate, not throw out of Load.
    string lockedPath = WriteManifest("locked", new { schema = 1 });
    bool failedClosed = true;
    string? observedError = null;
    if (!OperatingSystem.IsWindows())
    {
        File.SetUnixFileMode(lockedPath, UnixFileMode.None);
        try
        {
            var gate = CapabilityGate.Load(lockedPath, EngineHash, "3.2.2.0", "wgc", out observedError);
            failedClosed = gate.Verdict(ApplyInactive) == CapabilityVerdict.Unknown;
        }
        finally
        {
            File.SetUnixFileMode(lockedPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
    // Mode 000 is unreadable to a normal user (readable to root, where the parse then
    // reports malformed); either way the gate must be closed and no exception may escape.
    Check(failedClosed, "T-26 unreadable manifest did not fail closed");
    Check(observedError is null or "manifest-unreadable" or "manifest-malformed",
        "T-26 unreadable manifest error: " + observedError);
    Check(CapabilityGate.Load(Path.Combine(manifestDirectory, "absent.json"),
            EngineHash, "3.2.2.0", "wgc", out _).Verdict(ApplyInactive) == CapabilityVerdict.Unknown,
        "T-26 absent manifest regressed");
}
RunT26();

// ---------------------------------------------------------------------------
// T-27: clearing the observation box removes a pre-session record (host contract).
// ---------------------------------------------------------------------------
void RunT27() {
    var box = new ObservationBox();
    box.Publish(Observation(1));
    Check(box.TryRead(out var before) && before.Sequence == 1, "T-27 publish not readable");
    box.Clear();
    Check(!box.TryRead(out _), "T-27 clear kept a stale observation");
    Check(box.Published == 1, "T-27 clear changed the publish counter");

    // With no retained observation, capture is not evidenced as active, so a live
    // operation must never be selected (fail closed).
    var dispatcher = new FakeDispatcher();
    var actuator = new FakeActuator();
    var controller = NewController(Gate("t27", ApplyInactive, ApplyLive, CapturePreserved, FgDisableOp),
        dispatcher: dispatcher, actuator: actuator);
    Check(TickWith(controller, Snapshot(60, 10)).Command is not null, "T-27 setup command missing");
    dispatcher.Drain();
    controller.InvalidateForUserStop();
    controller.NotifyUserStarted(target);
    var restarted = TickWith(controller, Snapshot(120, 10.5, .01), observation: null);
    Check(restarted.Command is null ||
          restarted.Command.Operation == CapabilityOperation.ApplyInactiveProfile,
        "T-27 live operation selected without an active observation: " +
        restarted.Command?.Operation);
}
RunT27();

// ---------------------------------------------------------------------------
// T-28..T-32: shadow evaluation is read-only, session-bound and rate-limited.
// ---------------------------------------------------------------------------
ShadowObservation ShadowObs(long sequence, TargetIdentity identity, long session,
    int status = 2, int error = 0, long? window = null, long? generation = null,
    long? at = null) =>
    new(status, window ?? identity.Window, error, at ?? clock.Now, sequence,
        generation ?? identity.Generation, identity.Window, session);

void RunT28() {
    clock.Now = 10 * Freq;
    var shadow = new ShadowPolicyController(instant);
    var active = ShadowObs(1, target, shadow.SessionEpoch);
    var result = shadow.Evaluate(Snapshot(60, 10), clock, active);
    Check(result.Status == ShadowEvaluationStatus.Evaluated && result.Intent == UserIntent.Running,
        "T-28 current matching observation did not establish running intent");
    Check(result.Decision?.Reason == PolicyReason.Generating,
        "T-28 suitable confirmed evidence did not produce a hypothetical policy decision");
    Check(result.NativeSubmission == ShadowNativeSubmission.NotAttempted &&
        result.Adoption == ShadowAdoption.Unknown,
        "T-28 shadow result claimed native submission or adoption");
    Check(!typeof(ShadowPolicyController).GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Any(field => field.FieldType == typeof(IActuator) ||
                field.FieldType == typeof(ISerializedDispatcher)),
        "T-28 shadow policy controller depends on an actuator or dispatcher");
}
RunT28();

void RunT29() {
    clock.Now = 10 * Freq;
    var shadow = new ShadowPolicyController(instant);
    var beforeBoundary = ShadowObs(1, target, shadow.SessionEpoch);
    shadow.InvalidateSession();
    clock.Now += Freq / 20;
    var stale = shadow.Evaluate(Snapshot(60, 10.05), clock, beforeBoundary);
    Check(stale.Intent == UserIntent.Stopped && stale.Decision?.Reason == PolicyReason.UserStopped,
        "T-29 pre-boundary observation authorized a post-boundary decision");

    var otherWindow = ShadowObs(2, target, shadow.SessionEpoch, window: target.Window + 1);
    var wrongWindow = shadow.Evaluate(Snapshot(60, 10.1, .01), clock, otherWindow);
    Check(wrongWindow.Intent == UserIntent.Stopped && wrongWindow.Decision?.Reason == PolicyReason.UserStopped,
        "T-29 mismatched HWND was accepted");
    var wrongGeneration = ShadowObs(3, target, shadow.SessionEpoch, generation: target.Generation + 1);
    var staleGeneration = shadow.Evaluate(Snapshot(60, 10.1, .01), clock, wrongGeneration);
    Check(staleGeneration.Intent == UserIntent.Stopped && staleGeneration.Decision?.Reason == PolicyReason.UserStopped,
        "T-29 mismatched telemetry target generation was accepted");

    var futureObservation = ShadowObs(4, target, shadow.SessionEpoch, at: clock.Now + 1);
    var future = shadow.Evaluate(Snapshot(60, 10.1, .01), clock, futureObservation);
    Check(future.Intent == UserIntent.Stopped, "T-29 future callback receipt time was accepted");
    var failedObservation = ShadowObs(5, target, shadow.SessionEpoch, error: 1);
    var failed = shadow.Evaluate(Snapshot(60, 10.1, .01), clock, failedObservation);
    Check(failed.Intent == UserIntent.Stopped, "T-29 errored callback authorized running intent");

    var newTarget = new TargetIdentity(target.Generation + 1, target.Window + 1, target.Native, target.Output);
    var oldTargetObservation = ShadowObs(6, target, shadow.SessionEpoch);
    var replaced = shadow.Evaluate(Snapshot(60, 10.15, .01, newTarget), clock, oldTargetObservation);
    Check(replaced.Intent == UserIntent.Stopped && replaced.Target == newTarget,
        "T-29 old target observation survived target replacement");
}
RunT29();

void RunT30() {
    clock.Now = 10 * Freq;
    var shadow = new ShadowPolicyController(instant);
    var observation = ShadowObs(1, target, shadow.SessionEpoch);
    var blocking = new BlockingClock(Freq);
    var first = Task.Run(() => shadow.Evaluate(Snapshot(60, 10), blocking, observation));
    Check(blocking.Entered.Wait(TimeSpan.FromSeconds(2)), "T-30 first evaluation did not enter");
    var skipped = shadow.Evaluate(Snapshot(60, 10), new FakeClock { Now = 10 * Freq }, observation);
    Check(skipped.Status == ShadowEvaluationStatus.SkippedInFlight && skipped.Decision is null,
        "T-30 overlapping evaluation was not skipped");
    shadow.InvalidateSession();
    blocking.Release.Set();
    var cancelled = first.GetAwaiter().GetResult();
    Check(cancelled.Status == ShadowEvaluationStatus.Cancelled && cancelled.Decision is null,
        "T-30 in-flight evaluation survived a session boundary");
}
RunT30();

void RunT31() {
    var throttle = new ShadowLogThrottle(TimeSpan.FromSeconds(1));
    Check(throttle.Update("first", 0, Freq) == "first", "T-31 first log was not emitted");
    Check(throttle.Update("second", Freq / 10, Freq) is null, "T-31 rapid change was not throttled");
    Check(throttle.Update("third", Freq / 5, Freq) is null, "T-31 repeated rapid change was not throttled");
    Check(throttle.Update("third", Freq, Freq) == "third (suppressed 2 changes)",
        "T-31 latest change or suppression count was lost");
    Check(throttle.Update("third", Freq + Freq / 10, Freq) is null,
        "T-31 unchanged decision was logged repeatedly");
}
RunT31();

Console.WriteLine($"PASS: {passed} controller checks (fake engine; deterministic; no Windows/native calls).");

sealed class FakeClock : IMonotonicClock
{
    public long Now;
    public long Frequency => 1_000_000;
    public long Timestamp => Now;
}

sealed class BlockingClock(long frequency) : IMonotonicClock
{
    public ManualResetEventSlim Entered { get; } = new(false);
    public ManualResetEventSlim Release { get; } = new(false);
    public long Frequency => frequency;
    public long Timestamp
    {
        get
        {
            Entered.Set();
            if (!Release.Wait(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("test clock release timed out");
            return 10 * frequency;
        }
    }
}

sealed class FakeDispatcher : ISerializedDispatcher
{
    public List<Action> Queue { get; } = new();
    public void Post(Action work) => Queue.Add(work);
    public int Drain()
    {
        int executed = 0;
        while (Queue.Count > 0)
        {
            var work = Queue[0];
            Queue.RemoveAt(0);
            work();
            executed++;
        }
        return executed;
    }
}

sealed class FakeActuator : IActuator
{
    public List<ProfileSnapshot> Calls { get; } = new();
    public Action<ProfileSnapshot>? OnSubmit;
    public bool Throw;
    public void Submit(ProfileSnapshot profile)
    {
        if (Throw) throw new InvalidOperationException("simulated native apply failure");
        Calls.Add(profile);
        OnSubmit?.Invoke(profile);
    }
}
