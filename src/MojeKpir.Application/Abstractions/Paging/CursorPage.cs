namespace MojeKpir.Application.Abstractions.Paging;

public sealed record CursorPage<T>(IReadOnlyList<T> Items, string? NextCursor);
