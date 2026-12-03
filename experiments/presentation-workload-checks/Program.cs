using PresentationWorkload;

// Portable validation of workload timeline configs. D3D presentation itself is
// Windows-only and is not exercised here.

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}

string configs = LocateConfigs();
foreach (string path in Directory.GetFiles(configs, "*.json").OrderBy(p => p, StringComparer.Ordinal))
{
    var timeline = TimelineLoader.Load(path);
    TimelineLoader.Validate(timeline);
    Check(timeline.Segments.Count > 0, $"{path}: no segments");
    Check(timeline.TotalSeconds > 0, $"{path}: no duration");
    Check(timeline.Segments.All(s => s.Seconds > 0), $"{path}: non-positive duration");
    Check(timeline.Segments.All(s => s.Fps is >= 0 and <= 1000), $"{path}: FPS out of range");
    Check(timeline.Segments.Where(s => s.Marker is not null).All(s => s.ThresholdFps is > 0), $"{path}: marker without threshold");
    Console.WriteLine($"  {Path.GetFileName(path),-24} {timeline.Segments.Count,2} segments, " +
        $"{timeline.TotalSeconds,7:0.###} s");
}

var drop = TimelineLoader.Load(Path.Combine(configs, "drop-recovery.json"));
var down = drop.Segments.Single(s => s.Marker == "below");
var up = drop.Segments.Single(s => s.Marker == "above");
Check(down.Fps < down.ThresholdFps, "drop marker must describe a downward rate");
Check(up.Fps > up.ThresholdFps, "recovery marker must describe an upward rate");
Check(drop.Segments.Any(s => s.Paused), "drop-recovery config needs a complete pause");
Check(drop.Segments.Any(s => !s.Paused && s.Seconds < 1 && s.Fps < 10), "drop-recovery config needs a short dip");

var ladder = TimelineLoader.Load(Path.Combine(configs, "fps-ladder.json"));
Check(ladder.Segments.Select(s => s.Fps).SequenceEqual(new double[] { 30, 60, 120, 240 }), "fps ladder rates changed");
Check(ladder.Segments.All(s => s.Marker is null), "a pure rate ladder must not emit transition markers");

var baseline = TimelineLoader.Load(Path.Combine(configs, "session-baseline.json"));
Check(baseline.Segments.Count == 1 && baseline.TotalSeconds == 60, "baseline config changed");

var longRun = TimelineLoader.Load(Path.Combine(configs, "long-run-60fps.json"));
Check(longRun.TotalSeconds == 600, "long-run config changed");

var constant = TimelineLoader.Constant(120, 5);
TimelineLoader.Validate(constant);
Check(constant.TotalSeconds == 5 && constant.Segments[0].Fps == 120, "constant timeline invalid");

string temp = Path.Combine(Path.GetTempPath(), "openls-timeline-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try
{
    void Rejects(string json, string message)
    {
        string file = Path.Combine(temp, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, json);
        try
        {
            var timeline = TimelineLoader.Load(file);
            TimelineLoader.Validate(timeline);
        }
        catch (ArgumentException) { passed++; return; }
        throw new Exception("Invalid config accepted: " + message);
    }

    Rejects("{\"segments\":[]}", "empty segments");
    Rejects("{\"segments\":[{\"seconds\":0,\"fps\":60}]}", "zero duration");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":1001}]}", "fps above range");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":-1}]}", "negative fps");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":60,\"marker\":\"sideways\",\"thresholdFps\":45}]}", "unknown marker");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":60,\"marker\":\"below\"}]}", "marker without threshold");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":60,\"marker\":\"below\",\"thresholdFps\":0}]}", "zero threshold");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":0,\"marker\":\"below\",\"thresholdFps\":45}]}", "paused segment with marker");
    Rejects("{\"segments\":[{\"seconds\":90000,\"fps\":60}]}", "duration above range");
}
finally { Directory.Delete(temp, recursive: true); }

Console.WriteLine($"PASS: {passed}");
return 0;

// Works from a source build (tools/win001/configs) and from the packaged
// layout (configs next to the tools folder).
static string LocateConfigs()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        string packaged = Path.Combine(directory.FullName, "configs", "session-baseline.json");
        if (File.Exists(packaged)) return Path.Combine(directory.FullName, "configs");
        string source = Path.Combine(directory.FullName, "tools", "win001", "configs", "session-baseline.json");
        if (File.Exists(source)) return Path.Combine(directory.FullName, "tools", "win001", "configs");
        directory = directory.Parent;
    }
    throw new InvalidOperationException("Workload configs not found (source or packaged layout).");
}
