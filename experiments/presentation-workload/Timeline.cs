using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PresentationWorkload;

/// <summary>
/// One paced presentation phase. <see cref="Fps"/> 0 means a complete presentation
/// pause: the window keeps its last content and no Present is submitted.
/// A marker is only written for deliberate rate steps, never for short dips/pauses.
/// </summary>
public sealed record Segment(
    double Seconds,
    double Fps,
    string? Name = null,
    string? Marker = null,
    double? ThresholdFps = null)
{
    public bool Paused => Fps <= 0;
}

public sealed record Timeline(string Name, IReadOnlyList<Segment> Segments)
{
    public double TotalSeconds => Segments.Sum(s => s.Seconds);
}

public static class TimelineLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static Timeline Load(string path)
    {
        string json = File.ReadAllText(path);
        Config? config = JsonSerializer.Deserialize<Config>(json, Options)
            ?? throw new ArgumentException("Workload config is empty.");
        if (config.Segments is null || config.Segments.Count == 0)
            throw new ArgumentException("Workload config needs at least one segment.");
        return new Timeline(config.Name ?? Path.GetFileNameWithoutExtension(path), config.Segments);
    }

    public static Timeline Constant(double fps, double seconds, string name = "constant") =>
        new(name, new[] { new Segment(seconds, fps, name) });

    /// <summary>Validates semantics shared by config files and CLI overrides.</summary>
    public static void Validate(Timeline timeline)
    {
        if (timeline.Segments.Count == 0) throw new ArgumentException("At least one segment is required.");
        double total = timeline.TotalSeconds;
        if (!double.IsFinite(total) || total is <= 0 or > 86400)
            throw new ArgumentException("Total duration must be finite and between 0 and 86400 seconds.");
        foreach (var segment in timeline.Segments)
        {
            if (!double.IsFinite(segment.Seconds) || segment.Seconds is <= 0 or > 86400)
                throw new ArgumentException($"Segment '{segment.Name}' has an invalid duration.");
            if (!double.IsFinite(segment.Fps) || segment.Fps is < 0 or > 1000)
                throw new ArgumentException($"Segment '{segment.Name}' has an invalid FPS (0..1000).");
            if (segment.Marker is not (null or "below" or "above"))
                throw new ArgumentException($"Segment '{segment.Name}' marker must be 'below', 'above' or absent.");
            if (segment.Marker is not null &&
                (segment.ThresholdFps is not double threshold || !double.IsFinite(threshold) || threshold is <= 0 or > 1000))
                throw new ArgumentException($"Segment '{segment.Name}' marker requires a finite threshold in (0, 1000].");
            if (segment.Marker is not null && segment.Paused)
                throw new ArgumentException($"Segment '{segment.Name}': a complete pause is not an FPS step and cannot carry a marker.");
        }
    }

    public static string Describe(Timeline timeline)
    {
        var parts = timeline.Segments.Select(s =>
            $"{s.Name ?? "segment"}:{s.Fps.ToString("0.###", CultureInfo.InvariantCulture)}fps/" +
            $"{s.Seconds.ToString("0.###", CultureInfo.InvariantCulture)}s" +
            (s.Marker is null ? "" : $" [mark {s.Marker} {s.ThresholdFps:0.###}]"));
        return string.Join(" | ", parts);
    }

    private sealed record Config(string? Name, List<Segment>? Segments);
}
