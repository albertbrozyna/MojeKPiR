using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Rozliczenia VAT roku okres po okresie — kwoty z modułu VAT (<see cref="RozliczanieVat"/>), także dla okresów jeszcze niezatwierdzonych.</summary>
internal sealed class VatZestawienieRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : RaportRoczny(kalendarz, translator)
{
    public override string Code => "vat.zestawienie";

    public override string? RequiredPermission => "vat.odczyt";

    protected override async Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        var vat = services.GetRequiredService<RozliczanieVat>();
        var okresy = new HashSet<DateOnly>();
        var dane = new List<RozliczenieVatDto>();
        Error? brakOkresu = null;
        var ostatni = rok > Dzis.Year ? 0 : OstatniMiesiac(rok, 0);
        for (var m = 1; m <= ostatni; m++)
        {
            var okres = await vat.OkresAsync(new DateOnly(rok, m, 1), ct).ConfigureAwait(false);
            if (okres.IsFailure)
            {
                // Miesiące bez statusu czynnego podatnika nie mają rozliczenia; brak ustawień zgłaszamy, tylko gdy nie ma żadnego okresu.
                brakOkresu ??= okres.Error == RozliczanieVat.BrakOkresu ? okres.Error : null;
                continue;
            }

            if (!okresy.Add(okres.Value.Poczatek))
            {
                continue;
            }

            var r = await vat.WyliczAsync(okres.Value, null, null, ct).ConfigureAwait(false);
            if (r.IsFailure)
            {
                return r.Error;
            }

            dane.Add(r.Value.Dto);
        }

        if (dane.Count == 0 && brakOkresu is not null)
        {
            return brakOkresu;
        }

        decimal Netto(RozliczenieVatDto d) => d.Zakupy.NettoSrodkiTrwale + d.Zakupy.NettoPozostale;
        decimal Podstawa(RozliczenieVatDto d) => d.Stawki.Sum(s => s.Podstawa);
        return new ReportResult(
            [
                Tekst("okres"), Tekst("statusRozliczenia"), Kwota("podstawaSprzedazy"), Kwota("vatNalezny"), Kwota("nettoZakupow"), Kwota("vatNaliczony"), Kwota("zPrzeniesienia"),
                Kwota("doWplaty"), Kwota("doZwrotu"), Kwota("doPrzeniesienia"),
            ],
            [
                .. dane.Select(d => (IReadOnlyList<object?>)
                [
                    d.Okres, Translator.T($"vat.rozliczenie_status.{d.Status}"), Podstawa(d), d.VatNalezny, Netto(d), d.VatNaliczony, d.ZPrzeniesienia, d.DoWplaty, d.DoZwrotu, d.DoPrzeniesienia,
                ]),
            ],
            Totals: [null, null, dane.Sum(Podstawa), dane.Sum(d => d.VatNalezny), dane.Sum(Netto), dane.Sum(d => d.VatNaliczony), null, dane.Sum(d => d.DoWplaty), dane.Sum(d => d.DoZwrotu), null],
            Chart: new ReportChart(["okres"], ["vatNalezny", "vatNaliczony"]));
    }
}
