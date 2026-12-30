using Microsoft.Extensions.Options;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>
/// Uruchamia raporty z katalogu raportów (ten sam wynik, który widzi ekran) i zapisuje CSV oraz PDF. Zlecenie sprawdziło uprawnienia sekcji, więc raport działa
/// z uprawnieniami „tylko do danych księgowych” — pola wymagające uprawnień wrażliwych są pomijane (<c>HasPermission</c> zawsze fałsz).
/// </summary>
internal sealed class RaportyDoPakietu(ReportCatalog catalog, ReportExporters exporters, TimeProvider time, IOptions<RaportZgodnosciOptions> options) : IComplianceReportRunner
{
    public async Task<int?> WriteAsync(
        string reportCode, IReadOnlyDictionary<string, string?> parameters, string fileName, IComplianceFiles files, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (await catalog.FindAsync(reportCode, cancellationToken).ConfigureAwait(false) is not { } definition)
        {
            return null;
        }

        var max = options.Value.MaksWierszyRaportu;
        var wynik = await RaportySupport.WykonajAsync(definition, parameters, new EffectivePermissions(new HashSet<string>(StringComparer.Ordinal), []), max, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return null;
        }

        if (wynik.Value.Truncated)
        {
            // Pakiet dowodowy z częścią wierszy byłby mylący — sekcja kończy się błędem, a pakiet jest oznaczony jako niekompletny.
            throw new InvalidOperationException($"Raport {reportCode} przekracza limit {max} wierszy — skróć okres.");
        }

        await WriteTableAsync(definition.Name, wynik.Value, fileName, files, pdf: true, cancellationToken).ConfigureAwait(false);
        return wynik.Value.Rows.Count;
    }

    public async Task WriteTableAsync(string title, ReportResult table, string fileName, IComplianceFiles files, bool pdf, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(table);
        ArgumentNullException.ThrowIfNull(files);
        var info = new ReportExportInfo(title, time.GetUtcNow());
        foreach (var format in pdf ? new[] { "csv", "pdf" } : ["csv"])
        {
            if (exporters.Find(format) is not { } exporter)
            {
                continue;
            }

            using var buffer = new MemoryStream();
            exporter.Write(table, info, buffer);
            await files.AddAsync($"{fileName}.{exporter.FileExtension}", buffer.ToArray(), cancellationToken).ConfigureAwait(false);
        }
    }
}
