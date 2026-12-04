using System.Globalization;
using System.Text;

namespace OpenLs.Experiments;

/// <summary>
/// Reads the workload-authored steps.csv marker file. The workload keeps the file
/// open for append with <see cref="FileShare.Read"/>, so readers must request
/// <see cref="FileShare.ReadWrite"/>; a read-only share mode causes a sharing
/// violation on Windows while the workload is still running.
/// Only complete, newline-terminated records become markers. A partially written
/// trailing record is reported and ignored so a concurrent append cannot be
/// mistaken for a valid threshold.
/// </summary>
internal static class StepMarkerFile
{
    internal const string Header = "qpc,direction,threshold_fps";
    internal const long MaximumBytes = 1024 * 1024;
    internal const int MaximumMarkers = 4096;

    internal readonly record struct Marker(long Qpc, bool Below, double Threshold);

    internal sealed record Result(Marker[] Markers, bool IncompleteTrailingRecord);

    /// <param name="minimumQpc">Smallest accepted marker; consumers use the recording window start.</param>
    /// <param name="maximumQpc">Largest accepted marker, or null when the window has no upper bound.</param>
    internal static Result Read(string path, long minimumQpc, long? maximumQpc)
    {
        string text = ReadText(path);
        bool incomplete = text.Length > 0 && text[^1] != '\n';
        if (incomplete)
        {
            int newline = text.LastIndexOf('\n');
            text = newline < 0 ? string.Empty : text[..(newline + 1)];
        }

        string[] lines = text.Split('\n');
        int count = lines.Length;
        if (count > 0 && lines[^1].Length == 0) count--;
        if (count is < 2 or > MaximumMarkers + 1 || WithoutCarriageReturn(lines[0]) != Header)
            throw new ArgumentException("Expected step header and 1..4096 workload markers.");

        var markers = new Marker[count - 1];
        for (int i = 0; i < markers.Length; i++)
        {
            string[] parts = WithoutCarriageReturn(lines[i + 1]).Split(',');
            if (parts.Length != 3) throw new ArgumentException("Invalid step marker.");
            if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long qpc) ||
                qpc < minimumQpc || (maximumQpc is long maximum && qpc > maximum) ||
                parts[1] is not ("below" or "above") ||
                !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double threshold) ||
                !double.IsFinite(threshold) || threshold <= 0)
                throw new ArgumentException("Invalid step QPC/direction/threshold.");
            if (i > 0 && qpc <= markers[i - 1].Qpc)
                throw new ArgumentException("Step QPC markers must be strictly ascending.");
            markers[i] = new Marker(qpc, parts[1] == "below", threshold);
        }

        return new Result(markers, incomplete);
    }

    private static string WithoutCarriageReturn(string line) =>
        line.Length > 0 && line[^1] == '\r' ? line[..^1] : line;

    private static string ReadText(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite, 4096, FileOptions.SequentialScan);
        byte[] bytes = new byte[MaximumBytes + 1];
        int offset = 0;
        while (offset < bytes.Length)
        {
            int read = stream.Read(bytes, offset, bytes.Length - offset);
            if (read == 0) break;
            offset += read;
        }

        if (offset > MaximumBytes) throw new ArgumentException("Step file exceeds 1MiB.");
        if (offset < bytes.Length) Array.Resize(ref bytes, offset);

        string text = new UTF8Encoding(false, true).GetString(bytes);
        return text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
    }
}
