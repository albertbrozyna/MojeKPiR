using System.Globalization;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Wiekowanie otwartych rozrachunków: kwoty kontrahenta wg liczby dni po terminie; granice przedziałów podaje użytkownik.</summary>
internal sealed class WiekowanieRaport(IRozrachunkiRepository rozrachunki, IBusinessCalendar kalendarz, ITranslator translator) : IReportDefinition
{
    private const int MaksymalnieProgow = 10;
    private const int MaksymalnyProg = 3650;

    public string Code => "rozrachunki.wiekowanie";

    public string Name => translator.T("rozrachunek.raport.wiekowanie.nazwa");

    public string Description => translator.T("rozrachunek.raport.wiekowanie.opis");

    public string? RequiredPermission => "rozrachunki.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("rodzaj", translator.T("rozrachunek.pole.rodzaj"), ReportParameterType.Choice, Required: true, Default: nameof(RodzajRozrachunku.Naleznosc),
            Options: [.. Enum.GetNames<RodzajRozrachunku>().Select(n => new ReportParameterOption(n, translator.T($"rozrachunek.rodzaj.{n}")))]),
        new("progi", translator.T("rozrachunek.raport.progi"), ReportParameterType.Text, Default: "30,60,90"),
        new("naDzien", translator.T("rozrachunek.raport.na_dzien"), ReportParameterType.Date),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        if (Progi(parameters.Text("progi") ?? "30,60,90") is not { } progi)
        {
            return Error.Validation(
                "raporty.parametry", "Parametry raportu są niepoprawne.",
                new Dictionary<string, string[]> { ["parametry.progi"] = [translator.T("rozrachunek.raport.progi_niepoprawne")] });
        }

        var rodzaj = Enum.Parse<RodzajRozrachunku>(parameters.Choice("rodzaj") ?? nameof(RodzajRozrachunku.Naleznosc));
        var dzien = parameters.Date("naDzien") ?? kalendarz.Today();
        List<ReportColumn> kolumny =
        [
            new("kontrahent", translator.T("rozrachunek.pole.kontrahent"), ReportColumnType.Text), new("waluta", translator.T("rozrachunek.pole.waluta"), ReportColumnType.Text),
            new("wTerminie", translator.T("rozrachunek.raport.w_terminie"), ReportColumnType.Money),
        ];
        kolumny.AddRange(progi.Select((p, i) => new ReportColumn($"do{p}", string.Create(CultureInfo.InvariantCulture, $"{(i == 0 ? 1 : progi[i - 1] + 1)}–{p}"), ReportColumnType.Money)));
        kolumny.Add(new ReportColumn("ponad", string.Create(CultureInfo.InvariantCulture, $"> {progi[^1]}"), ReportColumnType.Money));
        kolumny.Add(new ReportColumn("razem", translator.T("rozrachunek.raport.razem"), ReportColumnType.Money));

        var wiersze = new List<IReadOnlyList<object?>>();
        var grupy = (await rozrachunki.OtwarteNaDzienAsync(rodzaj, dzien, cancellationToken).ConfigureAwait(false))
            .GroupBy(x => (Klucz: Klucz(x.Rozrachunek), x.Rozrachunek.Waluta))
            .OrderBy(g => g.First().Rozrachunek.KontrahentNazwa, StringComparer.CurrentCultureIgnoreCase).ThenBy(g => g.Key.Waluta, StringComparer.Ordinal);
        foreach (var g in grupy)
        {
            if (wiersze.Count >= context.MaxRows)
            {
                return new ReportResult(kolumny, wiersze, Truncated: true);
            }

            var kubelki = new decimal[progi.Count + 2];
            foreach (var (r, saldo) in g)
            {
                var dni = saldo > 0m && r.Termin is { } termin && termin < dzien ? dzien.DayNumber - termin.DayNumber : 0;
                var indeks = dni == 0 ? 0 : progi.FindIndex(p => dni <= p) is >= 0 and var i ? i + 1 : progi.Count + 1;
                kubelki[indeks] += saldo;
            }

            wiersze.Add([g.First().Rozrachunek.KontrahentNazwa, g.Key.Waluta, .. kubelki.Select(k => (object?)k), g.Sum(x => x.Saldo)]);
        }

        return new ReportResult(kolumny, wiersze);
    }

    private static string Klucz(Rozrachunek r) => r.KontrahentId?.ToString() ?? r.KontrahentNip ?? r.KontrahentNazwa ?? string.Empty;

    private static List<int>? Progi(string tekst)
    {
        var wynik = new List<int>();
        foreach (var czesc in tekst.Split(',', StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(czesc, NumberStyles.None, CultureInfo.InvariantCulture, out var p) || p is < 1 or > MaksymalnyProg || (wynik.Count > 0 && p <= wynik[^1]))
            {
                return null;
            }

            wynik.Add(p);
        }

        return wynik.Count <= MaksymalnieProgow ? wynik : null;
    }
}
