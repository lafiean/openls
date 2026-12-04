using NativeFgProbe;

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

// C10 uses a separate diagnostic classifier. Its terminal focus observation
// never means that the failed trial can resume.
var c10Target = Window(TargetHwnd, TargetPid);
var c10Active = Ordered(2, 0, TargetHwnd);
FocusObservation C10(WindowObservation? foreground = null) =>
    Settling(foreground: foreground) with { Callback = c10Active };
RestartFocusStep Diagnostic(FocusObservation? focus = null, CallbackObservation[]? callbacks = null,
    long watermark = 11, long begin = 1090, long end = 1100, long deadlineQpc = 1250,
    long dropped = 0, bool cancelled = false, bool output = false) =>
    RestartFocusObservation.Evaluate(focus ?? C10(), c10Target, callbacks ?? [c10Active],
        10, watermark, 1000, begin, end, deadlineQpc, dropped, cancelled, output);
void DiagnosticCode(string name, RestartFocusStep decision, string code, bool terminal = true) =>
    Check(decision.Code == code && decision.Terminal == terminal,
        $"{name}: expected {code}/{terminal}, got {decision}");
DiagnosticCode("actual NULL waits", Diagnostic(), "waiting-null", false);
var staleOutput = WindowObservation.Missing(OutputHwnd);
DiagnosticCode("invalid nonzero waits without output attribution", Diagnostic(C10(staleOutput)),
    "waiting-invalid-nonzero", false);
Check(Diagnostic(C10(staleOutput)).ForegroundKind == "invalid-nonzero" &&
    Diagnostic().ForegroundKind == "null", "C10 raw NULL and stale nonzero remain distinct");
DiagnosticCode("target recovery is diagnostic terminal", Diagnostic(C10(c10Target)), "focus-observed");
DiagnosticCode("output strict rejection", Diagnostic(C10(Window(OutputHwnd, ProbePid))), "foreground-rejected");
DiagnosticCode("policy verified output observed", Diagnostic(C10(Window(OutputHwnd, ProbePid)), output: true),
    "focus-observed");
DiagnosticCode("strict output with engine resolving output", Diagnostic(C10(Window(OutputHwnd, ProbePid)) with {
    EngineForeground = Window(OutputHwnd, ProbePid) }), "foreground-rejected");
DiagnosticCode("interval predates native request", Diagnostic(begin: 999), "invalid-interval");
DiagnosticCode("null timeout", Diagnostic(end: 1250), "deadline");
DiagnosticCode("stale timeout", Diagnostic(C10(staleOutput), end: 1251), "deadline");
DiagnosticCode("target at exact deadline is too late", Diagnostic(C10(c10Target), end: 1250), "deadline");
DiagnosticCode("target just before deadline", Diagnostic(C10(c10Target), end: 1249), "focus-observed");
DiagnosticCode("NULL just before deadline", Diagnostic(end: 1249), "waiting-null", false);
DiagnosticCode("cancel", Diagnostic(cancelled: true), "cancelled");
DiagnosticCode("overflow", Diagnostic(dropped: 1), "evidence-dropped");
DiagnosticCode("reversed interval", Diagnostic(begin: 1101), "invalid-interval");
DiagnosticCode("invalid deadline", Diagnostic(deadlineQpc: 1000), "invalid-interval");
foreach (var replacement in new[] { WindowObservation.Missing(TargetHwnd),
    c10Target with { Pid = 9999 }, c10Target with { ClassName = "replacement" },
    c10Target with { RootHwnd = 123 }, c10Target with { RootOwnerHwnd = 123 },
    c10Target with { IsVisible = false }, c10Target with { Hwnd = 123 } })
    DiagnosticCode("target replacement or unsafe identity", Diagnostic(C10() with { Target = replacement }),
        "target-identity-changed");
DiagnosticCode("engine error", Diagnostic(C10() with { EngineError = "query error" }), "engine-error-or-missing");
DiagnosticCode("engine missing", Diagnostic(C10() with { EngineForeground = null }), "engine-error-or-missing");
DiagnosticCode("engine identity reuse", Diagnostic(C10() with {
    EngineForeground = c10Target with { ClassName = "replacement" } }), "engine-identity-mismatch");
DiagnosticCode("engine mismatch", Diagnostic(C10() with { EngineForeground = Window(9999, 1234) }),
    "engine-identity-mismatch");
foreach (var foreground in new[] { Window(9999, 1234), Window(ConsoleHwnd, ProbePid),
    Window(OutputHwnd, ProbePid, visible: false), Window(OutputHwnd, ProbePid, topLevel: false),
    Window(3333, TargetPid) })
    DiagnosticCode("unrelated or unsafe foreground", Diagnostic(C10(foreground), output: true), "foreground-rejected");
DiagnosticCode("invalid target foreground", Diagnostic(C10(WindowObservation.Missing(TargetHwnd))),
    "unsafe-foreground-identity");
DiagnosticCode("invalid console foreground", Diagnostic(C10(WindowObservation.Missing(ConsoleHwnd))),
    "unsafe-foreground-identity");
DiagnosticCode("no callbacks", Diagnostic(callbacks: []), "callback-incomplete");
DiagnosticCode("incomplete publication", Diagnostic(watermark: 12), "callback-incomplete");
DiagnosticCode("stale callback", Diagnostic(callbacks: [c10Active with { Sequence = 10 }]), "callback-unordered");
DiagnosticCode("sequence gap", Diagnostic(callbacks: [c10Active with { Sequence = 12 }]), "callback-unordered");
DiagnosticCode("pre-request callback", Diagnostic(callbacks: [c10Active with { Qpc = 999 }]), "callback-unordered");
DiagnosticCode("callback outside interval", Diagnostic(callbacks: [c10Active with { Qpc = 1101 }]), "callback-unordered");
foreach (var bad in new[] { c10Active with { Status = 0 }, c10Active with { Status = 1 },
    c10Active with { Error = 3 }, c10Active with { Hwnd = OutputHwnd } })
{
    DiagnosticCode("contradictory first callback", Diagnostic(callbacks: [bad]), "callback-contradicted");
    var tail = bad with { Sequence = 12, Qpc = 1020 };
    var restored = c10Active with { Sequence = 13, Qpc = 1030 };
    DiagnosticCode("transient contradiction cannot be hidden by recovery", Diagnostic(
        C10() with { Callback = restored }, [c10Active, tail, restored], watermark: 13), "callback-contradicted");
}
var secondActive = c10Active with { Sequence = 12, Qpc = 1020 };
DiagnosticCode("ordered active tail", Diagnostic(C10() with { Callback = secondActive },
    [c10Active, secondActive], watermark: 12), "waiting-null", false);
DiagnosticCode("reversed tail", Diagnostic(callbacks: [c10Active, secondActive with { Qpc = 1005 }], watermark: 12),
    "callback-unordered");
DiagnosticCode("duplicate tail", Diagnostic(callbacks: [c10Active, c10Active]), "callback-unordered");
ExpectActivate("C10 engagement gap rejected before focus", Evidence(ActivateIntent.Engage, true,
    after: Ordered(2, 0, TargetHwnd, 1010, 12)), false, "active-callback-stale");
ExpectActivate("C10 stop tail gap rejected", Evidence(ActivateIntent.Disengage, false,
    late: [Ordered(0, 0, 0, 1020, 13)]), false, "stop-callback-unordered");

Console.WriteLine($"{checks} deterministic probe configuration/scenario and focus/ownership/status checks passed; " +
    "no native calls executed.");
