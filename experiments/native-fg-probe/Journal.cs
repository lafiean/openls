using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Channels;

namespace NativeFgProbe;

internal sealed class Journal : IDisposable
{
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private readonly Channel<object> queue = Channel.CreateBounded<object>(new BoundedChannelOptions(8192)
        { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Task writer;
    private long dropped;

    public Journal(string path)
    {
        var stream = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            { AutoFlush = true };
        writer = Task.Run(async () =>
        {
            using (stream)
            {
                await foreach (var entry in queue.Reader.ReadAllAsync())
                    await stream.WriteLineAsync(JsonSerializer.Serialize(entry));
                await stream.WriteLineAsync(JsonSerializer.Serialize(new { kind = "journal_end", droppedRecords = dropped }));
            }
        });
    }

    // No disk I/O, serialization, or native control work on a callback thread.
    public void Add(string kind, object? data = null)
    {
        if (!queue.Writer.TryWrite(new
        {
            kind, qpc = Stopwatch.GetTimestamp(), utc = DateTimeOffset.UtcNow,
            managedThread = Environment.CurrentManagedThreadId, nativeThread = GetCurrentThreadId(), data
        })) Interlocked.Increment(ref dropped);
    }

    public long DroppedRecords => Interlocked.Read(ref dropped);

    public void Check() { if (writer.IsFaulted) writer.GetAwaiter().GetResult(); }
    public void Dispose()
    {
        queue.Writer.TryComplete();
        writer.GetAwaiter().GetResult();
    }
}
