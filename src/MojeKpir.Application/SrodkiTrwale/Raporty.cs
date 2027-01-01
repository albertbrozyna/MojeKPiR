using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Raporty.Definicje;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>
/// Ewidencja środków trwałych i WNiP na koniec roku w układzie art. 22n ust. 2 ustawy o PIT: dane środka, wartość początkowa, stawka, odpisy roku i narastająco, zbycie.
/// Obejmuje środki będące w ewidencji choć jeden dzień roku; kwoty odpisów to odpisy faktycznie naliczone.
/// </summary>
internal sealed class EwidencjaSrodkowRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : RaportRoczny(kalendarz, translator)
{
    public override string Code => "srodki-trwale.ewidencja";

    public override string? RequiredPermission => "srodki-trwale.odczyt";

    protected override async Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        var koniec = new DateOnly(rok, 12, 31);
        var wiersze = (await services.GetRequiredService<ISrodekTrwalyRepository>().ListAsync(null, ct).ConfigureAwait(false))
            .Where(s => s.DataWprowadzenia <= koniec && (s.DataZbycia is null || s.DataZbycia.Value.Year >= rok))
            .OrderBy(s => s.NumerInwentarzowy, StringComparer.Ordinal)
            .Select(s =>
            {
                var wartosc = s.WartoscPoczatkowa + s.Zmiany.Where(z => z.Data <= koniec).Sum(z => z.Kwota);
                var grudzien = new MiesiacAmortyzacji(rok, 12);
                var odpisy = s.OdpisyRoku(rok, grudzien);
                var zbycie = s.DataZbycia is { } d && d <= koniec ? d : (DateOnly?)null;
                return (Srodek: s, Wartosc: wartosc, Rok: odpisy.Kwota, Koszt: odpisy.Koszt, Umorzenie: s.UmorzenieNa(grudzien), Zbycie: zbycie);
            })
            .ToList();
        return new ReportResult(
            [
                Tekst("numerInwentarzowy"), Data("dataNabycia"), Data("dataPrzyjecia"), Tekst("dowodNabycia"), Tekst("nazwa"), Tekst("symbolKst"), Kwota("wartoscPoczatkowa"), Liczba("stawkaProc"),
                Kwota("odpisyRoku"), Kwota("kosztPodatkowy"), Kwota("umorzenie"), Kwota("wartoscNetto"), Data("dataZbycia"), Tekst("przyczynaZbycia"),
            ],
            [
                .. wiersze.Select(w => (IReadOnlyList<object?>)
                [
                    w.Srodek.NumerInwentarzowy, w.Srodek.DataNabycia, w.Srodek.DataPrzyjecia, w.Srodek.DowodNabycia, w.Srodek.Nazwa, w.Srodek.SymbolKst, w.Wartosc, w.Srodek.StawkaProc,
                    w.Rok, w.Koszt, w.Umorzenie, w.Wartosc - w.Umorzenie, w.Zbycie, w.Zbycie is null ? null : Translator.T($"st.status.{w.Srodek.Status.ToString().ToLowerInvariant()}"),
                ]),
            ],
            Totals:
            [
                null, null, null, null, null, null, wiersze.Sum(w => w.Wartosc), null, wiersze.Sum(w => w.Rok), wiersze.Sum(w => w.Koszt), wiersze.Sum(w => w.Umorzenie),
                wiersze.Sum(w => w.Wartosc - w.Umorzenie), null, null,
            ]);
    }
}

/// <summary>Plan odpisów roku: środek w wierszu, miesiące w kolumnach.</summary>
internal sealed class PlanAmortyzacjiRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : RaportRoczny(kalendarz, translator)
{
    public override string Code => "srodki-trwale.plan";

    public override string? RequiredPermission => "srodki-trwale.odczyt";

    protected override async Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        var plan = await PlanAmortyzacjiRokuHandler.PlanAsync(services.GetRequiredService<ISrodekTrwalyRepository>(), rok, ct).ConfigureAwait(false);
        return new ReportResult(
            [
                Tekst("numerInwentarzowy"), Tekst("nazwa"),
                .. Enumerable.Range(1, 12).Select(m => new ReportColumn(FormattableString.Invariant($"m{m:00}"), Miesiac(rok, m), ReportColumnType.Money)), Kwota("razem"),
            ],
            [.. plan.Pozycje.Select(p => (IReadOnlyList<object?>)[p.NumerInwentarzowy, p.Nazwa, .. p.Miesiace.Select(k => (object?)k), p.Suma])],
            Totals: [null, null, .. plan.Razem.Select(k => (object?)k), plan.Suma]);
    }
}
