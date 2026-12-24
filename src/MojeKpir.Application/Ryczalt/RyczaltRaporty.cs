using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Raporty;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt;

/// <summary>Ewidencja przychodów wg kolumn wzoru z rozporządzenia, z podsumowaniem — do wydruku i eksportu. Usługi pobierane przy wykonaniu, bo moduł może być wyłączony.</summary>
internal sealed class EwidencjaPrzychodowRaport(IServiceProvider services, ITranslator translator) : IReportDefinition
{
    public string Code => "ryczalt.ewidencja";

    public string Name => translator.T("ryczalt.raport.ewidencja.nazwa");

    public string Description => translator.T("ryczalt.raport.ewidencja.opis");

    public string? RequiredPermission => "ryczalt.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        new("rok", translator.T("ryczalt.pole.rok"), ReportParameterType.Number, Required: true, Min: 2000, Max: 2200),
        new("miesiac", translator.T("ryczalt.pole.miesiac"), ReportParameterType.Number, Min: 1, Max: 12),
    ];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var rok = RaportRyczaltu.Calkowita(parameters, "rok", translator);
        var miesiac = RaportRyczaltu.Calkowita(parameters, "miesiac", translator);
        if (rok.IsFailure || miesiac.IsFailure)
        {
            return rok.IsFailure ? rok.Error : miesiac.Error;
        }

        var wzor = (await services.GetRequiredService<IRuleSetResolver>().ForAsync(new DateOnly(rok.Value!.Value, 12, 31), cancellationToken).ConfigureAwait(false)).Get(RyczaltRuleKeys.Ewidencja);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var wpisy = (await services.GetRequiredService<IEwidencjaPrzychodowRepository>().ZaksiegowaneAsync(rok.Value.Value, cancellationToken).ConfigureAwait(false))
            .Where(w => miesiac.Value is null || w.Miesiac == miesiac.Value).ToList();
        var stopy = wzor.Value.Kolumny.Select(k => (Klucz: StopyRyczaltu.Klucz(k.Stopa), Etykieta: translator.T(EwidencjaKontekst.EtykietaKolumny(k)))).ToList();
        ReportColumn Kolumna(string klucz, ReportColumnType typ) => new(klucz, translator.T($"ryczalt.pole.{klucz}"), typ);
        return new ReportResult(
            [
                Kolumna("lp", ReportColumnType.Whole), Kolumna("data_wpisu", ReportColumnType.Date), Kolumna("data_przychodu", ReportColumnType.Date), Kolumna("numer_ksef", ReportColumnType.Text),
                Kolumna("numer_dowodu", ReportColumnType.Text), Kolumna("identyfikator_kontrahenta", ReportColumnType.Text),
                .. stopy.Select(s => new ReportColumn($"stopa_{s.Klucz}", s.Etykieta, ReportColumnType.Money)),
                Kolumna("razem", ReportColumnType.Money), Kolumna("uwagi", ReportColumnType.Text),
            ],
            [
                .. wpisy.Select(w => (IReadOnlyList<object?>)
                [
                    w.Lp, w.DataWpisu, w.DataPrzychodu, w.NumerKsef, w.NumerDowodu, w.IdentyfikatorKontrahenta is null ? null : $"{w.KodKraju}{w.IdentyfikatorKontrahenta}",
                    .. stopy.Select(s => (object?)(w.Kolumny.TryGetValue(s.Klucz, out var kwota) ? kwota : null)), w.Razem, w.Uwagi,
                ]),
            ],
            Totals: [null, null, null, null, translator.T("ryczalt.raport.suma"), null, .. stopy.Select(s => (object?)wpisy.Sum(w => w.Kolumny.GetValueOrDefault(s.Klucz))), wpisy.Sum(w => w.Razem), null]);
    }
}

/// <summary>Dane do zeznania PIT-28 wg stawek i razem.</summary>
internal sealed class ZeznanieRyczaltuRaport(IServiceProvider services, IBusinessCalendar kalendarz, ITranslator translator) : IReportDefinition
{
    public string Code => "ryczalt.zeznanie";

    public string Name => translator.T("ryczalt.raport.zeznanie.nazwa");

    public string Description => translator.T("ryczalt.raport.zeznanie.opis");

    public string? RequiredPermission => "ryczalt.odczyt";

    public IReadOnlyList<ReportParameterDefinition> Parameters => [new("rok", translator.T("ryczalt.pole.rok"), ReportParameterType.Number, Required: true, Min: 2000, Max: 2200)];

    public async Task<Result<ReportResult>> ExecuteAsync(ReportParameterValues parameters, ReportRunContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var rok = RaportRyczaltu.Calkowita(parameters, "rok", translator);
        if (rok.IsFailure)
        {
            return rok.Error;
        }

        var r = await services.GetRequiredService<LiczenieRyczaltu>().RokAsync(rok.Value!.Value, kalendarz.Today(), cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var k = r.Value.Kwoty;
        var pozycje = new List<(string Nazwa, decimal Kwota)>();
        foreach (var p in k.Pozycje)
        {
            var stopa = p.Stopa.ToString("0.##", translator.Culture);
            pozycje.Add((translator.T("ryczalt.raport.przychod_stawki", stopa), p.Przychod));
            pozycje.Add((translator.T("ryczalt.raport.odliczenia_stawki", stopa), p.Odliczenia));
            pozycje.Add((translator.T("ryczalt.raport.podstawa_stawki", stopa), p.Podstawa));
        }

        foreach (var (klucz, kwota) in new[]
        {
            ("przychod", k.Przychod), ("straty", k.Straty), ("skladki_spoleczne", k.SkladkiSpoleczne), ("skladka_zdrowotna", k.Zdrowotna), ("odliczenia", k.Odliczenia), ("podstawa", k.Podstawa),
            ("podatek", k.Podatek), ("nalezne", r.Value.Nalezne), ("wplacono", r.Value.Wplacono), ("do_zaplaty", Math.Max(k.Podatek - r.Value.Wplacono, 0m)),
            ("nadplata", Math.Max(r.Value.Wplacono - k.Podatek, 0m)),
        })
        {
            pozycje.Add((translator.T($"ryczalt.pole.{klucz}"), kwota));
        }

        return new ReportResult(
            [new("pozycja", translator.T("ryczalt.raport.pozycja"), ReportColumnType.Text), new("kwota", translator.T("ryczalt.raport.kwota"), ReportColumnType.Money)],
            [.. pozycje.Select(p => (IReadOnlyList<object?>)[p.Nazwa, p.Kwota])]);
    }
}

internal static class RaportRyczaltu
{
    internal static Result<int?> Calkowita(ReportParameterValues parametry, string nazwa, ITranslator translator)
    {
        var wartosc = parametry.Number(nazwa);
        return wartosc is { } w && w != decimal.Truncate(w)
            ? Error.Validation("raporty.parametry", "Parametry raportu są niepoprawne.", new Dictionary<string, string[]> { [$"parametry.{nazwa}"] = [translator.T("kpir.raport.liczba_calkowita")] })
            : (int?)wartosc;
    }
}
