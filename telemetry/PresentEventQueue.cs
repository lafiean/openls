namespace OpenLs.Telemetry;

public readonly record struct PresentEvent(long Generation, PresentStream Stream, long Timestamp, long CallbackTimestamp = 0);

/// <summary>Bounded single-producer/single-consumer ring. One ETW callback thread, one sampler.
/// Full queues drop the new event; the owner must invalidate measurements on any loss.</summary>
public sealed class PresentEventQueue
{
    private readonly PresentEvent[] _items;
    private long _write, _read, _dropped;
    public PresentEventQueue(int capacity)
    {
        if (capacity is < 16 or > 131072) throw new ArgumentOutOfRangeException(nameof(capacity));
        _items = new PresentEvent[capacity];
    }
    public long Dropped => Volatile.Read(ref _dropped);
    public int Count => (int)Math.Clamp(Volatile.Read(ref _write) - Volatile.Read(ref _read), 0, _items.Length);
    public bool TryWrite(PresentEvent item)
    {
        long write = _write;
        if (write - Volatile.Read(ref _read) >= _items.Length)
        { Interlocked.Increment(ref _dropped); return false; }
        _items[(int)(write % _items.Length)] = item;
        Volatile.Write(ref _write, write + 1);
        return true;
    }
    public bool TryRead(out PresentEvent item)
    {
        long read = _read;
        if (read == Volatile.Read(ref _write)) { item = default; return false; }
        item = _items[(int)(read % _items.Length)];
        Volatile.Write(ref _read, read + 1);
        return true;
    }
}
