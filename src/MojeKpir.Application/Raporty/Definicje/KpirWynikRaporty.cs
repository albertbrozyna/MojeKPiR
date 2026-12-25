using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Przychody i koszty z zaksięgowanych zapisów KPiR po miesiącach i narastająco; kolumny księgi wskazuje reguła rozliczenia rocznego.</summary>
internal sealed class KpirPrzychodyKosztyRaport(IWpisKpirRepository wpisy, IRuleSetResolver reguly, IBusinessCalendar kalendarz, ITranslator translator)
    : RaportRoczny(kalendarz, translator)
{
    public override string Code => "kpir.przychody_koszty";

    public override string? RequiredPermission => "kpir.odczyt";

    /// <summary>Przychód i koszty (zakup towarów, koszty uboczne, wydatki; bez remanentu) na każdy miesiąc roku.</summary>
    internal static async Task<Result<(decimal[] Przychody, decimal[] Koszty, int OstatniMiesiac)>> MiesiaceAsync(IWpisKpirRepository wpisy, IRuleSetResolver reguly, int rok, CancellationToken ct)
    {
        var reg = await RozliczenieRoczneKpirSupport.RegulyAsync(reguly, rok, ct).ConfigureAwait(false);
        if (reg.IsFailure)
        {
            return reg.Error;
        }

        var r = reg.Value.Regula;
        var (przychody, koszty, ostatni) = (new decimal[12], new decimal[12], 0);
        foreach (var w in await wpisy.ZaksiegowaneAsync(rok, 12, ct).ConfigureAwait(false))
        {
            przychody[w.Miesiac - 1] += w.Kwoty.GetValueOrDefault(r.PolePrzychodu);
            koszty[w.Miesiac - 1] += w.Kwoty.GetValueOrDefault(r.PoleZakupuTowarow) + w.Kwoty.GetValueOrDefault(r.PoleKosztowUbocznych) + w.Kwoty.GetValueOrDefault(r.PoleWydatkow);
            ostatni = Math.Max(ostatni, w.Miesiac);
        }

        return (przychody, koszty, ostatni);
    }

    protected override async Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        var dane = await MiesiaceAsync(wpisy, reguly, rok, ct).ConfigureAwait(false);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var (przychody, koszty, ostatni) = dane.Value;
        var wiersze = new List<IReadOnlyList<object?>>();
        var (sumaPrzychodow, sumaKosztow) = (0m, 0m);
        for (var m = 1; m <= OstatniMiesiac(rok, ostatni); m++)
        {
            var (p, k) = (przychody[m - 1], koszty[m - 1]);
            sumaPrzychodow += p;
            sumaKosztow += k;
            wiersze.Add([Miesiac(rok, m), p, k, p - k, sumaPrzychodow, sumaKosztow, sumaPrzychodow - sumaKosztow]);
        }

        return new ReportResult(
            [
                Tekst("miesiac"), Kwota("przychody"), Kwota("koszty"), Kwota("roznica"), Kwota("przychodyNarastajaco"), Kwota("kosztyNarastajaco"), Kwota("roznicaNarastajaco"),
            ],
            wiersze, Totals: [null, sumaPrzychodow, sumaKosztow, sumaPrzychodow - sumaKosztow, null, null, null], Chart: new ReportChart(["miesiac"], ["przychody", "koszty"]));
    }
}

/// <summary>Wynik roku z KPiR — to samo wyliczenie, co rozliczenie roczne księgi (z remanentami ze spisów z natury).</summary>
internal sealed class KpirWynikRaport(IWpisKpirRepository wpisy, ISpisZNaturyRepository spisy, IRuleSetResolver reguly, IBusinessCalendar kalendarz, ITranslator translator)
    : RaportRoczny(kalendarz, translator)
{
    public override string Code => "kpir.wynik";

    public override string? RequiredPermission => "kpir.odczyt";

    protected override async Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        var dochod = await RozliczenieRoczneKpirSupport.DochodAsync(wpisy, spisy, reguly, rok, 0m, ct).ConfigureAwait(false);
        if (dochod.IsFailure)
        {
            return dochod.Error;
        }

        var d = dochod.Value;
        (string Klucz, decimal? Kwota)[] pozycje =
        [
            ("przychod", d.Przychod), ("remanent_poczatkowy", d.RemanentPoczatkowy.Wartosc), ("zakup_towarow", d.ZakupTowarow), ("koszty_uboczne", d.KosztyUboczne),
            ("remanent_koncowy", d.RemanentKoncowy.Wartosc), ("wydatki", d.Wydatki), ("koszty_uzyskania", d.KosztyUzyskaniaPrzychodu), ("dochod", d.Dochod),
        ];
        return new ReportResult(
            [Tekst("pozycja"), Kwota("kwota"), Tekst("uwagi")],
            [
                .. pozycje.Select(p => (IReadOnlyList<object?>)
                [
                    Translator.T($"raport.wynik.{p.Klucz}"), p.Kwota,
                    (p.Klucz == "remanent_poczatkowy" && d.BrakSpisuPoczatkowego) || (p.Klucz == "remanent_koncowy" && d.BrakSpisuKoncowego) ? Translator.T("raport.wynik.brak_spisu") : null,
                ]),
            ]);
    }
}
