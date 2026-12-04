using System.Globalization;
using OpenLs;

namespace NativeFgProbe;

internal sealed record Options(string Dll, nint Hwnd, int Pid, int Capture, string Trial,
    string Output, float TargetA, float TargetB, int MultiplierA, int MultiplierB,
    int DelaySeconds, int BaselineSeconds, int HoldSeconds, int TimeoutSeconds,
    int Gpu, int Display, float Scale, int ScalingType, int Sync, bool Gsync, string FocusPolicy)
{
    public static readonly string[] Trials =
        ["baseline", "noop", "target", "multiplier", "mode", "fg-disable", "fg-enable", "multiplier-one", "restart"];

    public bool AllowEngineOutput => FocusPolicy == "engine-output";

    public static Options Parse(string[] args)
    {
        var values = new Dictionary<string, string>();
        string[] keys = ["dll", "hwnd", "pid", "capture", "trial", "output", "target-a", "target-b",
            "multiplier-a", "multiplier-b", "delay-seconds", "baseline-seconds", "hold-seconds",
            "timeout-seconds", "gpu", "display", "scale", "scaling-type", "sync", "gsync", "focus-policy"];
        for (int i = 0; i < args.Length; i += 2)
        {
            if (!args[i].StartsWith("--") || i + 1 == args.Length ||
                !keys.Contains(args[i][2..]) || !values.TryAdd(args[i][2..], args[i + 1]))
                throw new ArgumentException("Unknown, duplicate, or incomplete option: " + args[i]);
        }
        string Required(string key) => values.TryGetValue(key, out var value) && value.Length > 0
            ? value : throw new ArgumentException("Required: --" + key);
        string Get(string key, string fallback) => values.GetValueOrDefault(key, fallback);
        int Integer(string key, string fallback, int low, int high) =>
            int.TryParse(Get(key, fallback), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n >= low && n <= high
                ? n : throw new ArgumentException($"--{key} must be an integer in [{low}, {high}] (probe limits).");
        float Real(string key, string fallback, float low, float high) =>
            float.TryParse(Get(key, fallback), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) &&
            float.IsFinite(n) && n >= low && n <= high ? n :
                throw new ArgumentException($"--{key} must be finite in [{low}, {high}] (probe limits).");
        string handle = Required("hwnd");
        bool hex = handle.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        if (!long.TryParse(hex ? handle[2..] : handle, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
                CultureInfo.InvariantCulture, out long hwnd) || hwnd <= 0)
            throw new ArgumentException("--hwnd must be a positive decimal or 0x window handle.");
        string trial = Required("trial");
        if (!Trials.Contains(trial)) throw new ArgumentException("--trial: " + string.Join(", ", Trials));
        int capture = Required("capture") switch { "wgc" => 1, "dxgi" => 0, _ => throw new ArgumentException("Use wgc or dxgi.") };
        int scalingType = Get("scaling-type", "off") switch { "off" => 0, "ls1" => 1, _ => throw new ArgumentException("Use off or ls1.") };
        if (!bool.TryParse(Get("gsync", "true"), out bool gsync)) throw new ArgumentException("--gsync: true or false.");
        string focusPolicy = Get("focus-policy", "strict");
        if (focusPolicy is not ("strict" or "engine-output"))
            throw new ArgumentException("--focus-policy: strict or engine-output.");
        var result = new Options(Path.GetFullPath(Required("dll")), (nint)hwnd,
            Integer("pid", "0", 1, int.MaxValue), capture, trial, Path.GetFullPath(Required("output")),
            Real("target-a", "144", 10, 1000), Real("target-b", "120", 10, 1000),
            Integer("multiplier-a", "2", 2, 4), Integer("multiplier-b", "3", 2, 4),
            Integer("delay-seconds", "5", 0, 60), Integer("baseline-seconds", "10", 2, 120),
            Integer("hold-seconds", "10", 2, 120), Integer("timeout-seconds", "180", 20, 600),
            Integer("gpu", "0", 0, 31), Integer("display", "0", 0, 31), Real("scale", "1.5", 1, 4),
            scalingType, Integer("sync", "1", 0, 5), gsync, focusPolicy);
        if (result.TargetA == result.TargetB || result.MultiplierA == result.MultiplierB)
            throw new ArgumentException("A and B values must differ.");
        if (result.TimeoutSeconds < result.DelaySeconds + result.BaselineSeconds + 2 * result.HoldSeconds + 30)
            throw new ArgumentException("Watchdog needs delay + baseline + two holds + 30 seconds for startup/cleanup.");
        return result;
    }
}

// Each submission creates a fresh profile on the STA. No mutable production controller is linked.
internal sealed record Setting(int Type, int Mode, float Multiplier, float Target)
{
    public Profile Profile(Options options)
    {
        var p = OpenLs.Profile.Default();
        p.CaptureApi = options.Capture;
        p.GpuId = options.Gpu;
        p.DisplayId = options.Display;
        p.ScaleFactor = options.Scale;
        p.ScalingType = options.ScalingType;
        p.SyncMode = options.Sync;
        p.Gsync = options.Gsync;
        p.FrameGeneration = Type;
        p.Lsfg3Mode = Mode;
        p.Lsfg2Mode = 0; // Off/on fixed trials must not accidentally change the mode argument.
        p.Lsfg3Multiplier = Multiplier;
        p.Lsfg3Target = Target;
        return p;
    }

    // Exact submitted argument snapshot, including mapping performed by the unchanged Profile.Apply.
    public Dictionary<string, object> Arguments(Options options)
    {
        var p = Profile(options);
        return new()
        {
            ["scalingMode"] = p.ScalingMode, ["scalingFitMode"] = p.ScalingFitMode,
            ["scalingType"] = p.ScalingType, ["scalingSubtype"] = p.ScalingType == 1 ? p.Ls1Type : 0,
            ["scaleFactor"] = p.ScaleFactor, ["resizeBeforeScale"] = p.ResizeBeforeScaling,
            ["sharpness"] = p.ScalingType == 1 ? p.Ls1Sharpness : p.Sharpness, ["vrs"] = p.Vrs,
            ["frameGenerationType"] = p.FrameGeneration, ["frameGenerationSize"] = p.LsfgSize,
            ["frameGenerationMode"] = p.FrameGeneration == 1 ? p.Lsfg3Mode : p.Lsfg2Mode,
            ["frameGenerationMultiplier"] = p.Lsfg3Multiplier, ["frameGenerationTarget"] = p.Lsfg3Target,
            ["frameGenerationFlowScale"] = p.LsfgFlowScale, ["clipCursor"] = p.ClipCursor,
            ["cursorSensitivity"] = p.AdjustCursorSpeed, ["hideCursor"] = p.HideCursor,
            ["scaleCursor"] = p.ScaleCursor, ["syncMode"] = p.SyncMode, ["maxFrameLatency"] = p.MaxFrameLatency,
            ["gsyncSupport"] = p.Gsync, ["hdrSupport"] = p.Hdr, ["captureApi"] = p.CaptureApi,
            ["queueTarget"] = p.QueueTarget, ["drawFps"] = p.DrawFps, ["gpuId"] = p.GpuId,
            ["displayId"] = p.DisplayId, ["captureOffsetLeft"] = p.CropLeft, ["captureOffsetTop"] = p.CropTop,
            ["captureOffsetRight"] = p.CropRight, ["captureOffsetBottom"] = p.CropBottom,
            ["multiDisplayMode"] = p.MultiDisplayMode, ["setupPhase"] = 0
        };
    }
}

internal sealed record Trial(Setting Initial, Setting Changed)
{
    public static Trial Create(Options o)
    {
        var fixedA = new Setting(1, 0, o.MultiplierA, o.TargetA);
        var adaptive = fixedA with { Mode = 1 };
        return o.Trial switch
        {
            "target" => new(adaptive, adaptive with { Target = o.TargetB }),
            "multiplier" => new(fixedA, fixedA with { Multiplier = o.MultiplierB }),
            "mode" => new(fixedA, adaptive),
            "fg-disable" => new(fixedA, fixedA with { Type = 0 }),
            "fg-enable" => new(fixedA with { Type = 0 }, fixedA),
            "multiplier-one" => new(fixedA, fixedA with { Multiplier = 1 }),
            _ => new(fixedA, fixedA)
        };
    }
}
