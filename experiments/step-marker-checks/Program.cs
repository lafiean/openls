using System.Text;
using OpenLs.Experiments;

// Portable regression checks for the shared steps.csv reader used by
// experiments/telemetry-latency (recording-window bounds) and
// experiments/policy-observer (positive QPC, no upper bound).
// Windows share-mode enforcement is exercised only on Windows; the concurrent
// writer/reader case still validates snapshot and partial-record handling here.

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}

string temporary = Path.Combine(Path.GetTempPath(), "openls-step-marker-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temporary);
try
{
    string Write(string name, string content)
    {
        string path = Path.Combine(temporary, name);
        File.WriteAllText(path, content);
        return path;
    }

    void Rejects(string name, string content, string message, long minimum = 1, long? maximum = null)
    {
        string path = Write(name, content);
        try
        {
            StepMarkerFile.Read(path, minimum, maximum);
        }
        catch (ArgumentException)
        {
            passed++;
            return;
        }
        throw new Exception(message + " (accepted)");
    }

    // Complete records in both newline styles and with a UTF-8 BOM.
    var lf = StepMarkerFile.Read(Write("lf.csv", $"{StepMarkerFile.Header}\n100,below,55.5\n200,above,60\n"), 1, null);
    Check(lf.Markers.Length == 2 && !lf.IncompleteTrailingRecord, "LF file must parse two complete markers");
    Check(lf.Markers[0].Qpc == 100 && lf.Markers[0].Below && lf.Markers[0].Threshold == 55.5, "first LF marker changed");
    Check(lf.Markers[1].Qpc == 200 && !lf.Markers[1].Below && lf.Markers[1].Threshold == 60, "second LF marker changed");

    var crlf = StepMarkerFile.Read(Write("crlf.csv", $"{StepMarkerFile.Header}\r\n100,below,55.5\r\n200,above,60\r\n"), 1, null);
    Check(crlf.Markers.Length == 2 && crlf.Markers[1].Threshold == 60, "CRLF file must parse identically");

    var bom = StepMarkerFile.Read(Write("bom.csv", $"\uFEFF{StepMarkerFile.Header}\n100,below,50\n"), 1, null);
    Check(bom.Markers.Length == 1 && bom.Markers[0].Qpc == 100, "UTF-8 BOM must not corrupt the header");

    // A partial trailing record is a live append, not a malformed marker.
    var partial = StepMarkerFile.Read(Write("partial.csv", $"{StepMarkerFile.Header}\n100,below,50\n200,ab"), 1, null);
    Check(partial.Markers.Length == 1 && partial.IncompleteTrailingRecord, "partial trailing record must be ignored");
    var partialCrlf = StepMarkerFile.Read(Write("partial-crlf.csv", $"{StepMarkerFile.Header}\r\n100,below,50\r\n200,above,6\r"), 1, null);
    Check(partialCrlf.Markers.Length == 1 && partialCrlf.IncompleteTrailingRecord, "partial CRLF trailing record must be ignored");

    // Conservative: an unterminated final record is not treated as committed data.
    var unterminated = StepMarkerFile.Read(Write("unterminated.csv", $"{StepMarkerFile.Header}\n100,below,50\n200,above,60"), 1, null);
    Check(unterminated.Markers.Length == 1 && unterminated.IncompleteTrailingRecord, "unterminated final record must be ignored");

    // Fail-closed inputs.
    try
    {
        StepMarkerFile.Read(Path.Combine(temporary, "missing.csv"), 1, null);
        throw new Exception("missing file must fail (accepted)");
    }
    catch (IOException)
    {
        passed++;
    }
    Rejects("empty.csv", string.Empty, "empty file must fail");
    Rejects("header-only.csv", $"{StepMarkerFile.Header}\n", "header without markers must fail");
    Rejects("wrong-header.csv", "qpc,marker,threshold_fps\n100,below,50\n", "wrong header must fail");
    Rejects("only-partial.csv", $"{StepMarkerFile.Header}\n200,ab", "header plus partial record must fail");
    Rejects("field-count.csv", $"{StepMarkerFile.Header}\n100,below\n", "marker with two fields must fail");
    Rejects("direction.csv", $"{StepMarkerFile.Header}\n100,down,50\n", "unknown direction must fail");
    Rejects("threshold-zero.csv", $"{StepMarkerFile.Header}\n100,below,0\n", "non-positive threshold must fail");
    Rejects("threshold-nan.csv", $"{StepMarkerFile.Header}\n100,below,NaN\n", "non-finite threshold must fail");
    Rejects("threshold-text.csv", $"{StepMarkerFile.Header}\n100,below,fast\n", "non-numeric threshold must fail");
    Rejects("qpc-text.csv", $"{StepMarkerFile.Header}\nstart,below,50\n", "non-numeric QPC must fail");
    Rejects("qpc-overflow.csv", $"{StepMarkerFile.Header}\n99999999999999999999,below,50\n", "overflowing QPC must fail");
    Rejects("unordered.csv", $"{StepMarkerFile.Header}\n200,above,60\n100,below,50\n", "descending markers must fail");
    Rejects("duplicate.csv", $"{StepMarkerFile.Header}\n100,below,50\n100,above,60\n", "duplicate markers must fail");

    // telemetry-latency contract: every marker must lie inside the recording window.
    string windowed = $"{StepMarkerFile.Header}\n100,below,50\n200,above,60\n";
    Check(StepMarkerFile.Read(Write("windowed.csv", windowed), 100, 200).Markers.Length == 2, "in-window markers must pass");
    Rejects("before-window.csv", windowed, "marker before the recording start must fail", minimum: 101);
    Rejects("after-window.csv", windowed, "marker after the recording end must fail", maximum: 199);

    // policy-observer contract: QPC must be positive, with no upper bound.
    Rejects("zero-qpc.csv", $"{StepMarkerFile.Header}\n0,below,50\n", "zero QPC must fail");
    Check(StepMarkerFile.Read(Write("policy.csv", $"{StepMarkerFile.Header}\n1,below,50\n{int.MaxValue},above,60\n"), 1, null).Markers.Length == 2,
        "positive unbounded QPC must pass the observer contract");

    // Limits.
    var capped = new StringBuilder(StepMarkerFile.Header + "\n");
    for (int i = 1; i <= 4096; i++) capped.Append(i).Append(",below,50\n");
    Check(StepMarkerFile.Read(Write("maximum.csv", capped.ToString()), 1, null).Markers.Length == 4096, "4096 markers must be accepted");
    capped.Append("4097,below,50\n");
    Rejects("too-many.csv", capped.ToString(), "4097 markers must fail");
    string oversized = StepMarkerFile.Header + "\n" + new string(' ', 1024 * 1024);
    Rejects("oversized.csv", oversized, "file over 1MiB must fail");

    // The workload holds steps.csv open with FileShare.Read for the whole run.
    // The reader must request FileShare.ReadWrite; File.ReadAllLines fails here on Windows.
    string live = Path.Combine(temporary, "live.csv");
    using (var stream = new FileStream(live, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536))
    using (var writer = new StreamWriter(stream) { AutoFlush = false })
    {
        writer.WriteLine(StepMarkerFile.Header);
        writer.WriteLine("100,below,50");
        writer.Flush();
        var first = StepMarkerFile.Read(live, 1, null);
        Check(first.Markers.Length == 1 && !first.IncompleteTrailingRecord, "live reader must coexist with the open writer");

        writer.WriteLine("200,above,60");
        writer.Flush();
        var second = StepMarkerFile.Read(live, 1, null);
        Check(second.Markers.Length == 2, "live reader must observe a later flushed marker");

        writer.Write("300,below,5");
        writer.Flush();
        var interrupted = StepMarkerFile.Read(live, 1, null);
        Check(interrupted.Markers.Length == 2 && interrupted.IncompleteTrailingRecord, "live partial append must be ignored");

        writer.Write("0" + writer.NewLine);
        writer.Flush();
        var completed = StepMarkerFile.Read(live, 1, null);
        Check(completed.Markers.Length == 3 && !completed.IncompleteTrailingRecord, "completed append must be observed");
        Check(completed.Markers[2].Threshold == 50, "completed record must be parsed after the partial snapshot");
    }

    // Both consumers re-read their own CSV while this process still holds the write
    // handle open. File.ReadLines would fail on Windows for the same reason.
    string evidence = Path.Combine(temporary, "evidence.csv");
    using (var stream = new FileStream(evidence, FileMode.CreateNew, FileAccess.Write, FileShare.Read, 65536))
    using (var writer = new StreamWriter(stream) { AutoFlush = false })
    {
        writer.WriteLine("read_qpc,fast_native_fps");
        writer.WriteLine("100,60");
        writer.Flush();
        Check(EvidenceLines.Read(evidence).Count() == 2, "self-read must coexist with the open writer");
        writer.WriteLine("200,120");
        writer.Flush();
        Check(EvidenceLines.Read(evidence).Last() == "200,120", "self-read must observe a later flushed row");
    }

    Console.WriteLine($"PASS: {passed}");
    return 0;
}
finally
{
    Directory.Delete(temporary, true);
}
