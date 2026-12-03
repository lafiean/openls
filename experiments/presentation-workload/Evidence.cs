using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace PresentationWorkload;

/// <summary>
/// Evidence files are append-only and created exclusively. A new run must use a new
/// directory; existing files are never overwritten.
/// </summary>
internal sealed class Evidence : IDisposable
{
    private readonly StreamWriter _presents;
    private readonly StreamWriter _detailed;
    private readonly StreamWriter _steps;
    private readonly StreamWriter _journal;
    private long _lastFlush;

    public string Directory { get; }
    public string PresentsPath { get; }
    public string DetailedPath { get; }
    public string StepsPath { get; }
    public string JournalPath { get; }
    public string InfoPath { get; }
    public long Presents { get; private set; }

    public Evidence(string directory, int pid)
    {
        Directory = Path.GetFullPath(directory);
        System.IO.Directory.CreateDirectory(Directory);
        PresentsPath = Path.Combine(Directory, "presents.csv");
        DetailedPath = Path.Combine(Directory, "presents-detailed.csv");
        StepsPath = Path.Combine(Directory, "steps.csv");
        JournalPath = Path.Combine(Directory, "workload.jsonl");
        InfoPath = Path.Combine(Directory, "workload-info.json");
        _presents = Open(PresentsPath);
        _detailed = Open(DetailedPath);
        _steps = Open(StepsPath);
        _journal = Open(JournalPath);
        _presents.WriteLine("qpc,pid,swapchain");
        _detailed.WriteLine("qpc,pid,swapchain,frame,segment,kind");
        // Exact contract expected by experiments/telemetry-latency --steps.
        _steps.WriteLine("qpc,direction,threshold_fps");
        _lastFlush = Stopwatch.GetTimestamp();
        Write("file_start", new { pid, schema = 1, presents = PresentsPath });
    }

    private static StreamWriter Open(string path) =>
        new(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536))
        { AutoFlush = false };

    public void Write(string kind, object data)
    {
        _journal.WriteLine(JsonSerializer.Serialize(new { kind, utc = DateTimeOffset.UtcNow, qpc = Stopwatch.GetTimestamp(), data }));
        _journal.Flush();
    }

    public void Session(object data) => Write("session", data);

    public void SegmentStart(string name, double fps, double seconds, long qpc)
    {
        Write("segment_start", new { name, fps, seconds, qpc });
        Flush();
    }

    public void Marker(long qpc, string direction, double threshold)
    {
        _steps.WriteLine(FormattableString.Invariant($"{qpc},{direction},{threshold.ToString("R", CultureInfo.InvariantCulture)}"));
        _steps.Flush();
        Write("marker", new { qpc, direction, threshold });
    }

    public void Pause(long qpc, double seconds)
    {
        Write("presentation_pause", new { qpc, seconds });
        Flush();
    }

    public void Present(long qpc, int pid, long frame, string segment)
    {
        string row = FormattableString.Invariant($"{qpc},{pid},0xworkload");
        _presents.WriteLine(row);
        _detailed.WriteLine(FormattableString.Invariant($"{qpc},{pid},0xworkload,{frame},{segment},present"));
        Presents++;
        if (Stopwatch.GetElapsedTime(_lastFlush).TotalMilliseconds >= 200) Flush();
    }

    public void Flush()
    {
        _presents.Flush();
        _detailed.Flush();
        _steps.Flush();
        _journal.Flush();
        _lastFlush = Stopwatch.GetTimestamp();
    }

    public void WriteInfo(object info) =>
        File.WriteAllText(InfoPath, JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }));

    public void Dispose()
    {
        Flush();
        _presents.Dispose();
        _detailed.Dispose();
        _steps.Dispose();
        _journal.Dispose();
    }
}
