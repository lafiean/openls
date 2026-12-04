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

Console.WriteLine($"{checks} deterministic probe configuration/scenario and focus/ownership/status checks passed; " +
    "no native calls executed.");
