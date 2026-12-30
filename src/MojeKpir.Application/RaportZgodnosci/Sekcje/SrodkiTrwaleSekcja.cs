using System.Globalization;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Wykaz środków trwałych (ewidencja) w okresie: przyjęte do końca okresu i niezbyte przed jego początkiem — CSV i PDF.</summary>
internal sealed class SrodkiTrwaleSekcja(ISrodekTrwalyRepository srodki, ITranslator translator) : IComplianceSection
{
    public string Code => "srodki-trwale";

    public string LabelKey => "raport_zgodnosci.sekcja.srodki_trwale";

    public int Order => 55;

    public string? RequiredPermission => "srodki-trwale.odczyt";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var lista = (await srodki.ListAsync(null, cancellationToken).ConfigureAwait(false))
            .Where(s => s.DataPrzyjecia <= context.To && (s.DataZbycia is null || s.DataZbycia >= context.From))
            .OrderBy(s => s.NumerInwentarzowy, StringComparer.Ordinal).ToList();
        if (lista.Count == 0)
        {
            return ComplianceSectionResult.WithEmpty("raport_zgodnosci.ostrz.brak_srodkow_trwalych");
        }

        ReportColumn K(string klucz, ReportColumnType typ = ReportColumnType.Text) => new(klucz, translator.T($"raport_zgodnosci.kolumna.{klucz}"), typ);
        var tabela = new ReportResult(
            [
                K("numerInwentarzowy"), K("nazwa"), K("symbolKst"), K("dataNabycia", ReportColumnType.Date), K("dataPrzyjecia", ReportColumnType.Date), K("dataWprowadzenia", ReportColumnType.Date),
                K("wartoscPoczatkowa", ReportColumnType.Money), K("metoda"), K("stawkaProc", ReportColumnType.Number), K("status"), K("dataZbycia", ReportColumnType.Date), K("dowodNabycia"),
            ],
            [.. lista.Select(s => (IReadOnlyList<object?>)[
                s.NumerInwentarzowy, s.Nazwa, s.SymbolKst, s.DataNabycia, s.DataPrzyjecia, s.DataWprowadzenia, s.WartoscPoczatkowa, s.Metoda, s.StawkaProc, s.Status.ToString(), s.DataZbycia, s.DowodNabycia])],
            Totals: [null, null, null, null, null, null, lista.Sum(s => s.WartoscPoczatkowa), null, null, null, null, null]);
        await context.Raporty.WriteTableAsync(translator.T("raport_zgodnosci.sekcja.srodki_trwale"), tabela, "wykaz-srodkow-trwalych", context.Pliki, pdf: true, cancellationToken).ConfigureAwait(false);
        return new ComplianceSectionResult([], new Dictionary<string, string> { ["srodki"] = lista.Count.ToString(CultureInfo.InvariantCulture) });
    }
}
