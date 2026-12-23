using System.Globalization;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

/// <summary>Wydruk i eksport ewidencji VAT (art. 109 ust. 3): wiersz na dokument i stawkę, z sumami.</summary>
internal sealed class EwidencjaVatRaport(IVatRepository vat, ITranslator translator) : IReportDefinition
{
    private static readonly string[] LiczbyCalkowite = ["rok", "miesiac"];

    public string Code => "vat.ewidencja";

    public string Name => translator.T("vat.raport.ewidencja.nazwa");

    public string Description => translator.T("vat.raport.ewidencja.opis");

    public string? RequiredPermission => "vat.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("rejestr", translator.T("vat.pole.rejestr"), ReportParameterType.Choice, Required: true,
            Options: [.. Enum.GetNames<RejestrVat>().Select(n => new ReportParameterOption(n, translator.T($"vat.rejestr.{n}")))]),
        new("rok", translator.T("vat.filtr.rok"), ReportParameterType.Number, Required: true, Min: 2000, Max: 2200),
        new("miesiac", translator.T("vat.pole.miesiac"), ReportParameterType.Number, Min: 1, Max: 12),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        var bledy = LiczbyCalkowite.Where(n => parameters.Number(n) is { } l && l != decimal.Truncate(l))
            .ToDictionary(n => $"parametry.{n}", _ => new[] { translator.T("kpir.raport.liczba_calkowita") });
        if (bledy.Count > 0)
        {
            return Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", bledy);
        }

        var rejestr = Enum.Parse<RejestrVat>(parameters.Choice("rejestr")!);
        var rok = (int)parameters.Number("rok")!.Value;
        var miesiac = (int?)parameters.Number("miesiac");
        var zakup = rejestr == RejestrVat.Zakup;
        var zapisy = (await vat.UjeteAsync(new DateOnly(rok, miesiac ?? 1, 1), new DateOnly(rok, miesiac ?? 12, 1), cancellationToken).ConfigureAwait(false))
            .Where(z => z.Rejestr == rejestr).OrderBy(z => z.Miesiac).ThenBy(z => z.DataVat).ThenBy(z => z.Numer, StringComparer.Ordinal).ToList();
        List<ReportColumn> kolumny =
        [
            Kolumna("lp", "vat.pole.lp", ReportColumnType.Whole), Kolumna("miesiac", "vat.pole.miesiac", ReportColumnType.Text),
            Kolumna("dataVat", "vat.pole.data_vat", ReportColumnType.Date), Kolumna("dataWystawienia", "faktura.pole.data_wystawienia", ReportColumnType.Date),
            Kolumna("numer", "vat.pole.numer", ReportColumnType.Text), Kolumna("numerKsef", "zakup.pole.numer_ksef", ReportColumnType.Text),
            Kolumna("kontrahent", "vat.pole.kontrahent", ReportColumnType.Text), Kolumna("nip", "vat.pole.nip", ReportColumnType.Text),
            Kolumna("rodzaj", "vat.pole.rodzaj", ReportColumnType.Text), Kolumna("stawka", "faktura.pozycja.stawka", ReportColumnType.Text),
            Kolumna("netto", "faktura.pole.netto", ReportColumnType.Money), Kolumna("vat", "faktura.pole.vat", ReportColumnType.Money),
        ];
        if (zakup)
        {
            kolumny.Add(Kolumna("odliczenie", "vat.pole.kwota_podatku", ReportColumnType.Money));
        }

        var wiersze = new List<IReadOnlyList<object?>>();
        var lp = 0;
        foreach (var z in zapisy)
        {
            lp++;
            foreach (var s in z.Stawki)
            {
                if (wiersze.Count >= context.MaxRows)
                {
                    return new ReportResult(kolumny, wiersze, Truncated: true);
                }

                object?[] wiersz =
                [
                    lp, z.Miesiac?.ToString("yyyy-MM", CultureInfo.InvariantCulture), z.DataVat, z.DataWystawienia, z.Numer, z.NumerKsef, z.Kontrahent?.Nazwa, z.Kontrahent?.Nip,
                    translator.T($"vat.rodzaj.{z.Rodzaj}"), s.Stawka, s.Netto, s.Vat,
                ];
                wiersze.Add(zakup ? [.. wiersz, s.Odliczenie] : wiersz);
            }
        }

        var stawki = zapisy.SelectMany(z => z.Stawki).ToList();
        object?[] sumy = [null, null, null, null, translator.T("vat.raport.razem"), null, null, null, null, null, stawki.Sum(s => s.Netto), stawki.Sum(s => s.Vat)];
        return new ReportResult(kolumny, wiersze, Totals: zakup ? [.. sumy, stawki.Sum(s => s.Odliczenie)] : sumy);
    }

    private ReportColumn Kolumna(string kod, string etykieta, ReportColumnType typ) => new(kod, translator.T(etykieta), typ);
}
