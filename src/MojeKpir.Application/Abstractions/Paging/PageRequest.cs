namespace MojeKpir.Application.Abstractions.Paging;

/// <summary>Żądanie strony z kursorem; limit 1–100 (domyślnie 25).</summary>
public sealed record PageRequest
{
    public const int DefaultLimit = 25;
    public const int MaxLimit = 100;

    public PageRequest(int? limit = null, string? cursor = null)
    {
        Limit = Math.Clamp(limit ?? DefaultLimit, 1, MaxLimit);
        Cursor = string.IsNullOrWhiteSpace(cursor) ? null : cursor;
    }

    public int Limit { get; }

    public string? Cursor { get; }
}
