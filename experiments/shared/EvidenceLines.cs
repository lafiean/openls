namespace OpenLs.Experiments;

/// <summary>
/// Reads a diagnostic text file that a producer still holds open for writing with
/// <see cref="FileShare.Read"/>. Requesting <see cref="FileShare.ReadWrite"/> is
/// required; <see cref="File.ReadLines(string)"/> uses a read-only share mode and
/// fails with a sharing violation while the write handle is open, even when the
/// producer is the same process.
/// </summary>
internal static class EvidenceLines
{
    internal static IEnumerable<string> Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite, 65536, FileOptions.SequentialScan);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line) yield return line;
    }
}
