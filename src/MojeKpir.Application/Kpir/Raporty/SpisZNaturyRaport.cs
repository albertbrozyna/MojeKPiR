using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Raporty;

/// <summary>
/// Wydruk spisu z natury (§ 21 ust. 2): nagłówek z właścicielem i datą, pozycje (Lp, opis, jm, ilość, cena, wartość; towary obce tylko ilościowo z właścicielem),
/// łączna wartość z pomniejszeniami z § 22 ust. 5 i klauzula „Spis zakończono na pozycji …”.
/// </summary>
internal sealed class SpisZNaturyRaport(ISpisZNaturyRepository spisy, ITranslator translator) : IReportDefinition
{
    public string Code => "kpir.spis";

    public string Name => translator.T("kpir.raport.spis.nazwa");

    public string Description => translator.T("kpir.raport.spis.opis");

    public string? RequiredPermission => "kpir.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("spis", translator.T("kpir.raport.param.spis"), ReportParameterType.Text, Required: true, MaxLength: 36),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        if (!Guid.TryParse(parameters.Text("spis"), out var id))
        {
            return Error.Validation(
                "raporty.parametry", "Parametry raportu są niepoprawne.", new Dictionary<string, string[]> { ["parametry.spis"] = [translator.T("kpir.raport.spis.identyfikator")] });
        }

        if (await spisy.GetAsync(new SpisZNaturyId(id), cancellationToken).ConfigureAwait(false) is not { } spis)
        {
            return SpisZNaturyKpirSupport.NieIstnieje;
        }

        var kolumny = new List<ReportColumn>
        {
            new("lp", translator.T("kpir.raport.spis.kol.lp"), ReportColumnType.Whole),
            new("opis", translator.T("kpir.raport.spis.kol.opis"), ReportColumnType.Text),
            new("jm", translator.T("kpir.raport.spis.kol.jm"), ReportColumnType.Text),
            new("ilosc", translator.T("kpir.raport.spis.kol.ilosc"), ReportColumnType.Number),
            new("cena", translator.T("kpir.raport.spis.kol.cena"), ReportColumnType.Money),
            new("wartosc", translator.T("kpir.raport.spis.kol.wartosc"), ReportColumnType.Money),
            new("metoda", translator.T("kpir.raport.spis.kol.metoda"), ReportColumnType.Text),
            new("cena_zakupu", translator.T("kpir.raport.spis.kol.cena_zakupu"), ReportColumnType.Money),
            new("wlasciciel", translator.T("kpir.raport.spis.kol.wlasciciel"), ReportColumnType.Text),
        };

        var wiersze = new List<IReadOnlyList<object?>>();
        var obcieto = false;

        void Dodaj(IReadOnlyList<object?> wiersz)
        {
            if (wiersze.Count >= context.MaxRows)
            {
                obcieto = true;
                return;
            }

            wiersze.Add(wiersz);
        }

        IReadOnlyList<object?> Podpis(string tekst, decimal? wartosc = null) => [null, tekst, null, null, null, wartosc, null, null, null];

        Dodaj(Podpis(translator.T(
            "kpir.raport.spis.naglowek",
            new Dictionary<string, object?>
            {
                ["wlasciciel"] = spis.Wlasciciel,
                ["data"] = spis.DataSpisu.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                ["przyczyna"] = translator.T($"kpir.przyczyna_spisu.{spis.Przyczyna}"),
            })));
        foreach (var p in spis.Pozycje)
        {
            Dodaj(
            [
                p.Lp, p.Opis, p.JednostkaMiary, p.Ilosc, p.Cena, p.Obcy ? null : p.Wartosc, p.MetodaWyceny is null ? null : translator.T($"kpir.metoda_wyceny.{p.MetodaWyceny}"),
                p.CenaZakupu, p.Obcy ? p.Wlasciciel : null,
            ]);
        }

        Dodaj(Podpis(translator.T("kpir.raport.spis.razem_pozycji"), spis.WartoscPozycji));
        Dodaj(Podpis(translator.T("kpir.raport.spis.pomniejszenie_22p"), -spis.PomniejszenieArt22p));
        Dodaj(Podpis(translator.T("kpir.raport.spis.pomniejszenie_nieuregulowane"), -spis.PomniejszenieNieuregulowane));
        Dodaj(Podpis(translator.T("kpir.raport.spis.wartosc_spisu"), spis.WartoscSpisu));
        Dodaj(Podpis(translator.T("kpir.spis.klauzula", new Dictionary<string, object?> { ["pozycja"] = spis.OstatniaPozycja })));
        return new ReportResult(kolumny, wiersze, obcieto);
    }
}
