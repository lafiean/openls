using NativeFgProbe;

if (args.Length == 3 && args[0] == "--emit-stability-journal")
{
    IReadOnlyList<string> emitted = StabilityFixtureEmitter.EmitSamples(args[1]);
    File.WriteAllLines(args[2], emitted);
    Console.WriteLine($"{emitted.Count} producer stability sample record(s) emitted; no native calls executed.");
    return 0;
}

int checks = 0;
void Check(bool condition, string message)
{
    checks++;
    if (!condition) throw new Exception(message);
}
string[] Args(string trial, params string[] extra) =>
    ["--dll", "Lossless.dll", "--hwnd", "0x1234", "--pid", "123", "--capture", "wgc",
     "--trial", trial, "--output", "fixture.jsonl", .. extra];

var differences = new Dictionary<string, string?>
{
    ["baseline"] = null, ["noop"] = null, ["restart"] = null,
    ["target"] = "frameGenerationTarget", ["multiplier"] = "frameGenerationMultiplier",
    ["mode"] = "frameGenerationMode", ["fg-disable"] = "frameGenerationType",
    ["fg-enable"] = "frameGenerationType", ["multiplier-one"] = "frameGenerationMultiplier"
};
foreach (string name in Options.Trials)
{
    var options = Options.Parse(Args(name));
    var trial = Trial.Create(options);
    var initial = trial.Initial.Arguments(options);
    var changed = trial.Changed.Arguments(options);
    var diff = initial.Keys.Where(key => !initial[key].Equals(changed[key])).ToArray();
    Check(initial.Count == 33 && changed.Count == 33, "Incomplete native snapshot: " + name);
    Check(differences[name] == null ? diff.Length == 0 : diff.SequenceEqual([differences[name]!]), "Confounded trial: " + name);
    Check((int)initial["setupPhase"] == 0 && (int)changed["setupPhase"] == 0, "setupPhase changed");
    Check((int)initial["captureApi"] == 1 && (int)changed["captureApi"] == 1, "Capture API changed");
    if (name == "multiplier-one") Check(trial.Changed.Multiplier == 1 && trial.Changed.Type == 1 && trial.Changed.Mode == 0, "One treated as off");
    if (name == "fg-enable") Check(trial.Initial.Type == 0 && trial.Changed.Type == 1, "Wrong enable direction");
}
void Reject(string[] args)
{
    try { Options.Parse(args); }
    catch (ArgumentException) { checks++; return; }
    throw new Exception("Accepted invalid options: " + string.Join(' ', args));
}
foreach (string value in new[] { "NaN", "Infinity", "-1", "0", "1001" }) Reject(Args("target", "--target-a", value));
foreach (string value in new[] { "2.5", "1", "5", "Infinity" }) Reject(Args("multiplier", "--multiplier-a", value));
Reject(Args("target", "--target-b", "144"));
Reject(Args("noop", "--hold-seconds", "120")); // Watchdog relationship.
Reject(Args("noop", "--pid", "2")); // Duplicate key.
Reject(Args("noop", "--unknown", "2"));
Reject(Args("noop")[..^1]);
Reject(Args("noop", "--gsync", "yes"));
Reject(Args("noop", "--focus-policy", "loose"));
Check(!Options.Parse(Args("baseline")).AllowEngineOutput, "Engine-output policy must be opt-in");
Check(Options.Parse(Args("mode", "--scaling-type", "ls1")).ScalingType == 1, "LS1 profile selection failed");
Check(Options.Parse(Args("baseline", "--focus-policy", "engine-output")).AllowEngineOutput,
    "Explicit engine-output policy was not parsed");

const long TargetHwnd = 0x1234;
const long OutputHwnd = 0x2222;
const long ConsoleHwnd = 0x777;
const int TargetPid = 8752;
const int ProbePid = 5000;

WindowObservation Window(long hwnd, int pid, bool visible = true, bool topLevel = true) =>
    new(hwnd, pid, true, visible, topLevel ? hwnd : 0x10, topLevel ? hwnd : 0x10,
        topLevel ? "EngineOutputClass" : "ChildClass");
CallbackObservation Callback(int? status, int? error, long hwnd, long age = 12) =>
    new(status, error, hwnd, age);
FocusObservation Observe(WindowObservation target, WindowObservation foreground,
    WindowObservation? engine, CallbackObservation callback, int expectedPid = TargetPid,
    string? engineError = null) =>
    new(expectedPid, ProbePid, ConsoleHwnd, target, foreground, engine, engineError, callback);
void Expect(string name, FocusObservation observation, FocusRequirement requirement,
    bool allowEngineOutput, bool allowed, string code)
{
    var decision = FocusGuard.Evaluate(observation, requirement, allowEngineOutput);
    Check(decision.Allowed == allowed && decision.Code == code,
        $"{name}: expected {allowed}/{code}, got {decision.Allowed}/{decision.Code}: {decision.Detail}");
}
FocusObservation Active(WindowObservation? foreground = null, WindowObservation? engine = null,
    CallbackObservation? callback = null, WindowObservation? target = null)
{
    target ??= Window(TargetHwnd, TargetPid);
    return Observe(target, foreground ?? target, engine, callback ?? Callback(2, 0, TargetHwnd));
}

Expect("target focused and active", Active(), FocusRequirement.ActiveTarget, false, true, "target-focused");
Expect("ownership-only ignores foreground",
    Active(Window(0x9999, 1234)), FocusRequirement.OwnershipOnly, false, true, "target-owned");
Expect("pre-activation needs exact target",
    Active(Window(OutputHwnd, ProbePid)), FocusRequirement.TargetForeground, false, false,
    "pre-activation-foreground-not-target");
Expect("callback not yet active",
    Active(callback: Callback(null, null, 0)), FocusRequirement.ActiveTarget, false, false, "callback-not-active");
Expect("callback paused",
    Active(callback: Callback(1, 0, TargetHwnd)), FocusRequirement.ActiveTarget, false, false, "callback-not-active");
Expect("callback error",
    Active(callback: Callback(2, 3, TargetHwnd)), FocusRequirement.ActiveTarget, false, false, "callback-not-active");
Expect("callback for another window",
    Active(callback: Callback(2, 0, OutputHwnd)), FocusRequirement.ActiveTarget, false, false, "callback-not-active");
Expect("target closed",
    Active(target: WindowObservation.Missing(TargetHwnd)), FocusRequirement.OwnershipOnly, false, false,
    "target-not-window");
Expect("target ownership changed",
    Active(target: Window(TargetHwnd, 9999)), FocusRequirement.ActiveTarget, false, false, "target-owner-changed");
Expect("unrelated foreground app",
    Active(Window(0x9999, 1234), Window(0x9999, 1234)), FocusRequirement.ActiveTarget, true, false,
    "foreground-not-target");
Expect("target-process sibling window",
    Active(Window(0x3333, TargetPid), Window(TargetHwnd, TargetPid)), FocusRequirement.ActiveTarget, true, false,
    "foreground-not-target");
Expect("probe console",
    Active(Window(ConsoleHwnd, ProbePid), Window(ConsoleHwnd, ProbePid)), FocusRequirement.ActiveTarget, true, false,
    "foreground-not-target");
Expect("engine output requires explicit policy",
    Active(Window(OutputHwnd, ProbePid), Window(OutputHwnd, ProbePid)), FocusRequirement.ActiveTarget, false, false,
    "engine-output-focused-strict-policy");
Expect("engine output accepted by opt-in policy",
    Active(Window(OutputHwnd, ProbePid), Window(OutputHwnd, ProbePid)), FocusRequirement.ActiveTarget, true, true,
    "engine-output-focused");
Expect("engine still reports source target",
    Active(Window(OutputHwnd, ProbePid), Window(TargetHwnd, TargetPid)), FocusRequirement.ActiveTarget, true, true,
    "engine-output-focused");
Expect("engine reports an unrelated window",
    Active(Window(OutputHwnd, ProbePid), Window(0x9999, 1234)), FocusRequirement.ActiveTarget, true, false,
    "foreground-not-target");
Expect("engine query unavailable",
    Active(Window(OutputHwnd, ProbePid)), FocusRequirement.ActiveTarget, true, false, "foreground-not-target");
Expect("engine query reported an error",
    Observe(Window(TargetHwnd, TargetPid), Window(OutputHwnd, ProbePid), null, Callback(2, 0, TargetHwnd),
        engineError: "InvalidOperationException: query failed"),
    FocusRequirement.ActiveTarget, true, false, "foreground-not-target");
Expect("engine output hidden",
    Active(Window(OutputHwnd, ProbePid, visible: false), Window(OutputHwnd, ProbePid)),
    FocusRequirement.ActiveTarget, true, false, "foreground-not-target");
Expect("engine output is a child window",
    Active(Window(OutputHwnd, ProbePid, topLevel: false), Window(OutputHwnd, ProbePid)),
    FocusRequirement.ActiveTarget, true, false, "foreground-not-target");

// Post-activation settlement: a transient null Win32 foreground is tolerated only
// while the target/callback/engine identity facts hold and only inside the deadline.
var noForeground = WindowObservation.Missing(0);
FocusObservation Settling(WindowObservation? foreground = null, WindowObservation? engine = null,
    CallbackObservation? callback = null, WindowObservation? target = null, string? engineError = null) =>
    Observe(target ?? Window(TargetHwnd, TargetPid), foreground ?? noForeground,
        engine ?? Window(TargetHwnd, TargetPid), callback ?? Callback(2, 0, TargetHwnd), engineError: engineError);
void Settle(string name, FocusObservation observation, double elapsedMs, bool allowEngineOutput,
    SettlementVerdict verdict, string code)
{
    var step = FocusSettlement.Evaluate(observation, elapsedMs, FocusSettlement.WindowMilliseconds, allowEngineOutput);
    Check(step.Verdict == verdict && step.Code == code,
        $"{name}: expected {verdict}/{code}, got {step.Verdict}/{step.Code}: {step.Detail}");
}
Check(FocusSettlement.WindowMilliseconds > 0 && FocusSettlement.SampleMilliseconds > 0 &&
    FocusSettlement.SampleMilliseconds <= FocusSettlement.WindowMilliseconds, "Invalid settlement bounds");

Settle("null foreground keeps settling", Settling(), 0, false,
    SettlementVerdict.Continue, "settlement-wait-null-foreground");
Settle("null foreground just before the deadline", Settling(), FocusSettlement.WindowMilliseconds - 0.001, false,
    SettlementVerdict.Continue, "settlement-wait-null-foreground");
Settle("sustained null foreground times out at the deadline", Settling(), FocusSettlement.WindowMilliseconds, false,
    SettlementVerdict.Abort, "settlement-timeout");
Settle("sustained null foreground past the deadline", Settling(), FocusSettlement.WindowMilliseconds + 500, false,
    SettlementVerdict.Abort, "settlement-timeout");
Settle("engine query failure aborts settlement",
    Observe(Window(TargetHwnd, TargetPid), noForeground, null, Callback(2, 0, TargetHwnd),
        engineError: "InvalidOperationException: query failed"),
    1, false, SettlementVerdict.Abort, "settlement-engine-mismatch");
Settle("engine returning zero aborts settlement", Settling(engine: WindowObservation.Missing(0)),
    1, false, SettlementVerdict.Abort, "settlement-engine-mismatch");
Settle("engine returning an unrelated window aborts settlement", Settling(engine: Window(0x9999, 1234)),
    1, false, SettlementVerdict.Abort, "settlement-engine-mismatch");
Settle("engine returning the probe window aborts settlement", Settling(engine: Window(OutputHwnd, ProbePid)),
    1, false, SettlementVerdict.Abort, "settlement-engine-mismatch");
Settle("callback paused during settlement", Settling(callback: Callback(1, 0, TargetHwnd)),
    1, false, SettlementVerdict.Abort, "settlement-callback-not-active");
Settle("callback error during settlement", Settling(callback: Callback(2, 3, TargetHwnd)),
    1, false, SettlementVerdict.Abort, "settlement-callback-not-active");
Settle("callback for another window during settlement", Settling(callback: Callback(2, 0, OutputHwnd)),
    1, false, SettlementVerdict.Abort, "settlement-callback-not-active");
Settle("no callback during settlement", Settling(callback: Callback(null, null, 0, -1)),
    1, false, SettlementVerdict.Abort, "settlement-callback-not-active");
Settle("target closed during settlement", Settling(target: WindowObservation.Missing(TargetHwnd)),
    1, false, SettlementVerdict.Abort, "settlement-target-not-window");
Settle("target owner changed during settlement", Settling(target: Window(TargetHwnd, 9999)),
    1, false, SettlementVerdict.Abort, "settlement-target-owner-changed");
Settle("foreground returns to the target", Settling(foreground: Window(TargetHwnd, TargetPid)),
    1, false, SettlementVerdict.Settled, "settlement-target-focused");
Settle("unrelated foreground aborts immediately", Settling(foreground: Window(0x9999, 1234)),
    1, false, SettlementVerdict.Abort, "settlement-foreground-not-target");
Settle("target-PID sibling aborts immediately", Settling(foreground: Window(0x3333, TargetPid)),
    1, false, SettlementVerdict.Abort, "settlement-foreground-not-target");
Settle("console foreground aborts immediately", Settling(foreground: Window(ConsoleHwnd, ProbePid)),
    1, false, SettlementVerdict.Abort, "settlement-foreground-not-target");
Settle("engine output still needs the explicit policy", Settling(foreground: Window(OutputHwnd, ProbePid)),
    1, false, SettlementVerdict.Abort, "settlement-engine-output-focused-strict-policy");
Settle("engine output accepted under the opt-in policy", Settling(foreground: Window(OutputHwnd, ProbePid)),
    1, true, SettlementVerdict.Settled, "settlement-engine-output-focused");
Settle("engine output without engine confirmation aborts immediately",
    Observe(Window(TargetHwnd, TargetPid), Window(OutputHwnd, ProbePid), null, Callback(2, 0, TargetHwnd)),
    1, true, SettlementVerdict.Abort, "settlement-foreground-not-target");

// --- WIN-001-C9 restart stop/start classification -----------------------------
// The probe classifies the intentional restart stop from an ordered transition;
// `false` alone is never accepted. These cases pin every accept and reject code.
var activateTarget = Window(TargetHwnd, TargetPid);
var allowPrecheck = new FocusDecision(true, "target-focused", "Synthetic allow.", "target");
var denyPrecheck = new FocusDecision(false, "engine-output-focused-strict-policy", "Synthetic deny.", "engine-output");
CallbackObservation Ordered(int? status, int? errorValue, long hwnd, long qpc = 1010, long sequence = 11) =>
    new(status, errorValue, hwnd, 12, qpc, sequence);
ActivateEvidence Evidence(ActivateIntent intent, bool returned, WindowObservation? target = null,
    FocusDecision? precheck = null, CallbackObservation? before = null, CallbackObservation? after = null,
    CallbackObservation[]? late = null, long callStart = 1000, double elapsed = 0.1,
    double deadline = 5000, string? nativeError = null) =>
    new(intent, returned, nativeError, target ?? activateTarget, TargetPid, precheck ?? allowPrecheck,
        before ?? Ordered(2, 0, TargetHwnd, 900, 10), after ?? Ordered(0, 0, 0), late ?? [],
        callStart, elapsed, deadline);
void ExpectActivate(string name, ActivateEvidence evidence, bool accepted, string code)
{
    var decision = ActivateOutcome.Evaluate(evidence);
    Check(decision.Accepted == accepted && decision.Code == code,
        $"{name}: expected {accepted}/{code}, got {decision.Accepted}/{decision.Code}: {decision.Detail}");
}

Check(Callback(2, 0, TargetHwnd).IsActiveFor(TargetHwnd), "IsActiveFor must accept status=2 error=0 target");
Check(!Callback(1, 0, TargetHwnd).IsActiveFor(TargetHwnd), "IsActiveFor must reject paused status");
Check(!Callback(2, 3, TargetHwnd).IsActiveFor(TargetHwnd), "IsActiveFor must reject a callback error");
Check(!Callback(2, 0, OutputHwnd).IsActiveFor(TargetHwnd), "IsActiveFor must reject another window");

ExpectActivate("stop observed", Evidence(ActivateIntent.Disengage, false), true, "stop-observed");
ExpectActivate("stop callback exactly at call start", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(0, 0, 0, 1000, 11), elapsed: 0), true, "stop-observed");
ExpectActivate("engage observed", Evidence(ActivateIntent.Engage, true,
    before: new CallbackObservation(null, null, 0, -1, 0, 10), after: Ordered(2, 0, TargetHwnd),
    elapsed: 25), true, "engage-observed");
ExpectActivate("engage callback exactly at call start", Evidence(ActivateIntent.Engage, true,
    before: new CallbackObservation(null, null, 0, -1), after: Ordered(2, 0, TargetHwnd, 1000, 1),
    elapsed: 0), true, "engage-observed");

ExpectActivate("stop true return is unverified", Evidence(ActivateIntent.Disengage, true), false,
    "stop-returned-true-unverified");
ExpectActivate("stop callback missing", Evidence(ActivateIntent.Disengage, false,
    after: new CallbackObservation(null, null, 0, -1), elapsed: 5100), false, "stop-callback-missing");
ExpectActivate("stop callback missing QPC", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(0, 0, 0, 0, 11)), false, "stop-callback-missing");
ExpectActivate("stop callback reuses the pre-stop sequence", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(0, 0, 0, 1010, 10)), false, "stop-callback-stale");
ExpectActivate("stop callback predates the call", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(0, 0, 0, 999, 11)), false, "stop-callback-before-request");
ExpectActivate("stop callback predates the pre-stop callback", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(0, 0, 0, 899, 11)), false, "stop-callback-unordered");
ExpectActivate("stop callback paused", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(1, 0, 0)), false, "stop-callback-mismatch");
ExpectActivate("stop callback still active", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(2, 0, TargetHwnd)), false, "stop-callback-mismatch");
ExpectActivate("stop callback error", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(0, 3, 0)), false, "stop-callback-mismatch");
ExpectActivate("stop callback keeps the target hwnd", Evidence(ActivateIntent.Disengage, false,
    after: Ordered(0, 0, TargetHwnd)), false, "stop-callback-mismatch");
ExpectActivate("stop before callback paused", Evidence(ActivateIntent.Disengage, false,
    before: Ordered(1, 0, TargetHwnd, 900, 10)), false, "stop-before-not-active");
ExpectActivate("stop before callback absent", Evidence(ActivateIntent.Disengage, false,
    before: new CallbackObservation(null, null, 0, -1)), false, "stop-before-not-active");
ExpectActivate("stop before callback has no ordering evidence", Evidence(ActivateIntent.Disengage, false,
    before: new CallbackObservation(2, 0, TargetHwnd, 12, 0, 0)), false, "stop-before-not-ordered");
ExpectActivate("stop target closed",
    Evidence(ActivateIntent.Disengage, false, target: WindowObservation.Missing(TargetHwnd)), false,
    "target-not-window");
ExpectActivate("stop target owner changed",
    Evidence(ActivateIntent.Disengage, false, target: Window(TargetHwnd, 9999)), false, "target-owner-changed");
ExpectActivate("stop precheck denied", Evidence(ActivateIntent.Disengage, false, precheck: denyPrecheck), false,
    "precheck-denied");
ExpectActivate("stop native error", Evidence(ActivateIntent.Disengage, false, nativeError: "5"), false,
    "native-error");
ExpectActivate("stop callback after the deadline", Evidence(ActivateIntent.Disengage, false, elapsed: 5001), false,
    "stop-callback-timeout");
ExpectActivate("stop contradictory late re-engagement", Evidence(ActivateIntent.Disengage, false,
    late: [Ordered(2, 0, TargetHwnd, 1020, 12)]), false, "stop-callback-contradicted");
ExpectActivate("stop contradictory late error", Evidence(ActivateIntent.Disengage, false,
    late: [Ordered(0, 3, 0, 1020, 12)]), false, "stop-callback-contradicted");
ExpectActivate("stop unordered late callback", Evidence(ActivateIntent.Disengage, false,
    late: [Ordered(0, 0, 0, 1020, 10)]), false, "stop-callback-unordered");
ExpectActivate("stop accepts an ordered disabled late callback", Evidence(ActivateIntent.Disengage, false,
    late: [Ordered(0, 0, 0, 1020, 12)]), true, "stop-observed");

ExpectActivate("engage false return", Evidence(ActivateIntent.Engage, false), false, "engage-returned-false");
ExpectActivate("engage callback missing", Evidence(ActivateIntent.Engage, true,
    after: new CallbackObservation(null, null, 0, -1)), false, "active-callback-missing");
ExpectActivate("engage callback missing QPC", Evidence(ActivateIntent.Engage, true, after: Ordered(2, 0, TargetHwnd, 0, 11)),
    false, "active-callback-missing");
ExpectActivate("engage callback stale", Evidence(ActivateIntent.Engage, true,
    before: new CallbackObservation(null, null, 0, -1, 0, 11), after: Ordered(2, 0, TargetHwnd, 1010, 11)), false,
    "active-callback-stale");
ExpectActivate("engage callback predates the call", Evidence(ActivateIntent.Engage, true,
    after: Ordered(2, 0, TargetHwnd, 999, 11)), false, "active-callback-before-request");
ExpectActivate("engage callback disabled", Evidence(ActivateIntent.Engage, true, after: Ordered(0, 0, 0)), false,
    "active-callback-mismatch");
ExpectActivate("engage callback paused", Evidence(ActivateIntent.Engage, true, after: Ordered(1, 0, TargetHwnd)), false,
    "active-callback-mismatch");
ExpectActivate("engage callback error", Evidence(ActivateIntent.Engage, true, after: Ordered(2, 3, TargetHwnd)), false,
    "active-callback-mismatch");
ExpectActivate("engage callback wrong hwnd", Evidence(ActivateIntent.Engage, true, after: Ordered(2, 0, OutputHwnd)), false,
    "active-callback-mismatch");
ExpectActivate("engage callback after the deadline", Evidence(ActivateIntent.Engage, true,
    after: Ordered(2, 0, TargetHwnd), elapsed: 5001), false, "active-callback-timeout");
ExpectActivate("engage contradictory late pause", Evidence(ActivateIntent.Engage, true,
    after: Ordered(2, 0, TargetHwnd), late: [Ordered(1, 0, TargetHwnd, 1020, 12)]), false,
    "active-callback-contradicted");
ExpectActivate("engage unordered late callback", Evidence(ActivateIntent.Engage, true,
    after: Ordered(2, 0, TargetHwnd), late: [Ordered(2, 0, TargetHwnd, 1020, 10)]), false,
    "active-callback-unordered");
ExpectActivate("engage target closed",
    Evidence(ActivateIntent.Engage, true, target: WindowObservation.Missing(TargetHwnd)), false, "target-not-window");
ExpectActivate("engage precheck denied", Evidence(ActivateIntent.Engage, true, precheck: denyPrecheck), false,
    "precheck-denied");
ExpectActivate("engage native error", Evidence(ActivateIntent.Engage, true, nativeError: "5"), false, "native-error");
ExpectActivate("missing call start", Evidence(ActivateIntent.Disengage, false, callStart: 0), false,
    "missing-call-start");
ExpectActivate("invalid deadline", Evidence(ActivateIntent.Disengage, false, deadline: 0), false, "invalid-deadline");
ExpectActivate("invalid elapsed", Evidence(ActivateIntent.Disengage, false, elapsed: -1), false, "invalid-elapsed");

// C11 stability observation: three consecutive identical engine-output samples
// inside one fixed deadline. It never authorizes restart acceptance or resumed
// output, and every malformed/unsafe path stays fail closed.
const int StabilityFrequency = 10_000_000;
const long MinimumSeparation = 100_000; // 10 ms at 10 MHz
const long StabilityCallStarted = 1_000_000;
const long StabilityDeadline = 3_500_000; // call start + 250 ms
var c11Target = Window(TargetHwnd, TargetPid);
var c11Active = Ordered(2, 0, TargetHwnd, 1_005_000, 11);
WindowObservation Output(long hwnd = OutputHwnd) => Window(hwnd, ProbePid);
FocusObservation Sample(WindowObservation? foreground = null, WindowObservation? engine = null,
    WindowObservation? target = null, CallbackObservation[]? callbacks = null, string? engineError = null)
{
    var tail = callbacks ?? [c11Active];
    var latest = tail[^1];
    return Observe(target ?? c11Target, foreground ?? Output(), engine ?? c11Target, latest,
        engineError: engineError) with { Callback = latest };
}
RestartStabilityStep Step(RestartStabilityState state, FocusObservation focus,
    CallbackObservation[]? callbacks = null, CallbackObservation? latest = null,
    long begin = 1_010_000, long end = 1_010_100, long deadline = StabilityDeadline, long dropped = 0,
    bool cancelled = false, bool output = true, long callStarted = StabilityCallStarted,
    long before = 10, long minimumSeparation = MinimumSeparation)
{
    var all = callbacks ?? [c11Active];
    var tail = latest ?? (all.Length > 0 ? all[^1] : c11Active);
    return RestartStabilityObservation.Evaluate(state, focus with { Callback = tail }, c11Target, all,
        before, tail.Sequence, callStarted, begin, end, deadline, dropped, cancelled, output, minimumSeparation);
}
void ExpectStability(string name, RestartStabilityStep step, RestartStabilityVerdict verdict, string code,
    int consecutive)
{
    Check(step.Verdict == verdict && step.Code == code && step.State.ConsecutiveSamples == consecutive,
        $"{name}: expected {verdict}/{code}/{consecutive}, got {step.Verdict}/{step.Code}/{step.State.ConsecutiveSamples}");
}
RestartStabilityStep[] Series(params WindowObservation[] foregrounds)
{
    var state = RestartStabilityState.Initial;
    var steps = new List<RestartStabilityStep>();
    for (int index = 0; index < foregrounds.Length; index++)
    {
        long begin = 1_010_000 + index * 150_000; // 15 ms apart at 10 MHz
        var step = Step(state, Sample(foregrounds[index]), begin: begin, end: begin + 100);
        steps.Add(step);
        state = step.State;
    }
    return steps.ToArray();
}

Check(RestartStabilityObservation.RequiredSamples == 3, "C11 requires three samples");
Check(RestartStabilityObservation.WindowMilliseconds == 250 && RestartStabilityObservation.SampleMilliseconds == 15 &&
    RestartStabilityObservation.MinimumSampleSeparationMilliseconds == 10, "C11 time bounds changed");
Check(RestartStabilityObservation.MinimumSeparationQpc(StabilityFrequency) == MinimumSeparation,
    "C11 minimum separation conversion changed");
Check(RestartStabilityObservation.SampleMilliseconds > RestartStabilityObservation.MinimumSampleSeparationMilliseconds,
    "The sampling wait must exceed the enforced minimum separation");
Check(RestartStabilityObservation.MinimumSampleSeparationMilliseconds *
    (RestartStabilityObservation.RequiredSamples - 1) <= RestartStabilityObservation.WindowMilliseconds,
    "Three separated samples must fit inside the fixed window");

var stable = Series(Output(), Output(), Output());
ExpectStability("first stable sample is pending", stable[0], RestartStabilityVerdict.Continue, "stability-pending", 1);
ExpectStability("second stable sample is pending", stable[1], RestartStabilityVerdict.Continue, "stability-pending", 2);
ExpectStability("third stable sample confirms the identity", stable[2], RestartStabilityVerdict.Confirmed,
    "stability-confirmed", 3);
Check(stable[2].State.Candidate == Output(), "The confirmed candidate identity is retained");
for (int index = 0; index < stable.Length; index++)
    Check(stable[index].ForegroundKind == "engine-output",
        $"Accepted stability step {index + 1} must report engine-output, got {stable[index].ForegroundKind}");

var engineResolvesOutput = Step(RestartStabilityState.Initial, Sample(engine: Output()));
ExpectStability("engine may resolve the output itself", engineResolvesOutput,
    RestartStabilityVerdict.Continue, "stability-pending", 1);

var interrupted = Series(Output(), WindowObservation.Missing(0), Output());
ExpectStability("a null foreground never counts", interrupted[1], RestartStabilityVerdict.Continue,
    "waiting-null", 0);
Check(interrupted[1].State.Candidate == Output(), "A null sample keeps the candidate pinned");
Check(interrupted[1].ForegroundKind == "null", "An unresolved null sample keeps its raw label");
ExpectStability("the same identity rebuilds the run after null", interrupted[2],
    RestartStabilityVerdict.Continue, "stability-pending", 1);
Check(interrupted[2].ForegroundKind == "engine-output", "A rebuilt run reports engine-output");

var invalidNonzero = Series(Output(), WindowObservation.Missing(0x200));
ExpectStability("an invalid nonzero foreground never counts", invalidNonzero[1],
    RestartStabilityVerdict.Continue, "waiting-invalid-nonzero", 0);
Check(invalidNonzero[1].ForegroundKind == "invalid-nonzero",
    "An unresolved invalid-nonzero sample keeps its raw label");

var changedAfterNull = Series(Output(), WindowObservation.Missing(0), Output(0x5A5A));
ExpectStability("a different identity after null fails closed", changedAfterNull[2],
    RestartStabilityVerdict.Failed, "output-identity-changed", 0);

var changedOutput = Series(Output(), Output(), Output(0x5A5A));
ExpectStability("a changed output hwnd fails closed", changedOutput[2],
    RestartStabilityVerdict.Failed, "output-identity-changed", 2);
ExpectStability("a changed output class fails closed", Series(Output(), Output(),
    Output() with { ClassName = "Replacement" })[2], RestartStabilityVerdict.Failed, "output-identity-changed", 2);
ExpectStability("a changed root owner fails closed", Series(Output(), Output(),
    Output() with { RootOwnerHwnd = 0x10 })[2], RestartStabilityVerdict.Failed, "output-identity-changed", 2);
foreach (var unsafeOutput in new[] { Output() with { IsVisible = false }, Output() with { RootHwnd = 0x10 },
    Window(0x9999, 1234), Window(0x3333, TargetPid), Window(ConsoleHwnd, ProbePid) })
    ExpectStability("unsafe or unrelated foreground fails closed", Series(Output(), unsafeOutput)[1],
        RestartStabilityVerdict.Failed, "foreground-rejected", 1);
ExpectStability("the target is not accepted as engine output", Step(RestartStabilityState.Initial, Sample(c11Target)),
    RestartStabilityVerdict.Failed, "foreground-rejected", 0);
ExpectStability("strict policy rejects engine output", Step(RestartStabilityState.Initial, Sample(), output: false),
    RestartStabilityVerdict.Failed, "foreground-rejected", 0);

ExpectStability("engine error fails closed", Step(RestartStabilityState.Initial, Sample(engineError: "query failed")),
    RestartStabilityVerdict.Failed, "engine-error-or-missing", 0);
ExpectStability("missing engine resolution fails closed",
    Step(RestartStabilityState.Initial, Sample() with { EngineForeground = null }),
    RestartStabilityVerdict.Failed, "engine-error-or-missing", 0);
ExpectStability("engine identity mismatch fails closed",
    Step(RestartStabilityState.Initial, Sample(engine: Window(0x9999, 1234))),
    RestartStabilityVerdict.Failed, "engine-identity-mismatch", 0);
ExpectStability("engine target identity must stay exact",
    Step(RestartStabilityState.Initial, Sample(engine: c11Target with { ClassName = "Replacement" })),
    RestartStabilityVerdict.Failed, "engine-identity-mismatch", 0);

foreach (var replacement in new[] { WindowObservation.Missing(TargetHwnd), c11Target with { Pid = 9999 },
    c11Target with { ClassName = "replacement" }, c11Target with { RootHwnd = 123 },
    c11Target with { RootOwnerHwnd = 123 }, c11Target with { IsVisible = false }, c11Target with { Hwnd = 123 } })
    ExpectStability("target replacement or unsafe identity fails closed",
        Step(RestartStabilityState.Initial, Sample(target: replacement)),
        RestartStabilityVerdict.Failed, "target-identity-changed", 0);

ExpectStability("no callback fails closed", Step(RestartStabilityState.Initial, Sample(), callbacks: []),
    RestartStabilityVerdict.Failed, "callback-incomplete", 0);
ExpectStability("an incomplete publication fails closed",
    Step(RestartStabilityState.Initial, Sample(), latest: c11Active with { Sequence = 12 }),
    RestartStabilityVerdict.Failed, "callback-incomplete", 0);
ExpectStability("a stale callback fails closed",
    Step(RestartStabilityState.Initial, Sample(), callbacks: [c11Active with { Sequence = 10 }]),
    RestartStabilityVerdict.Failed, "callback-unordered", 0);
ExpectStability("a sequence gap fails closed",
    Step(RestartStabilityState.Initial, Sample(), callbacks: [c11Active with { Sequence = 12 }]),
    RestartStabilityVerdict.Failed, "callback-unordered", 0);
ExpectStability("a pre-request callback fails closed",
    Step(RestartStabilityState.Initial, Sample(), callbacks: [c11Active with { Qpc = 999 }]),
    RestartStabilityVerdict.Failed, "callback-unordered", 0);
ExpectStability("a callback outside the interval fails closed",
    Step(RestartStabilityState.Initial, Sample(), callbacks: [c11Active with { Qpc = 1_010_101 }]),
    RestartStabilityVerdict.Failed, "callback-unordered", 0);
foreach (var contradiction in new[] { c11Active with { Status = 0 }, c11Active with { Status = 1 },
    c11Active with { Error = 3 }, c11Active with { Hwnd = OutputHwnd } })
    ExpectStability("a contradictory callback fails closed",
        Step(RestartStabilityState.Initial, Sample(), callbacks: [contradiction]),
        RestartStabilityVerdict.Failed, "callback-contradicted", 0);
var badTail = c11Active with { Status = 0, Sequence = 12, Qpc = 1_005_000 };
var restoredTail = c11Active with { Sequence = 13, Qpc = 1_006_000 };
ExpectStability("a transient contradiction cannot be hidden by recovery",
    Step(RestartStabilityState.Initial, Sample(), callbacks: [c11Active, badTail, restoredTail],
        latest: restoredTail), RestartStabilityVerdict.Failed, "callback-contradicted", 0);
var secondActive = c11Active with { Sequence = 12, Qpc = 1_005_000 };
ExpectStability("an ordered active tail without a new callback is accepted while waiting",
    Step(RestartStabilityState.Initial, Sample(WindowObservation.Missing(0)),
        callbacks: [c11Active, secondActive]), RestartStabilityVerdict.Continue, "waiting-null", 0);
ExpectStability("a reversed active tail fails closed",
    Step(RestartStabilityState.Initial, Sample(), callbacks: [c11Active, secondActive with { Qpc = 999_999 }]),
    RestartStabilityVerdict.Failed, "callback-unordered", 0);
ExpectStability("a duplicate active tail fails closed",
    Step(RestartStabilityState.Initial, Sample(), callbacks: [c11Active, c11Active]),
    RestartStabilityVerdict.Failed, "callback-unordered", 0);

ExpectStability("dropped evidence fails closed", Step(RestartStabilityState.Initial, Sample(), dropped: 1),
    RestartStabilityVerdict.Failed, "evidence-dropped", 0);
ExpectStability("cancellation fails closed", Step(RestartStabilityState.Initial, Sample(), cancelled: true),
    RestartStabilityVerdict.Failed, "cancelled", 0);
ExpectStability("an interval before the native request fails closed",
    Step(RestartStabilityState.Initial, Sample(), begin: 999_999, end: 1_000_100),
    RestartStabilityVerdict.Failed, "invalid-interval", 0);
ExpectStability("a reversed interval fails closed",
    Step(RestartStabilityState.Initial, Sample(), begin: 1_010_000, end: 1_009_999),
    RestartStabilityVerdict.Failed, "invalid-interval", 0);
ExpectStability("an invalid deadline fails closed",
    Step(RestartStabilityState.Initial, Sample(), deadline: StabilityCallStarted),
    RestartStabilityVerdict.Failed, "invalid-interval", 0);
var firstState = Step(RestartStabilityState.Initial, Sample(), begin: 1_010_000, end: 1_010_100).State;
ExpectStability("a backwards interval fails closed",
    Step(firstState, Sample(), begin: 1_005_000, end: 1_005_100),
    RestartStabilityVerdict.Failed, "invalid-interval", 1);
ExpectStability("samples closer than the minimum separation fail closed",
    Step(firstState, Sample(), begin: 1_109_999, end: 1_110_000),
    RestartStabilityVerdict.Failed, "sample-spacing", 1);
ExpectStability("a sample at the minimum separation counts",
    Step(firstState, Sample(), begin: 1_110_000, end: 1_110_100),
    RestartStabilityVerdict.Continue, "stability-pending", 2);
var resetState = Step(firstState, Sample(WindowObservation.Missing(0)), begin: 1_110_000, end: 1_110_100).State;
ExpectStability("spacing still applies after an unresolved sample",
    Step(resetState, Sample(), begin: 1_105_000, end: 1_105_100),
    RestartStabilityVerdict.Failed, "sample-spacing", 0);
ExpectStability("a sample at the deadline fails closed",
    Step(firstState, Sample(), begin: StabilityDeadline, end: StabilityDeadline),
    RestartStabilityVerdict.Failed, "deadline", 1);
ExpectStability("a sample past the deadline fails closed",
    Step(firstState, Sample(), begin: StabilityDeadline, end: StabilityDeadline + 1),
    RestartStabilityVerdict.Failed, "deadline", 1);
ExpectStability("a third sample just before the deadline confirms",
    Step(new RestartStabilityState(Output(), 2, 3_300_000), Sample(Output()),
        begin: 3_450_000, end: StabilityDeadline - 1),
    RestartStabilityVerdict.Confirmed, "stability-confirmed", 3);
ExpectStability("a null foreground just before the deadline keeps waiting",
    Step(new RestartStabilityState(Output(), 2, 3_300_000), Sample(WindowObservation.Missing(0)),
        begin: 3_450_000, end: StabilityDeadline - 1),
    RestartStabilityVerdict.Continue, "waiting-null", 0);
ExpectStability("an invalid target handle can never be attributed",
    Step(RestartStabilityState.Initial, Sample(WindowObservation.Missing(TargetHwnd))),
    RestartStabilityVerdict.Failed, "unsafe-foreground-identity", 0);
ExpectStability("an invalid console handle can never be attributed",
    Step(RestartStabilityState.Initial, Sample(WindowObservation.Missing(ConsoleHwnd))),
    RestartStabilityVerdict.Failed, "unsafe-foreground-identity", 0);

// F5: the minimum separation uses the probe's integer arithmetic, so a timer
// base that is not an exact multiple of 1000 truncates instead of rounding up.
const int NonDecimalFrequency = 1_193_182;
Check(RestartStabilityObservation.MinimumSeparationQpc(NonDecimalFrequency) == 11_931,
    "C11 minimum separation truncates a non-decimal timer base");
var spacedBase = Step(RestartStabilityState.Initial, Sample(), begin: 1_010_000, end: 1_010_100).State;
ExpectStability("a non-decimal timer base accepts the exact truncated separation",
    Step(spacedBase, Sample(), begin: 1_021_931, end: 1_021_931 + 100, minimumSeparation: 11_931),
    RestartStabilityVerdict.Continue, "stability-pending", 2);
ExpectStability("a non-decimal timer base rejects one tick under the separation",
    Step(spacedBase, Sample(), begin: 1_021_930, end: 1_021_930 + 100, minimumSeparation: 11_931),
    RestartStabilityVerdict.Failed, "sample-spacing", 1);

// F6: spacing applies only to accepted samples. An unresolved sample closer than
// the minimum separation still records a waiting result; the next accepted sample
// is measured from the last accepted sample.
var unresolvedNearSeparation = Step(spacedBase, Sample(WindowObservation.Missing(0)),
    begin: 1_015_000, end: 1_015_100);
ExpectStability("an unresolved sample is not subject to accepted-sample spacing",
    unresolvedNearSeparation, RestartStabilityVerdict.Continue, "waiting-null", 0);
ExpectStability("spacing is measured from the last accepted sample after an unresolved sample",
    Step(unresolvedNearSeparation.State, Sample(), begin: 1_110_000, end: 1_110_100),
    RestartStabilityVerdict.Continue, "stability-pending", 1);
ExpectStability("an accepted sample too close after an unresolved sample fails closed",
    Step(unresolvedNearSeparation.State, Sample(), begin: 1_105_000, end: 1_105_100),
    RestartStabilityVerdict.Failed, "sample-spacing", 0);

Console.WriteLine($"{checks} deterministic probe configuration/scenario and focus/ownership/status checks passed; " +
    "no native calls executed.");
return 0;
