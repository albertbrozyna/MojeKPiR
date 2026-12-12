namespace MojeKpir.Mcp.Safety;

/// <summary>Prosty limiter okna przesuwnego (w pamięci procesu) dla wywołań narzędzi.</summary>
public sealed class SlidingWindowRateLimiter(int permitsPerMinute, TimeProvider time)
{
    private readonly Queue<long> _hits = new();
    private readonly Lock _gate = new();

    /// <summary>Próbuje zająć pozwolenie; <c>false</c> = limit przekroczony (zwraca czas oczekiwania).</summary>
    public bool TryAcquire(out TimeSpan retryAfter)
    {
        retryAfter = TimeSpan.Zero;
        if (permitsPerMinute <= 0)
        {
            return true;
        }

        var now = time.GetTimestamp();
        var window = time.TimestampFrequency * 60;
        lock (_gate)
        {
            while (_hits.Count > 0 && now - _hits.Peek() >= window)
            {
                _hits.Dequeue();
            }

            if (_hits.Count >= permitsPerMinute)
            {
                retryAfter = TimeSpan.FromSeconds(Math.Max(1, (window - (now - _hits.Peek())) / (double)time.TimestampFrequency));
                return false;
            }

            _hits.Enqueue(now);
            return true;
        }
    }
}
