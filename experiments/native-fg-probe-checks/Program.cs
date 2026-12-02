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
Check(Options.Parse(Args("mode", "--scaling-type", "ls1")).ScalingType == 1, "LS1 profile selection failed");
Console.WriteLine($"{checks} deterministic probe configuration/scenario checks passed; no native calls executed.");
