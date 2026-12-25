using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty;

/// <summary>
/// Definicja raportu. Nowy raport = nowa klasa w dowolnym assembly modułu/pluginu (wykrywana skanem, bez edycji rdzenia — ADR-050).
/// Wykonanie działa wyłącznie na danych bieżącego tenanta (porty/repozytoria z filtrem EF + RLS).
/// </summary>
public interface IReportDefinition
{
    /// <summary>Stabilny kod (<c>^[a-z0-9][a-z0-9._-]{0,63}$</c>), część kontraktu API; unikalny w katalogu.</summary>
    string Code { get; }

    string Name { get; }

    string Description { get; }

    /// <summary>Dodatkowe uprawnienie wymagane do widoczności i uruchomienia raportu (obok <c>raporty.odczyt</c>); <c>null</c> = brak.</summary>
    string? RequiredPermission { get; }

    IReadOnlyList<ReportParameterDefinition> Parameters { get; }

    /// <summary>Czy użytkownik widzi raport i może go uruchomić; raport z kilku modułów sprawdza tu więcej niż jedno uprawnienie.</summary>
    bool IsAvailable(Func<string, bool> hasPermission)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        return RequiredPermission is null || hasPermission(RequiredPermission);
    }

    Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken);
}

/// <summary>Raport tworzony z danych (nie z klasy) — pomijany przez skan rejestru.</summary>
public interface IDynamicReportDefinition : IReportDefinition;

/// <summary>Eksporter wyniku do formatu pliku. Nowy format = nowa klasa (rejestr jak definicje raportów).</summary>
public interface IReportExporter
{
    /// <summary>Stabilny identyfikator formatu w API (<c>csv</c>, <c>xlsx</c>…).</summary>
    string Format { get; }

    string ContentType { get; }

    string FileExtension { get; }

    void Write(ReportResult result, ReportExportInfo info, Stream destination);
}

/// <summary>Metadane eksportu (tytuł/nazwa arkusza i czas wygenerowania).</summary>
public sealed record ReportExportInfo(string Title, DateTimeOffset GeneratedAt);

/// <summary>Raporty tworzone z danych (np. zdefiniowane przez użytkownika). Kody dostawcy mają własny przedrostek; raport wbudowany ma pierwszeństwo.</summary>
public interface IReportProvider
{
    Task<IReadOnlyList<IReportDefinition>> ListAsync(CancellationToken cancellationToken);

    Task<IReportDefinition?> FindAsync(string code, CancellationToken cancellationToken);
}

/// <summary>Rejestr raportów; wymusza unikalność kodów (konflikt = błąd startu).</summary>
public sealed class ReportCatalog
{
    private readonly Dictionary<string, IReportDefinition> _byCode;
    private readonly IReadOnlyList<IReportProvider> _providers;

    public ReportCatalog(IEnumerable<IReportDefinition> definitions, IEnumerable<IReportProvider>? providers = null)
    {
        _providers = [.. providers ?? []];
        ArgumentNullException.ThrowIfNull(definitions);
        _byCode = new Dictionary<string, IReportDefinition>(StringComparer.Ordinal);
        foreach (var definition in definitions)
        {
            if (!_byCode.TryAdd(definition.Code, definition))
            {
                throw new InvalidOperationException($"Zduplikowany kod raportu '{definition.Code}'.");
            }
        }
    }

    public IReadOnlyCollection<IReportDefinition> All => _byCode.Values;

    public IReportDefinition? Find(string code) => _byCode.GetValueOrDefault(code);

    /// <summary>Raporty wbudowane i z dostawców.</summary>
    public async Task<IReadOnlyList<IReportDefinition>> AllAsync(CancellationToken cancellationToken)
    {
        var wynik = new List<IReportDefinition>(_byCode.Values);
        foreach (var provider in _providers)
        {
            wynik.AddRange((await provider.ListAsync(cancellationToken).ConfigureAwait(false)).Where(d => !_byCode.ContainsKey(d.Code)));
        }

        return wynik;
    }

    public async Task<IReportDefinition?> FindAsync(string code, CancellationToken cancellationToken)
    {
        if (Find(code) is { } wbudowany)
        {
            return wbudowany;
        }

        foreach (var provider in _providers)
        {
            if (await provider.FindAsync(code, cancellationToken).ConfigureAwait(false) is { } definition)
            {
                return definition;
            }
        }

        return null;
    }
}

/// <summary>Rejestr eksporterów; wymusza unikalność formatów.</summary>
public sealed class ReportExporters
{
    private readonly Dictionary<string, IReportExporter> _byFormat;

    public ReportExporters(IEnumerable<IReportExporter> exporters)
    {
        ArgumentNullException.ThrowIfNull(exporters);
        _byFormat = new Dictionary<string, IReportExporter>(StringComparer.OrdinalIgnoreCase);
        foreach (var exporter in exporters)
        {
            if (!_byFormat.TryAdd(exporter.Format, exporter))
            {
                throw new InvalidOperationException($"Zduplikowany format eksportu '{exporter.Format}'.");
            }
        }
    }

    public IReadOnlyCollection<string> Formats => [.. _byFormat.Keys.Order(StringComparer.Ordinal)];

    public IReportExporter? Find(string format) => _byFormat.GetValueOrDefault(format);
}
