using System.Globalization;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Urzędowe poświadczenia odbioru (UPO) z KSeF dla faktur z okresu oraz wykaz faktur bez UPO (np. jeszcze nieprzyjętych).</summary>
internal sealed class KsefUpoSekcja(IKsefRepository ksef, ITranslator translator) : IComplianceSection
{
    public string Code => "ksef-upo";

    public string LabelKey => "raport_zgodnosci.sekcja.ksef_upo";

    public int Order => 50;

    public string? RequiredPermission => "ksef.odczyt";

    public async Task<ComplianceSectionResult> BuildAsync(ComplianceSectionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var wysylki = await KsefWspolne.WysylkiAsync(ksef, context.From, context.To, cancellationToken).ConfigureAwait(false);
        if (wysylki.Count == 0)
        {
            return ComplianceSectionResult.WithEmpty("raport_zgodnosci.ostrz.brak_wysylek_ksef");
        }

        var wiersze = new List<IReadOnlyList<object?>>();
        var upo = 0;
        foreach (var w in wysylki)
        {
            string? sciezka = null;
            if (w.MaUpo && await ksef.PlikAsync(w.Id, RodzajPlikuKsef.Upo, cancellationToken).ConfigureAwait(false) is { } plik)
            {
                sciezka = KsefWspolne.Sciezka("upo", w, "xml");
                await context.Pliki.AddAsync(sciezka, plik.Tresc, cancellationToken).ConfigureAwait(false);
                upo++;
            }

            wiersze.Add([w.NumerFaktury, w.DataWystawienia, w.NumerKsef, w.Status.ToString(), w.RefFaktury, sciezka]);
        }

        ReportColumn K(string klucz, ReportColumnType typ = ReportColumnType.Text) => new(klucz, translator.T($"raport_zgodnosci.kolumna.{klucz}"), typ);
        var tabela = new ReportResult(
            [K("numerFaktury"), K("dataWystawienia", ReportColumnType.Date), K("numerKsef"), K("status"), K("refFaktury"), K("plik")], wiersze);
        await context.Raporty.WriteTableAsync(translator.T("raport_zgodnosci.sekcja.ksef_upo"), tabela, "wykaz-upo", context.Pliki, pdf: false, cancellationToken).ConfigureAwait(false);
        var ostrzezenia = upo < wysylki.Count ? new[] { "raport_zgodnosci.ostrz.faktury_bez_upo" } : [];
        return new ComplianceSectionResult(
            ostrzezenia, new Dictionary<string, string> { ["wysylki"] = wysylki.Count.ToString(CultureInfo.InvariantCulture), ["upo"] = upo.ToString(CultureInfo.InvariantCulture) });
    }
}
