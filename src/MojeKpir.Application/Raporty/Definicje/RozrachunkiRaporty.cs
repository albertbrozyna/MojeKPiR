using Microsoft.Extensions.Options;
using MojeKpir.Application.Raporty.Zrodla;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty.Definicje;

/// <summary>Przepływy pieniężne z faktycznych zapłat: miesiąc i waluta, narastająco od początku okresu. Waluty nie są sumowane ze sobą.</summary>
internal sealed class PrzeplywyRaport(IRozrachunkiRepository rozrachunki, WykonawcaRaportu wykonawca, IOptions<RaportyOptions> options, ITranslator translator) : IReportDefinition
{
    public string Code => "rozrachunki.przeplywy";

    public string Name => translator.T($"raport.{Code}.nazwa");

    public string Description => translator.T($"raport.{Code}.opis");

    public string? RequiredPermission => "rozrachunki.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters => wykonawca.ParametryOkresu(null);

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (OkresRaportu.Sprawdz(parameters, translator) is { } blad)
        {
            return blad;
        }

        var limit = options.Value.MaksRekordowZrodla;
        var platnosci = await PlatnosciZrodlo.PrzeplywyAsync(rozrachunki, parameters.Date("od"), parameters.Date("do"), limit, cancellationToken).ConfigureAwait(false);
        if (platnosci.Count > limit)
        {
            return RaportySupport.ZaDuzoDanych;
        }

        ReportColumn Kolumna(string klucz, ReportColumnType typ) => new(klucz, translator.T($"raport.kolumna.{klucz}"), typ);
        static decimal Suma(IEnumerable<Platnosc> p, KierunekPlatnosci k) => p.Where(x => x.Kierunek == k).Sum(x => x.Kwota);
        var wiersze = new List<IReadOnlyList<object?>>();
        var waluty = platnosci.GroupBy(p => p.Waluta).OrderBy(g => g.Key == "PLN" ? 0 : 1).ThenBy(g => g.Key, StringComparer.Ordinal).ToList();
        foreach (var waluta in waluty)
        {
            var narastajaco = 0m;
            foreach (var m in waluta.GroupBy(p => PrzedzialyRaportu.Etykieta(PrzedzialyRaportu.Miesiac, p.Data)).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var (wplywy, wydatki) = (Suma(m, KierunekPlatnosci.Wplyw), Suma(m, KierunekPlatnosci.Wyplyw));
                narastajaco += wplywy - wydatki;
                wiersze.Add([waluta.Key, m.Key, wplywy, wydatki, wplywy - wydatki, narastajaco]);
            }
        }

        var (razemWplywy, razemWydatki) = (Suma(platnosci, KierunekPlatnosci.Wplyw), Suma(platnosci, KierunekPlatnosci.Wyplyw));
        return new ReportResult(
            [
                Kolumna("waluta", ReportColumnType.Text), Kolumna("miesiac", ReportColumnType.Text), Kolumna("wplywy", ReportColumnType.Money), Kolumna("wydatki", ReportColumnType.Money),
                Kolumna("saldo", ReportColumnType.Money), Kolumna("narastajaco", ReportColumnType.Money),
            ],
            wiersze, Totals: waluty.Count == 1 ? [null, null, razemWplywy, razemWydatki, razemWplywy - razemWydatki, null] : null,
            Chart: new ReportChart(waluty.Count > 1 ? ["miesiac", "waluta"] : ["miesiac"], ["wplywy", "wydatki"]));
    }
}

/// <summary>Otwarte należności i zobowiązania dokument po dokumencie, z liczbą dni po terminie (wiekowanie sald kontrahentów: <c>rozrachunki.wiekowanie</c>).</summary>
internal sealed class OtwarteRozrachunkiRaport(WykonawcaRaportu wykonawca, ITranslator translator) : RaportZeZrodla(wykonawca)
{
    public override string Code => "rozrachunki.otwarte";

    public override string Name => translator.T($"raport.{Code}.nazwa");

    public override string Description => translator.T($"raport.{Code}.opis");

    public override IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("filtr1", translator.T("rozrachunek.pole.rodzaj"), ReportParameterType.Choice,
            Options: [.. Enum.GetNames<RodzajRozrachunku>().Select(n => new ReportParameterOption(n, translator.T($"rozrachunek.rodzaj.{n}")))]),
    ];

    protected override DefinicjaRaportu Definicja { get; } = new(
        RozrachunkiZrodlo.Kod,
        [
            new("rodzaj"), new("kontrahent"), new("numer"), new("dataDokumentu"), new("terminPlatnosci"), new("dniPoTerminie"), new("waluta"), new("kwota"), new("rozliczono"), new("saldo"),
        ],
        [new("rodzaj", "rowne", Pytaj: true), new("saldo", "rozne", ["0"])],
        [new(5, Malejaco: true), new(4)]);
}
