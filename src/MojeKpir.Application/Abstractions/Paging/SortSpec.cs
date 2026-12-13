using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Abstractions.Paging;

public sealed record SortField(string Name, bool Descending);

/// <summary>Sortowanie <c>sort=a,-b</c> względem whitelisty pól (nieznane pole → błąd walidacji).</summary>
public sealed record SortSpec(IReadOnlyList<SortField> Fields)
{
    public static Result<SortSpec> Parse(string? sort, IReadOnlySet<string> allowed, SortField? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(allowed);
        if (string.IsNullOrWhiteSpace(sort))
        {
            return new SortSpec(fallback is null ? [] : [fallback]);
        }

        var fields = new List<SortField>();
        foreach (var raw in sort.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var descending = raw.StartsWith('-');
            var name = raw.TrimStart('-', '+');
            var match = allowed.FirstOrDefault(a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                return Error.Validation("sort.pole", $"Niedozwolone pole sortowania: {name}.").WithArgs(("pole", name));
            }

            fields.Add(new SortField(match, descending));
        }

        return new SortSpec(fields);
    }
}
