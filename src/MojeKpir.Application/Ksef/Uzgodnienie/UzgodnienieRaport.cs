using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

/// <summary>Uzgodnienie z KSeF do pobrania i wydruku: różnice z okresu z wyjaśnieniami. Bez dat — poprzedni miesiąc.</summary>
internal sealed class UzgodnienieRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : IReportDefinition
{
    public string Code => "ksef.uzgodnienie";

    public string Name => translator.T("ksef.raport.uzgodnienie.nazwa");

    public string Description => translator.T("ksef.raport.uzgodnienie.opis");

    public string? RequiredPermission => "ksef.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters
    {
        get
        {
            var dzis = kalendarz.Today();
            var miesiac = new DateOnly(dzis.Year, dzis.Month, 1).AddMonths(-1);
            return
            [
                new("od", translator.T("ksef.filtr.od"), ReportParameterType.Date, Required: true, Default: miesiac.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                new("do", translator.T("ksef.filtr.do"), ReportParameterType.Date, Required: true, Default: miesiac.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                new("strona", translator.T("ksef.kolumna.strona"), ReportParameterType.Choice,
                    Options: [.. Enum.GetNames<StronaUzgodnienia>().Select(n => new ReportParameterOption(n, translator.T($"ksef.uzgodnienie.strona.{n}")))]),
                new("stan", translator.T("ksef.kolumna.status"), ReportParameterType.Choice,
                    Options: [.. new[] { UzgodnienieSupport.Otwarta, UzgodnienieSupport.Wyjasniona }.Select(n => new ReportParameterOption(n, translator.T($"ksef.uzgodnienie.stan.{n}")))]),
            ];
        }
    }

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(context);
        var (od, doDnia) = (parameters.Date("od")!.Value, parameters.Date("do")!.Value);
        if (UzgadnianieKsef.Sprawdz(od, doDnia) is { IsFailure: true } okres)
        {
            return Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", new Dictionary<string, string[]> { ["parametry.do"] = [translator.Translate(okres.Error)] });
        }

        var (sprzedaz, zakupy) = (context.HasPermission("faktury.odczyt"), context.HasPermission("zakupy.odczyt"));
        if (!sprzedaz && !zakupy)
        {
            return UzgodnienieSupport.BrakDostepu;
        }

        var strona = parameters.Choice("strona");
        var wynik = await services.GetRequiredService<UzgadnianieKsef>().PoliczAsync(
            od, doDnia, sprzedaz && strona != nameof(StronaUzgodnienia.Zakupy), zakupy && strona != nameof(StronaUzgodnienia.Sprzedaz), cancellationToken).ConfigureAwait(false);
        ReportColumn Kolumna(string klucz, string etykieta, ReportColumnType typ = ReportColumnType.Text) => new(klucz, translator.T(etykieta), typ);
        List<ReportColumn> kolumny =
        [
            Kolumna("strona", "ksef.kolumna.strona"), Kolumna("roznica", "ksef.kolumna.roznica"), Kolumna("waga", "ksef.kolumna.waga"), Kolumna("stan", "ksef.kolumna.status"),
            Kolumna("data", "ksef.kolumna.data_wystawienia", ReportColumnType.Date), Kolumna("numer", "ksef.kolumna.numer_faktury"), Kolumna("numerKsef", "ksef.kolumna.numer_ksef"),
            Kolumna("kontrahent", "ksef.kolumna.kontrahent"), Kolumna("nip", "ksef.kolumna.kontrahent_nip"), Kolumna("kwota", "ksef.kolumna.brutto", ReportColumnType.Money),
            Kolumna("waluta", "ksef.kolumna.waluta"), Kolumna("opis", "ksef.kolumna.opis_roznicy"), Kolumna("coZrobic", "ksef.kolumna.co_zrobic"), Kolumna("wyjasnienie", "ksef.kolumna.wyjasnienie"),
        ];
        var pasujace = SzukajRoznicKsefHandler.Filtruj(wynik.Roznice, parameters.Choice("stan"), null, null).ToList();
        return new ReportResult(
            kolumny,
            [
                .. pasujace.Take(context.MaxRows).Select(r => (Dto: UzgodnienieSupport.Dto(r, translator), r.Wyjasnienie)).Select(x => (IReadOnlyList<object?>)
                [
                    translator.T($"ksef.uzgodnienie.strona.{x.Dto.Strona}"), x.Dto.Tytul, translator.T($"ksef.uzgodnienie.waga.{x.Dto.Waga}"), translator.T($"ksef.uzgodnienie.stan.{x.Dto.Stan}"),
                    x.Dto.Data, x.Dto.Numer, x.Dto.NumerKsef, x.Dto.Kontrahent, x.Dto.KontrahentNip, x.Dto.Kwota, x.Dto.Waluta, x.Dto.Opis, x.Dto.CoZrobic, x.Wyjasnienie?.Uzasadnienie,
                ]),
            ],
            pasujace.Count > context.MaxRows);
    }
}
