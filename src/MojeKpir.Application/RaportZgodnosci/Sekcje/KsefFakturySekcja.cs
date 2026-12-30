using System.Globalization;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.RaportZgodnosci.Sekcje;

/// <summary>Faktury wysłane do KSeF w okresie: dokładnie te bajty XML (FA), które przesłano, oraz wykaz z numerami KSeF i skrótami.</summary>
internal sealed class KsefFakturySekcja(IKsefRepository ksef, ITranslator translator) : IComplianceSection
{
    public string Code => "ksef-faktury";

    public string LabelKey => "raport_zgodnosci.sekcja.ksef_faktury";

    public int Order => 40;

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
        var xml = 0;
        foreach (var w in wysylki)
        {
            string? sciezka = null;
            if (await ksef.PlikAsync(w.Id, RodzajPlikuKsef.Faktura, cancellationToken).ConfigureAwait(false) is { } plik)
            {
                sciezka = KsefWspolne.Sciezka("xml", w, "xml");
                await context.Pliki.AddAsync(sciezka, plik.Tresc, cancellationToken).ConfigureAwait(false);
                xml++;
            }

            wiersze.Add([w.NumerFaktury, w.DataWystawienia, w.NipSprzedawcy, w.Srodowisko.ToString(), w.Status.ToString(), w.NumerKsef, w.Skrot, w.Offline, sciezka]);
        }

        ReportColumn K(string klucz, ReportColumnType typ = ReportColumnType.Text) => new(klucz, translator.T($"raport_zgodnosci.kolumna.{klucz}"), typ);
        var tabela = new ReportResult(
            [K("numerFaktury"), K("dataWystawienia", ReportColumnType.Date), K("nipSprzedawcy"), K("srodowisko"), K("status"), K("numerKsef"), K("sha256"), K("offline", ReportColumnType.Bool), K("plik")],
            wiersze);
        await context.Raporty.WriteTableAsync(translator.T("raport_zgodnosci.sekcja.ksef_faktury"), tabela, "wykaz-faktur-ksef", context.Pliki, pdf: false, cancellationToken).ConfigureAwait(false);
        return new ComplianceSectionResult(
            [], new Dictionary<string, string> { ["wysylki"] = wysylki.Count.ToString(CultureInfo.InvariantCulture), ["xml"] = xml.ToString(CultureInfo.InvariantCulture) });
    }
}
