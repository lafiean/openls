using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using OpenLs;
using OpenLs.Policy;
using OpenLs.Telemetry;

// Observational evaluation of the reconciled managed policy against real Windows
// telemetry. It never loads Lossless.dll, submits profiles, or actuates anything:
// the CSV records DESIRED decisions, not engine behavior.
if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
{
    Console.Error.WriteLine("policy-observer requires Windows x64; it reads a real ETW trace and cannot run a simulation here.");
    return 2;
}

try
{
    var values = new Dictionary<string, string>(StringComparer.Ordinal);
    var allowed = new HashSet<string>(StringComparer.Ordinal)
    {
        "--hwnd", "--seconds", "--csv", "--steps", "--flush-ms", "--drain-ms", "--fast-ms", "--buffer-kb",
        "--confirmed-delay-ms", "--provisional-age-ms", "--measurement-age-ms", "--target-fps", "--min-native-fps",
        "--max-multiplier", "--recovery-seconds", "--dwell-seconds", "--recovery-gap-ms", "--evaluate-ms", "--window"
    };
    for (int i = 0; i < args.Length; i += 2)
    {
        if (i + 1 == args.Length || !allowed.Contains(args[i]) || !values.TryAdd(args[i], args[i + 1]))
            throw new ArgumentException("Expected unique option/value pairs. See docs/reference/WIN001_TOOLKIT.md.");
    }

    string Required(string key) => values.TryGetValue(key, out string? value) ? value
        : throw new ArgumentException("Required: " + key);
    double Number(string key, double fallback)
    {
        if (!values.TryGetValue(key, out string? text)) return fallback;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
            throw new ArgumentException($"{key} must be a finite number.");
        return value;
    }
    int Integer(string key, int fallback)
    {
        if (!values.TryGetValue(key, out string? text)) return fallback;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            throw new ArgumentException($"{key} must be an integer.");
        return value;
    }

    long hwnd = long.Parse(Required("--hwnd"), CultureInfo.InvariantCulture);
    int seconds = Integer("--seconds", 120);
    if (hwnd <= 0 || seconds is < 1 or > 86400) throw new ArgumentException("HWND must be positive; seconds must be 1..86400.");
    string csv = Path.GetFullPath(Required("--csv"));
    int confirmedDelay = Integer("--confirmed-delay-ms", 1250);
    var measurement = new TelemetryOptions(
        ShortSeconds: .25, MediumSeconds: .5, LongSeconds: 1, SnapshotSeconds: .1, StaleSeconds: 2,
        MeasurementDelaySeconds: confirmedDelay / 1000.0);
    measurement.Validate();
    var delivery = new DeliveryOptions(
        ExplicitFlushMilliseconds: Integer("--flush-ms", 20), DrainMilliseconds: Integer("--drain-ms", 10),
        ProvisionalPublishMilliseconds: Integer("--fast-ms", 25), MaximumDeliverySeconds: .1,
        BufferKilobytes: Integer("--buffer-kb", 64), Diagnostics: true);
    delivery.Validate(measurement);
    double minimumAge = measurement.MeasurementDelaySeconds + measurement.SnapshotSeconds;
    double maximumAge = Number("--measurement-age-ms", Math.Max(500, minimumAge * 1000 + 50)) / 1000.0;
    double provisionalAge = Number("--provisional-age-ms", 100) / 1000.0;
    var window = (values.TryGetValue("--window", out string? selected) ? selected : "short") switch
    {
        "short" => AveragingWindow.Short,
        "medium" => AveragingWindow.Medium,
        "long" => AveragingWindow.Long,
        _ => throw new ArgumentException("--window must be short, medium or long.")
    };
    var settings = new PolicySettings(measurement, maximumAge, provisionalAge,
        TargetFps: Number("--target-fps", 144),
        MaximumEffectiveMultiplier: Number("--max-multiplier", 2),
        MinimumNativeFps: Number("--min-native-fps", 40),
        RecoverySeconds: Number("--recovery-seconds", .3),
        MinimumDwellSeconds: Number("--dwell-seconds", 0),
        MaximumRecoveryGapSeconds: Number("--recovery-gap-ms", 200) / 1000.0,
        Window: window);
    settings.Validate();
    int evaluateMs = Integer("--evaluate-ms", 25);
    if (evaluateMs is < 10 or > 1000) throw new ArgumentException("--evaluate-ms must be 10..1000.");

    using var output = new FileStream(csv, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536);
    using var writer = new StreamWriter(output);
    writer.WriteLine("read_qpc,read_utc,published_qpc,measurement_qpc,health,target_generation,native_pid,output_pid," +
        "mode,reason,requested_output_fps,confirmed_short_fps,confirmed_status,output_fps,effective_ratio," +
        "fast_publication_qpc,fast_native_fps,fast_status,measurement_suitable,provisional_fresh,provisional_protective," +
        "endpoint_age_ms,oldest_evidence_age_ms,last_event_age_ms,rejected,dropped,lost_buffers");

    using var cancel = new CancellationTokenSource();
    ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancel.Cancel(); };
    Console.CancelKeyPress += handler;
    try
    {
        using var trace = new EtwFps(options: measurement, delivery: delivery);
        trace.SetTarget(new IntPtr(hwnd));
        if (!trace.Start()) { Console.Error.WriteLine(trace.StartError); return 3; }
        Console.WriteLine($"Policy observer (desired decisions only; no native calls). QPC frequency={Stopwatch.Frequency}," +
            $" duration={seconds}s, holdback={confirmedDelay}ms, flush={delivery.ExplicitFlushMilliseconds}ms.");

        long started = Stopwatch.GetTimestamp();
        using var process = Process.GetCurrentProcess();
        TimeSpan cpuAtStart = process.TotalProcessorTime;
        long allocatedAtStart = GC.GetTotalAllocatedBytes();
        long maxWorkingSet = process.WorkingSet64;
        var clock = new StopwatchClock();
        var state = new PolicyState();
        var transitions = new List<object>();
        PolicyMode? previousMode = null;
        double? previousRequested = null;
        long evaluations = 0, unsuitable = 0, protective = 0, generation = 0;
        bool failed = false;
        bool cancelled = false;
        string? previousTarget = null;

        while (!cancel.IsCancellationRequested && Stopwatch.GetElapsedTime(started).TotalSeconds < seconds)
        {
            long tickStart = Stopwatch.GetTimestamp();
            var snapshot = trace.Snapshot;
            var decision = ResponsivenessPolicy.Evaluate(settings, state, snapshot, clock, UserIntent.Running, snapshot.Target);
            state = decision.State;
            evaluations++;
            if (evaluations % 25 == 0)
            {
                process.Refresh();
                maxWorkingSet = Math.Max(maxWorkingSet, process.WorkingSet64);
            }
            if (!decision.Measurement.Suitable) unsuitable++;
            if (decision.Reason == PolicyReason.ProvisionalProtection) protective++;
            if (decision.State.Mode == PolicyMode.Generating) generation++;

            string targetKey = snapshot.Target is { } target
                ? $"{target.Generation}:{target.Native.Pid}:{target.Output.Pid}" : "none";
            if (previousTarget is not null && previousTarget != targetKey)
                transitions.Add(new { read = clock.Timestamp, kind = "target_replacement", from = previousTarget, to = targetKey });
            previousTarget = targetKey;

            if (previousMode != decision.State.Mode || previousRequested != decision.RequestedOutputFps)
            {
                transitions.Add(new
                {
                    read = clock.Timestamp, kind = "desired_change", from = previousMode?.ToString(),
                    to = decision.State.Mode.ToString(), reason = decision.Reason.ToString(),
                    requestedOutputFps = decision.RequestedOutputFps,
                    confirmedNativeFps = snapshot.Short.Native.PresentsPerSecond,
                    provisionalNativeFps = snapshot.Provisional?.Native.PresentsPerSecond
                });
                previousMode = decision.State.Mode;
                previousRequested = decision.RequestedOutputFps;
            }

            static string F(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
            var shortWindow = snapshot.Short;
            string[] fields =
            [
                clock.Timestamp.ToString(CultureInfo.InvariantCulture),
                DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                snapshot.PublishedTimestamp.ToString(CultureInfo.InvariantCulture),
                snapshot.MeasurementTimestamp.ToString(CultureInfo.InvariantCulture),
                snapshot.Health.ToString(),
                snapshot.Target?.Generation.ToString(CultureInfo.InvariantCulture) ?? "",
                snapshot.Target?.Native.Pid.ToString(CultureInfo.InvariantCulture) ?? "",
                snapshot.Target?.Output.Pid.ToString(CultureInfo.InvariantCulture) ?? "",
                decision.State.Mode.ToString(),
                decision.Reason.ToString(),
                F(decision.RequestedOutputFps),
                F(shortWindow.Native.PresentsPerSecond),
                shortWindow.Native.Validity.ToString(),
                F(shortWindow.Output.PresentsPerSecond),
                F(shortWindow.EffectiveRatio),
                snapshot.Provisional?.PublishedTimestamp.ToString(CultureInfo.InvariantCulture) ?? "",
                F(snapshot.Provisional?.Native.PresentsPerSecond),
                snapshot.Provisional?.Native.Status.ToString() ?? "",
                decision.Measurement.Suitable.ToString(),
                decision.Measurement.ProvisionalFresh.ToString(),
                decision.Measurement.ProvisionalProtective.ToString(),
                F(decision.Measurement.EndpointAgeSeconds * 1000),
                F(decision.Measurement.OldestEvidenceAgeSeconds * 1000),
                F(decision.Measurement.LastEventAgeSeconds * 1000),
                snapshot.RejectedEvents.ToString(CultureInfo.InvariantCulture),
                snapshot.DroppedEvents.ToString(CultureInfo.InvariantCulture),
                snapshot.LostBuffers.ToString(CultureInfo.InvariantCulture)
            ];
            writer.WriteLine(string.Join(',', fields));

            if (!trace.Running || snapshot.Health is not (TelemetryHealth.Running or TelemetryHealth.Stopped))
            {
                failed = true;
                Console.Error.WriteLine($"Telemetry failed: {snapshot.Health}; {trace.StartError}");
                break;
            }
            double elapsedMs = Stopwatch.GetElapsedTime(tickStart).TotalMilliseconds;
            int wait = Math.Max(1, evaluateMs - (int)elapsedMs);
            if (cancel.Token.WaitHandle.WaitOne(wait)) { cancelled = true; break; }
        }
        if (cancel.IsCancellationRequested) cancelled = true;

        long ended = Stopwatch.GetTimestamp();
        var final = trace.Snapshot;
        trace.Dispose();
        writer.Flush();

        object? responses = null;
        if (values.TryGetValue("--steps", out string? stepsPath))
            responses = AnalyzeDesiredResponses(stepsPath, csv, settings, window);
        Console.WriteLine(JsonSerializer.Serialize(responses));

        var diagnostics = trace.Diagnostics?.Report();
        var report = new
        {
            Schema = 1,
            Kind = "managed-policy-desired-decision-observation",
            StartedQpc = started, EndedQpc = ended, ElapsedSeconds = Stopwatch.GetElapsedTime(started, ended).TotalSeconds,
            OperatingSystem = RuntimeInformation.OSDescription, Runtime = Environment.Version.ToString(),
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(), QpcFrequency = Stopwatch.Frequency,
            Measurement = measurement, Delivery = delivery, Policy = settings, SettingsWindow = window.ToString(),
            EvaluateMilliseconds = evaluateMs,
            CpuCorePercent = (process.TotalProcessorTime - cpuAtStart).TotalSeconds /
                Math.Max(.001, Stopwatch.GetElapsedTime(started, ended).TotalSeconds) * 100,
            PeakSampledWorkingSetBytes = maxWorkingSet,
            ManagedAllocatedBytes = GC.GetTotalAllocatedBytes() - allocatedAtStart,
            Evaluations = evaluations, UnsuitableEvaluations = unsuitable, ProtectiveDecisions = protective,
            GenerationDecisions = generation,
            FinalHealth = final.Health.ToString(), Cancelled = cancelled,
            CollectionOrShutdownError = trace.StartError,
            DesiredTransitions = transitions,
            Diagnostics = diagnostics,
            ActualEngineBehavior = "not observed: this utility submits no settings and loads no engine. Compare desired decisions with separately observed output present rate, content and callbacks.",
            Labels = new
            {
                desired = "policy decision (what the controller would want)",
                actual = "native engine behavior (unknown here)",
                provisional = "independent lower-confidence protection-only input",
                confirmed = $"measurement delayed by the structural {confirmedDelay} ms holdback"
            }
        };
        string reportPath = csv + ".summary.json";
        using (var reportFile = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write))
            JsonSerializer.Serialize(reportFile, report, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return failed ? 4 : 0;
    }
    finally { Console.CancelKeyPress -= handler; }
}
catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

static object AnalyzeDesiredResponses(string stepsPath, string csv, PolicySettings settings, AveragingWindow window)
{
    var info = new FileInfo(stepsPath);
    if (info.Length > 1024 * 1024) throw new ArgumentException("Step file exceeds 1MiB.");
    string[] lines = File.ReadAllLines(stepsPath);
    if (lines.Length is < 2 or > 4097 || lines[0] != "qpc,direction,threshold_fps")
        throw new ArgumentException("Expected step header and 1..4096 workload markers.");
    var markers = lines.Skip(1).Select(line =>
    {
        string[] parts = line.Split(',');
        if (parts.Length != 3) throw new ArgumentException("Invalid step marker.");
        long qpc = long.Parse(parts[0], CultureInfo.InvariantCulture);
        if (qpc <= 0 || parts[1] is not ("below" or "above") ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double threshold) ||
            !double.IsFinite(threshold) || threshold <= 0)
            throw new ArgumentException("Invalid step QPC/direction/threshold.");
        return (Qpc: qpc, Below: parts[1] == "below", Threshold: threshold);
    }).ToArray();
    for (int i = 1; i < markers.Length; i++)
        if (markers[i].Qpc <= markers[i - 1].Qpc) throw new ArgumentException("Step markers must be strictly ascending.");

    // Read back only the desired-decision columns this utility wrote; no engine evidence is inferred.
    var rows = new List<(long Read, string Mode, string Reason, double? Requested, double? Confirmed, double? Provisional)>();
    foreach (string line in File.ReadLines(csv).Skip(1))
    {
        string[] p = line.Split(',');
        if (p.Length < 18) throw new ArgumentException("Unexpected observer CSV shape.");
        double? Parse(string text) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;
        rows.Add((long.Parse(p[0], CultureInfo.InvariantCulture), p[8], p[9], Parse(p[10]), Parse(p[11]), Parse(p[16])));
    }

    var trials = markers.Select(marker =>
    {
        int start = rows.FindIndex(r => r.Read >= marker.Qpc);
        if (start < 0) return new { marker.Qpc, marker.Below, marker.Threshold, Eligible = false, PriorMode = (string?)null, PriorConfirmed = (double?)null, LatencyMs = (double?)null, Reason = "no observation after marker", ConfirmedAtMarker = (double?)null, ProvisionalAtMarker = (double?)null };
        int end = Array.FindIndex(markers, m => m.Qpc > marker.Qpc);
        long endQpc = end < 0 ? rows[^1].Read : markers[end].Qpc;
        int stop = rows.FindIndex(start, r => r.Read >= endQpc);
        if (stop < 0) stop = rows.Count;
        string expected = marker.Below ? PolicyMode.Bypassed.ToString() : PolicyMode.Generating.ToString();
        // A response needs a fresh pre-step sample on the other side of the threshold;
        // an already-bypassed or already-generating state is not a response.
        int priorIndex = start - 1;
        string? priorMode = priorIndex >= 0 ? rows[priorIndex].Mode : null;
        double? priorConfirmed = priorIndex >= 0 ? rows[priorIndex].Confirmed : null;
        bool priorEligible = priorMode is not null && priorMode != expected &&
            priorConfirmed is double previous && (marker.Below ? previous > marker.Threshold : previous < marker.Threshold);
        int hit = rows.FindIndex(start, r => r.Read < endQpc && r.Mode == expected);
        bool eligible = priorEligible && hit >= start && hit < stop;
        return new
        {
            marker.Qpc,
            marker.Below,
            marker.Threshold,
            Eligible = eligible,
            PriorMode = priorMode,
            PriorConfirmed = priorConfirmed,
            LatencyMs = eligible ? (rows[hit].Read - marker.Qpc) * 1000.0 / Stopwatch.Frequency : (double?)null,
            Reason = eligible ? rows[hit].Reason
                : !priorEligible ? "no fresh pre-step confirmed rate on the other side of the threshold"
                : $"no desired {expected} decision before the next marker",
            ConfirmedAtMarker = rows[start].Confirmed,
            ProvisionalAtMarker = rows[start].Provisional
        };
    }).ToArray();

    var eligible = trials.Where(t => t.Eligible && t.LatencyMs.HasValue).Select(t => t.LatencyMs!.Value).OrderBy(v => v).ToArray();
    double? Percentile(double fraction) => eligible.Length == 0 ? null
        : eligible[Math.Max(0, (int)Math.Ceiling(eligible.Length * fraction) - 1)];
    var result = new
    {
        Schema = 1,
        Kind = "desired-policy-response-to-workload-steps",
        Note = "Latency is marker->desired decision (including telemetry delivery), not native actuation. Desired is not engine behavior.",
        Settings = settings, Window = window.ToString(),
        Markers = markers.Length, Eligible = eligible.Length,
        DesiredResponse = new
        {
            Count = eligible.Length, MinimumMs = eligible.Length == 0 ? (double?)null : eligible.Min(),
            MedianMs = Percentile(.5), P95Ms = Percentile(.95), P99Ms = Percentile(.99),
            MaximumMs = eligible.Length == 0 ? (double?)null : eligible.Max()
        },
        Trials = trials
    };
    string path = csv + ".desired-responses.json";
    using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
    JsonSerializer.Serialize(file, result, new JsonSerializerOptions { WriteIndented = true });
    return result;
}
