namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>Rejestr sekcji pakietu zbudowany ze wszystkich <see cref="IComplianceSection"/>; zły albo zduplikowany kod to błąd startu.</summary>
public sealed class RejestrSekcjiZgodnosci
{
    private readonly List<IComplianceSection> _ordered;

    public RejestrSekcjiZgodnosci(IEnumerable<IComplianceSection> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        _ordered = [.. sections.OrderBy(s => s.Order).ThenBy(s => s.Code, StringComparer.Ordinal)];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in _ordered)
        {
            if (!ComplianceNames.Section.IsMatch(section.Code) || !seen.Add(section.Code))
            {
                throw new InvalidOperationException($"Kod sekcji raportu zgodności '{section.Code}' jest niepoprawny albo zarejestrowany więcej niż raz.");
            }

            if (string.IsNullOrWhiteSpace(section.LabelKey))
            {
                throw new InvalidOperationException($"Sekcja raportu zgodności '{section.Code}' nie ma klucza tłumaczenia nazwy.");
            }
        }
    }

    public IReadOnlyList<IComplianceSection> All => _ordered;

    public IComplianceSection? Find(string code) => _ordered.FirstOrDefault(s => string.Equals(s.Code, code, StringComparison.Ordinal));

    /// <summary>Sekcje dostępne dla zlecającego (uprawnienie sekcji lub brak wymagania).</summary>
    public IReadOnlyList<IComplianceSection> Available(Func<string, bool> hasPermission)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        return [.. _ordered.Where(s => s.RequiredPermission is null || hasPermission(s.RequiredPermission))];
    }
}
