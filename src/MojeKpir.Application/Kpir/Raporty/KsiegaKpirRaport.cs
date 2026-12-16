using System.Globalization;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Raporty;

/// <summary>
/// Wydruk księgi (wzór z danych — 17 kolumn do 2025, 19 od 2026): zaksięgowane zapisy wg Lp, po każdej stronie suma strony, po miesiącu suma miesiąca
/// i (opcjonalnie) sumy od początku roku (objaśnienie 19). Eksport CSV/XLSX przez ogólny mechanizm raportów; to ten sam wynik, który widzi ekran.
/// </summary>
internal sealed class KsiegaKpirRaport(IWpisKpirRepository wpisy, IRuleSetResolver reguly, ITranslator translator) : IReportDefinition
{
    public const int DomyslnaLiczbaWierszyNaStronie = 30;

    public string Code => "kpir.ksiega";

    public string Name => translator.T("kpir.raport.ksiega.nazwa");

    public string Description => translator.T("kpir.raport.ksiega.opis");

    public string? RequiredPermission => "kpir.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("rok", translator.T("kpir.raport.param.rok"), ReportParameterType.Number, Required: true, Min: 2000, Max: 2200),
        new("miesiac", translator.T("kpir.raport.param.miesiac"), ReportParameterType.Number, Min: 1, Max: 12),
        new("wierszeNaStronie", translator.T("kpir.raport.param.wiersze"), ReportParameterType.Number, Default: DomyslnaLiczbaWierszyNaStronie.ToString(CultureInfo.InvariantCulture), Min: 5, Max: 100),
        new("narastajaco", translator.T("kpir.raport.param.narastajaco"), ReportParameterType.Bool, Default: "true"),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        var blad = Calkowite(parameters, "rok", "miesiac", "wierszeNaStronie");
        if (blad is not null)
        {
            return blad;
        }

        var rok = (int)parameters.Number("rok")!.Value;
        var miesiac = (int?)parameters.Number("miesiac");
        var naStronie = (int)(parameters.Number("wierszeNaStronie") ?? DomyslnaLiczbaWierszyNaStronie);
        var narastajaco = parameters.Bool("narastajaco");

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, new DateOnly(rok, miesiac ?? 12, 1).AddMonths(1).AddDays(-1), cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var pola = wzor.Value.Pola.OrderBy(p => p.Kolumna).ThenBy(p => p.Kod, StringComparer.Ordinal).ToList();
        var opis = pola.FirstOrDefault(p => p.Grupa == GrupaPolaKpir.Opis && p.Rodzaj == RodzajPolaKpir.Tekst);
        var kolumny = pola.Select(p => new ReportColumn(p.Kod, $"{p.Kolumna}. {translator.T($"kpir.pole.{p.Kod}")}", Typ(p.Rodzaj))).ToList();

        var zapisy = (await wpisy.ZaksiegowaneAsync(rok, miesiac ?? 12, cancellationToken).ConfigureAwait(false)).OrderBy(z => z.Lp).ToList();
        var wiersze = new List<IReadOnlyList<object?>>();
        var obcieto = false;

        bool Dodaj(IReadOnlyList<object?> wiersz)
        {
            if (wiersze.Count >= context.MaxRows)
            {
                obcieto = true;
                return false;
            }

            wiersze.Add(wiersz);
            return true;
        }

        IReadOnlyList<object?> Sumy(string etykieta, IEnumerable<WpisKpir> zakres, bool tylkoMiesieczne)
        {
            var lista = zakres.ToList();
            return [.. pola.Select(p =>
                p == opis ? etykieta
                : p.Rodzaj == RodzajPolaKpir.Kwota && (p.Sumowanie == SumowaniePolaKpir.Miesieczne || (!tylkoMiesieczne && p.Sumowanie == SumowaniePolaKpir.Roczne))
                    ? (object?)lista.Sum(z => z.Kwoty.GetValueOrDefault(p.Kod))
                    : null)];
        }

        var miesiace = miesiac is { } m ? [m] : Enumerable.Range(1, 12);
        var strona = 0;
        foreach (var mies in miesiace)
        {
            var wMiesiacu = zapisy.Where(z => z.Miesiac == mies).ToList();
            if (wMiesiacu.Count == 0)
            {
                continue;
            }

            foreach (var porcja in wMiesiacu.Chunk(naStronie))
            {
                strona++;
                foreach (var z in porcja)
                {
                    if (!Dodaj(Wiersz(pola, z)))
                    {
                        break;
                    }
                }

                if (obcieto || !Dodaj(Sumy(translator.T("kpir.raport.suma_strony", new Dictionary<string, object?> { ["strona"] = strona }), porcja, tylkoMiesieczne: true)))
                {
                    break;
                }
            }

            if (obcieto)
            {
                break;
            }

            var okres = mies.ToString("D2", CultureInfo.InvariantCulture);
            if (!Dodaj(Sumy(translator.T("kpir.raport.suma_miesiaca", new Dictionary<string, object?> { ["miesiac"] = $"{rok}-{okres}" }), wMiesiacu, tylkoMiesieczne: true)))
            {
                break;
            }

            if (narastajaco)
            {
                var poprzednie = zapisy.Where(z => z.Miesiac < mies);
                var doTejChwili = zapisy.Where(z => z.Miesiac <= mies);
                if (!Dodaj(Sumy(translator.T("kpir.raport.od_poczatku_roku_poprzednie"), poprzednie, tylkoMiesieczne: true))
                    || !Dodaj(Sumy(translator.T("kpir.raport.od_poczatku_roku"), doTejChwili, tylkoMiesieczne: false)))
                {
                    break;
                }
            }
        }

        return new ReportResult(kolumny, wiersze, obcieto);
    }

    private Error? Calkowite(ReportParameterValues parameters, params string[] nazwy)
    {
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var nazwa in nazwy.Where(n => parameters.Number(n) is { } liczba && liczba != decimal.Truncate(liczba)))
        {
            bledy[$"parametry.{nazwa}"] = [translator.T("kpir.raport.liczba_calkowita")];
        }

        return bledy.Count == 0 ? null : Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", bledy);
    }

    private static ReportColumnType Typ(RodzajPolaKpir rodzaj) => rodzaj switch
    {
        RodzajPolaKpir.LiczbaPorzadkowa => ReportColumnType.Whole,
        RodzajPolaKpir.Data => ReportColumnType.Date,
        RodzajPolaKpir.Kwota => ReportColumnType.Money,
        _ => ReportColumnType.Text,
    };

    private static IReadOnlyList<object?> Wiersz(IReadOnlyList<PoleKpir> pola, WpisKpir z) =>
    [
        .. pola.Select(p => p.Rodzaj switch
        {
            RodzajPolaKpir.LiczbaPorzadkowa => (object?)z.Lp,
            RodzajPolaKpir.Data => z.DataZdarzenia,
            RodzajPolaKpir.Kwota => z.Kwoty.TryGetValue(p.Kod, out var kwota) ? kwota : null,
            RodzajPolaKpir.IdentyfikatorPodatkowy => z.Teksty.TryGetValue(p.Kod, out var id) ? (z.KodKrajuIdentyfikatora ?? string.Empty) + id : null,
            _ => z.Teksty.GetValueOrDefault(p.Kod),
        }),
    ];
}
