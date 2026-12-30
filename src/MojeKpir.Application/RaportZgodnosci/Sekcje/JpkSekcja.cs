using System.Globalization;
using System.Text;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Jpk;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>
/// Pliki JPK z archiwum firmy, których okres przecina okres raportu: treść XML (poza zastąpionymi) oraz wykaz z potwierdzeniami (skrót, status, data wysyłki i numer referencyjny).
/// Urzędowe poświadczenie odbioru JPK (UPO) pojawi się razem z wysyłką JPK — BACKLOG O-25-2.
/// </summary>
internal sealed class JpkSekcja(IPlikJpkRepository pliki, ITranslator translator) : IComplianceSection
{
    public string Code => "jpk";

    public string LabelKey => "raport_zgodnosci.sekcja.jpk";

    public int Order => 30;

    public string? RequiredPermission => "jpk.odczyt";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var lista = new List<PlikJpkDto>();
        for (var rok = context.From.Year; rok <= context.To.Year; rok++)
        {
            lista.AddRange((await pliki.ListAsync(null, rok, cancellationToken).ConfigureAwait(false)).Where(p => p.DataOd <= context.To && p.DataDo >= context.From));
        }

        if (lista.Count == 0)
        {
            return ComplianceSectionResult.WithEmpty("raport_zgodnosci.ostrz.brak_plikow_jpk");
        }

        var wiersze = new List<IReadOnlyList<object?>>();
        var xml = 0;
        foreach (var dto in lista.OrderBy(p => p.DataOd).ThenBy(p => p.WygenerowanoO))
        {
            string? sciezka = null;
            if (dto.Status != nameof(StatusPlikuJpk.Zastapiony) && await pliki.GetAsync(new PlikJpkId(dto.Id), cancellationToken).ConfigureAwait(false) is { } plik)
            {
                sciezka = $"xml/{ComplianceNames.Safe(dto.Rodzaj, 20)}-{dto.DataOd:yyyyMMdd}-{dto.DataDo:yyyyMMdd}-c{dto.CelZlozenia}-{dto.Id.ToString("N")[..8]}.xml";
                await context.Pliki.AddAsync(sciezka, new UTF8Encoding(false).GetBytes(plik.Tresc), cancellationToken).ConfigureAwait(false);
                xml++;
            }

            wiersze.Add(
            [
                dto.Rodzaj, dto.KodSystemowy, (int)dto.CelZlozenia, dto.DataOd, dto.DataDo, dto.Status, dto.Sha256, dto.RozmiarBajtow, dto.LiczbaWierszy, Dzien(dto.WygenerowanoO),
                Dzien(dto.ZatwierdzonoO), Dzien(dto.WyslanoO), dto.DataWyslania, dto.NumerReferencyjny, sciezka,
            ]);
        }

        ReportColumn K(string klucz, ReportColumnType typ = ReportColumnType.Text) => new(klucz, translator.T($"raport_zgodnosci.kolumna.{klucz}"), typ);
        var tabela = new ReportResult(
            [
                K("rodzaj"), K("kodSystemowy"), K("cel", ReportColumnType.Whole), K("od", ReportColumnType.Date), K("do", ReportColumnType.Date), K("status"), K("sha256"),
                K("rozmiar", ReportColumnType.Whole), K("liczbaWierszy", ReportColumnType.Whole), K("wygenerowano", ReportColumnType.Date), K("zatwierdzono", ReportColumnType.Date),
                K("wyslano", ReportColumnType.Date), K("dataWyslania", ReportColumnType.Date), K("numerReferencyjny"), K("plik"),
            ],
            wiersze);
        await context.Raporty.WriteTableAsync(translator.T("raport_zgodnosci.sekcja.jpk"), tabela, "wykaz-jpk", context.Pliki, pdf: false, cancellationToken).ConfigureAwait(false);
        return new ComplianceSectionResult(
            [], new Dictionary<string, string> { ["pliki"] = lista.Count.ToString(CultureInfo.InvariantCulture), ["xml"] = xml.ToString(CultureInfo.InvariantCulture) });
    }

    private static DateOnly? Dzien(DateTimeOffset? czas) => czas is { } c ? DateOnly.FromDateTime(c.UtcDateTime) : null;

    private static DateOnly Dzien(DateTimeOffset czas) => DateOnly.FromDateTime(czas.UtcDateTime);
}
