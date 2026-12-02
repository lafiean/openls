using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using OpenLs;
using OpenLs.Telemetry;

// External observation only. Referencing the assembly does not run its Main or load Lossless.dll.
// A workload must independently log the actual presentation-pace change on the QPC clock.
if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
{
    Console.Error.WriteLine("Requires Windows x64; managed simulations cannot measure ETW delivery.");
    return 2;
}
try
{
    var values = new Dictionary<string, string>();
    var allowed = new HashSet<string> { "--hwnd", "--seconds", "--csv", "--steps", "--flush-ms", "--drain-ms", "--fast-ms", "--buffer-kb", "--confirmed-delay-ms" };
    for (int i = 0; i < args.Length; i += 2)
    {
        if (i + 1 == args.Length || !allowed.Contains(args[i]) || !values.TryAdd(args[i], args[i + 1]))
            throw new ArgumentException("Expected unique option/value pairs. See docs/TELEMETRY_LATENCY.md.");
    }
    string Required(string key) => values.TryGetValue(key, out string? value) ? value : throw new ArgumentException("Required: " + key);
    int Number(string key, int fallback) => values.TryGetValue(key, out string? value)
        ? int.Parse(value, CultureInfo.InvariantCulture) : fallback;
    long hwnd = long.Parse(Required("--hwnd"), CultureInfo.InvariantCulture);
    int seconds = Number("--seconds", 60);
    if (hwnd <= 0 || seconds is < 1 or > 86400) throw new ArgumentException("HWND must be positive; seconds must be 1..86400.");
    string csv = Path.GetFullPath(Required("--csv"));
    var delivery = new DeliveryOptions(Number("--flush-ms", 20), Number("--drain-ms", 10), Number("--fast-ms", 25),
        BufferKilobytes: Number("--buffer-kb", 64), Diagnostics: true);
    var measurement = new TelemetryOptions(MeasurementDelaySeconds: Number("--confirmed-delay-ms", 1250) / 1000.0);
    delivery.Validate(measurement);
    // Refuse accidental overwrites of diagnostics or workload markers.
    using var file = new FileStream(csv, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536);
    using var writer = new StreamWriter(file);
    writer.WriteLine("read_qpc,fast_publication_qpc,fast_endpoint_qpc,fast_native_fps,fast_status,confirmed_publication_qpc,confirmed_endpoint_qpc,confirmed_short_fps,confirmed_validity,health,reordered,ambiguous,late,pending");
    using var cancel = new CancellationTokenSource();
    ConsoleCancelEventHandler handler = (_, e) => { e.Cancel = true; cancel.Cancel(); };
    Console.CancelKeyPress += handler;
    try
    {
        using var process = Process.GetCurrentProcess();
        long started = Stopwatch.GetTimestamp(), lastPublication = -1, maxWorkingSet = process.WorkingSet64;
        TimeSpan cpu = process.TotalProcessorTime;
        long allocated = GC.GetTotalAllocatedBytes();
        using var trace = new EtwFps(options: measurement, delivery: delivery);
        trace.SetTarget(new IntPtr(hwnd));
        if (!trace.Start()) { Console.Error.WriteLine(trace.StartError); return 3; }
        Console.WriteLine($"Recording QPC frequency={Stopwatch.Frequency}, start={started}, duration={seconds}s; no native engine loaded.");
        bool failed = false;
        while (!cancel.IsCancellationRequested && Stopwatch.GetElapsedTime(started).TotalSeconds < seconds)
        {
            if (cancel.Token.WaitHandle.WaitOne(10)) break;
            var s = trace.Snapshot;
            long now = Stopwatch.GetTimestamp();
            if (s.Provisional is {} fast && fast.PublishedTimestamp != lastPublication)
            {
                lastPublication = fast.PublishedTimestamp;
                static string F(double? value) => value?.ToString("R", CultureInfo.InvariantCulture) ?? "";
                writer.WriteLine(FormattableString.Invariant($"{now},{fast.PublishedTimestamp},{fast.MeasurementTimestamp},{F(fast.Native.PresentsPerSecond)},{fast.Native.Status},{s.PublishedTimestamp},{s.MeasurementTimestamp},{F(s.Short.Native.PresentsPerSecond)},{s.Short.Native.Validity},{s.Health},{fast.ReorderedEvents},{fast.AmbiguousEvents},{fast.LateEvents},{fast.PendingEvents}"));
            }
            if (!trace.Running || s.Health is not (TelemetryHealth.Running or TelemetryHealth.Stopped))
            { failed = true; Console.Error.WriteLine($"Telemetry failed: {s.Health}; {trace.StartError}"); break; }
            process.Refresh();
            maxWorkingSet = Math.Max(maxWorkingSet, process.WorkingSet64);
        }
        var final = trace.Snapshot;
        long recordingEnded = Stopwatch.GetTimestamp();
        trace.Dispose(); // stop writers before extracting histogram percentiles
        if (trace.StartError is {} error) { failed = true; Console.Error.WriteLine(error); }
        writer.Flush();
        double elapsed = Stopwatch.GetElapsedTime(started).TotalSeconds;
        var report = new
        {
            OperatingSystem = RuntimeInformation.OSDescription, Runtime = Environment.Version.ToString(),
            Architecture = RuntimeInformation.ProcessArchitecture.ToString(), QpcFrequency = Stopwatch.Frequency,
            StartQpc = started, EndQpc = Stopwatch.GetTimestamp(), ElapsedSeconds = elapsed,
            RecordingEndQpc = recordingEnded,
            Options = delivery, Measurement = measurement,
            CpuCorePercent = (process.TotalProcessorTime - cpu).TotalSeconds / elapsed * 100,
            PeakSampledWorkingSetBytes = maxWorkingSet, ManagedAllocatedBytes = GC.GetTotalAllocatedBytes() - allocated,
            FinalHealth = final.Health.ToString(), FinalProvisional = final.Provisional,
            CollectionOrShutdownError = trace.StartError,
            Target = final.Target, final.DroppedEvents, final.LostBuffers, trace.RawEvents,
            Diagnostics = trace.Diagnostics!.Report(),
            Note = "Includes diagnostic CSV/read overhead. Publication-to-read is this utility, not an integrated controller. Percentiles are 1ms histogram upper bounds; null means insufficient/overflow evidence."
        };
        string reportPath = csv + ".summary.json";
        using (var reportFile = new FileStream(reportPath, FileMode.CreateNew, FileAccess.Write))
            JsonSerializer.Serialize(reportFile, report, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        if (values.TryGetValue("--steps", out string? steps)) AnalyzeSteps(steps, csv, started, recordingEnded);
        return failed ? 4 : 0;
    }
    finally { Console.CancelKeyPress -= handler; }
}
catch (Exception ex) when (ex is ArgumentException or FormatException or OverflowException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(ex.Message);
    return 2;
}

static void AnalyzeSteps(string stepsFile, string csv, long started, long ended)
{
    // Small, workload-authored marker file, read after recording so the workload can finish it.
    // Format (header mandatory): qpc,direction,threshold_fps ; direction is below or above.
    var info = new FileInfo(stepsFile);
    if (info.Length > 1024 * 1024) throw new ArgumentException("Step file exceeds 1MiB.");
    var lines = File.ReadAllLines(stepsFile);
    if (lines.Length is < 2 or > 4097 || lines[0] != "qpc,direction,threshold_fps")
        throw new ArgumentException("Expected step header and 1..4096 workload markers.");
    var markers = lines.Skip(1).Select(line =>
    {
        var parts = line.Split(',');
        if (parts.Length != 3) throw new ArgumentException("Invalid step marker.");
        long time = long.Parse(parts[0], CultureInfo.InvariantCulture);
        double threshold = double.Parse(parts[2], CultureInfo.InvariantCulture);
        if (time < started || time > ended || !double.IsFinite(threshold) || threshold <= 0 ||
            parts[1] is not ("below" or "above")) throw new ArgumentException("Invalid step QPC/direction/threshold.");
        return (Time: time, Below: parts[1] == "below", Threshold: threshold);
    }).ToArray();
    for (int i = 1; i < markers.Length; i++)
        if (markers[i].Time <= markers[i - 1].Time) throw new ArgumentException("Step QPC markers must be strictly ascending.");
    var fastTrials = markers.Select(m => new ResponseTrial(m.Time, m.Below, m.Threshold, Stopwatch.Frequency)).ToArray();
    var confirmedTrials = markers.Select(m => new ResponseTrial(m.Time, m.Below, m.Threshold, Stopwatch.Frequency)).ToArray();
    foreach (string line in File.ReadLines(csv).Skip(1))
    {
        string[] p = line.Split(',');
        long read = long.Parse(p[0], CultureInfo.InvariantCulture);
        for (int i = 0; i < markers.Length; i++)
        {
            var m = markers[i];
            // Stop at the next actual workload step, rather than crediting a later trial.
            long end = i + 1 < markers.Length ? markers[i + 1].Time : long.MaxValue;
            if (read >= end) continue;
            double? Rate(string rate) => double.TryParse(rate, CultureInfo.InvariantCulture, out double v) ? v : null;
            fastTrials[i].Observe(read, long.Parse(p[2], CultureInfo.InvariantCulture), Rate(p[3]), p[4] == "Available");
            confirmedTrials[i].Observe(read, long.Parse(p[6], CultureInfo.InvariantCulture), Rate(p[7]), p[8] == "Valid");
        }
    }
    var fastDrop = new LatencyHistogram(Stopwatch.Frequency); var confirmedDrop = new LatencyHistogram(Stopwatch.Frequency);
    var fastRecovery = new LatencyHistogram(Stopwatch.Frequency); var confirmedRecovery = new LatencyHistogram(Stopwatch.Frequency);
    for (int i = 0; i < markers.Length; i++)
    {
        if (fastTrials[i].ResponseTicks is long f) (markers[i].Below ? fastDrop : fastRecovery).Record(f);
        if (confirmedTrials[i].ResponseTicks is long c) (markers[i].Below ? confirmedDrop : confirmedRecovery).Record(c);
    }
    var result = new { Markers = markers.Length, FastObserved = fastTrials.Count(x => x.ResponseTicks.HasValue),
        ConfirmedObserved = confirmedTrials.Count(x => x.ResponseTicks.HasValue), FastDropResponse = fastDrop.Read(), ConfirmedDropResponse = confirmedDrop.Read(),
        FastRecoveryResponse = fastRecovery.Read(), ConfirmedRecoveryResponse = confirmedRecovery.Read(),
        Trials = markers.Select((m, i) => new { m.Time, m.Below, m.Threshold,
            FastEligible = fastTrials[i].Eligible, ConfirmedEligible = confirmedTrials[i].Eligible,
            FastMilliseconds = fastTrials[i].ResponseTicks * 1000.0 / Stopwatch.Frequency,
            ConfirmedMilliseconds = confirmedTrials[i].ResponseTicks * 1000.0 / Stopwatch.Frequency }) };
    using var output = new FileStream(csv + ".responses.json", FileMode.CreateNew, FileAccess.Write);
    JsonSerializer.Serialize(output, result, new JsonSerializerOptions { WriteIndented = true });
    Console.WriteLine(JsonSerializer.Serialize(result));
}
