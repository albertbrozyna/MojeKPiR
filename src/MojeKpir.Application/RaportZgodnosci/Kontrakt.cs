using System.Text.RegularExpressions;
using MojeKpir.Application.Raporty;

namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>
/// Sekcja pakietu dowodowego (ADR-108): jeden plik klasy = jedna sekcja, wykrywana skanem wszystkich włączonych assembly (rdzeń i pluginy) — nowa sekcja
/// nie wymaga edycji istniejących plików. Sekcja zapisuje pliki wyłącznie przez <see cref="ComplianceSectionContext.Pliki"/> (katalog sekcji w ZIP-ie)
/// i czyta wyłącznie dane bieżącego tenanta przez zwykłe porty modułów (filtry EF + RLS).
/// </summary>
public interface IComplianceSection
{
    /// <summary>Stabilny kod (<c>^[a-z][a-z0-9-]{0,39}$</c>): nazwa katalogu w ZIP-ie i identyfikator w API; unikalny w rejestrze.</summary>
    string Code { get; }

    /// <summary>Klucz tłumaczenia nazwy sekcji (<c>raport_zgodnosci.sekcja.*</c>).</summary>
    string LabelKey { get; }

    /// <summary>Kolejność w pakiecie i na liście.</summary>
    int Order { get; }

    /// <summary>Uprawnienie, które musi mieć zlecający (sekcja bez niego jest dla użytkownika niewidoczna); <c>null</c> — wystarczy uprawnienie do raportu zgodności.</summary>
    string? RequiredPermission { get; }

    Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken);
}

/// <summary>Zapis plików sekcji; ścieżka jest względna wobec katalogu sekcji, składa się z małych liter, cyfr oraz <c>. _ -</c> (jeden poziom podkatalogu dozwolony).</summary>
public interface IComplianceFiles
{
    Task AddAsync(string path, byte[] content, CancellationToken cancellationToken);
}

/// <summary>Kontekst sekcji: okres, zapis plików i uruchamianie raportów z katalogu raportów w formatach CSV/PDF.</summary>
public sealed class ComplianceSectionContext(DateOnly from, DateOnly to, IComplianceFiles files, IComplianceReportRunner reports)
{
    public DateOnly From { get; } = from;

    public DateOnly To { get; } = to;

    public IComplianceFiles Pliki { get; } = files;

    public IComplianceReportRunner Raporty { get; } = reports;

    /// <summary>Miesiące kalendarzowe obejmujące okres (księgi i ewidencje są miesięczne).</summary>
    public IEnumerable<(int Rok, int Miesiac)> Miesiace()
    {
        for (var m = new DateOnly(From.Year, From.Month, 1); m <= To; m = m.AddMonths(1))
        {
            yield return (m.Year, m.Month);
        }
    }
}

/// <summary>Wynik sekcji: ostrzeżenia (klucze tłumaczeń), metadane do manifestu (np. hash głowy audytu) i informacja, czy sekcja miała dane.</summary>
public sealed record ComplianceSectionResult(
    IReadOnlyList<string> Warnings, IReadOnlyDictionary<string, string> Metadata, bool Empty = false)
{
    public static ComplianceSectionResult Ok { get; } = new([], new Dictionary<string, string>());

    public static ComplianceSectionResult WithEmpty(string warningKey) => new([warningKey], new Dictionary<string, string>(), Empty: true);
}

/// <summary>Uruchamia raport z katalogu raportów i zapisuje go jako CSV oraz PDF (gdy dostępny jest eksporter PDF). Nie sprawdza uprawnień — to robi zlecenie (sekcje).</summary>
public interface IComplianceReportRunner
{
    /// <summary>Zapisuje <c>{nazwa}.csv</c> i <c>{nazwa}.pdf</c>; zwraca liczbę wierszy (<c>null</c>, gdy raport nie istnieje albo parametry są niepoprawne).</summary>
    Task<int?> WriteAsync(string reportCode, IReadOnlyDictionary<string, string?> parameters, string fileName, IComplianceFiles files, CancellationToken cancellationToken);

    /// <summary>Zapisuje gotową tabelę (np. wykaz środków trwałych) jako CSV oraz — gdy <paramref name="pdf"/> — PDF; nazwa i kolumny są już przetłumaczone przez sekcję.</summary>
    Task WriteTableAsync(string title, ReportResult table, string fileName, IComplianceFiles files, bool pdf, CancellationToken cancellationToken);
}

public static class ComplianceNames
{
    public static readonly Regex Section = new("^[a-z][a-z0-9-]{0,39}$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    public static readonly Regex File = new("^[a-z0-9][a-z0-9._-]{0,119}(/[a-z0-9][a-z0-9._-]{0,119})?$", RegexOptions.Compiled | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

    /// <summary>Bezpieczny fragment nazwy pliku z dowolnego tekstu (np. numeru faktury): małe litery ASCII, cyfry i <c>-</c>.</summary>
    public static string Safe(string text, int max = 60)
    {
        ArgumentNullException.ThrowIfNull(text);
        var chars = text.ToLowerInvariant().Select(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-').ToArray();
        var result = new string(chars).Trim('-');
        while (result.Contains("--", StringComparison.Ordinal))
        {
            result = result.Replace("--", "-", StringComparison.Ordinal);
        }

        return result.Length == 0 ? "x" : result[..Math.Min(result.Length, max)].TrimEnd('-');
    }
}
