namespace HexVoiceAssistant;

/// <summary>
/// Tiny TTL cache for the System dashboard's expensive, slowly changing reads (hardware/OS facts, GPU registry
/// list). The clock is injectable so TTL expiry and forced refresh are unit-testable; Get(factory, force:true)
/// bypasses any cached value (manual Refresh now) and Invalidate() drops it (all-cache invalidation).
/// </summary>
internal sealed class TimedCache<T> where T : class
{
    private readonly double _ttlMs;
    private readonly Func<long> _nowMs;
    private T? _value;
    private long _stampMs;

    public TimedCache(double ttlMs, Func<long>? nowMs = null)
    {
        _ttlMs = ttlMs;
        _nowMs = nowMs ?? (() => Environment.TickCount64);
    }

    public long Hits { get; private set; }
    public long Misses { get; private set; }
    public bool HasValue => _value is not null;

    public T Get(Func<T> factory, bool force = false)
    {
        var now = _nowMs();
        if (!force && _value is not null && now - _stampMs < _ttlMs)
        {
            Hits++;
            return _value;
        }
        var fresh = factory();
        _value = fresh;
        _stampMs = _nowMs();
        Misses++;
        return fresh;
    }

    public void Invalidate()
    {
        _value = null;
        _stampMs = 0;
    }
}
