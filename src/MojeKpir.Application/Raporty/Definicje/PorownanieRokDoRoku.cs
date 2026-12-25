using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Raporty.Definicje;
using MojeKpir.Application.Raporty.Zrodla;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Raporty;

/// <summary>Wielkość liczona po miesiącach, którą raport „rok do roku” umie porównać. Nowa metryka = nowa klasa (także w pluginie).</summary>
public interface IMetrykaMiesieczna
{
    string Kod { get; }

    string Nazwa { get; }

    string RequiredPermission { get; }

    /// <summary>Dwanaście kwot w złotych, od stycznia do grudnia.</summary>
    Task<Result<IReadOnlyList<decimal>>> MiesiaceAsync(int rok, CancellationToken cancellationToken);
}

/// <summary>Porównanie wybranej wielkości miesiąc do miesiąca z rokiem poprzednim. Uprawnienie zależy od metryki.</summary>
internal sealed class PorownanieRokDoRokuRaport(IEnumerable<IMetrykaMiesieczna> metryki, IBusinessCalendar kalendarz, ITranslator translator) : RaportRoczny(kalendarz, translator)
{
    private readonly List<IMetrykaMiesieczna> _metryki = [.. metryki.OrderBy(m => m.Kod, StringComparer.Ordinal)];

    public override string Code => "porownanie.rok_do_roku";

    public override string? RequiredPermission => null;

    public override IReadOnlyList<ReportParameterDefinition> Parameters =>
    [
        .. base.Parameters,
        new("metryka", Translator.T("raport.parametr.metryka"), ReportParameterType.Choice, Required: true, Options: [.. _metryki.Select(m => new ReportParameterOption(m.Kod, m.Nazwa))]),
    ];

    public override bool IsAvailable(Func<string, bool> hasPermission) => _metryki.Any(m => hasPermission(m.RequiredPermission));

    protected override async Task<Result<ReportResult>> RokAsync(int rok, ReportParameterValues parametry, ReportRunContext context, CancellationToken ct)
    {
        var metryka = _metryki.First(m => m.Kod == parametry.Choice("metryka"));
        if (!context.HasPermission(metryka.RequiredPermission))
        {
            return Error.Forbidden("raporty.brak_uprawnienia_danych", "Nie masz uprawnień do danych wybranych w raporcie.");
        }

        var biezacy = await metryka.MiesiaceAsync(rok, ct).ConfigureAwait(false);
        var poprzedni = await metryka.MiesiaceAsync(rok - 1, ct).ConfigureAwait(false);
        if (biezacy.IsFailure || poprzedni.IsFailure)
        {
            return biezacy.IsFailure ? biezacy.Error : poprzedni.Error;
        }

        ReportColumn Rok(string klucz, int r) => new(klucz, r.ToString(CultureInfo.InvariantCulture), ReportColumnType.Money);
        static object?[] Wiersz(string? miesiac, decimal teraz, decimal wtedy) =>
            [miesiac, teraz, wtedy, teraz - wtedy, wtedy == 0m ? null : decimal.Round((teraz - wtedy) / Math.Abs(wtedy) * 100m, 1, MidpointRounding.AwayFromZero)];
        return new ReportResult(
            [Tekst("miesiac"), Rok("rok", rok), Rok("rokPoprzedni", rok - 1), Kwota("roznica"), new("zmianaProc", Translator.T("raport.kolumna.zmianaProc"), ReportColumnType.Number)],
            [.. Enumerable.Range(1, 12).Select(m => (IReadOnlyList<object?>)Wiersz(m.ToString("D2", CultureInfo.InvariantCulture), biezacy.Value[m - 1], poprzedni.Value[m - 1]))],
            Totals: Wiersz(null, biezacy.Value.Sum(), poprzedni.Value.Sum()), Chart: new ReportChart(["miesiac"], ["rok", "rokPoprzedni"]));
    }
}

internal abstract class MetrykaMiesieczna(ITranslator translator) : IMetrykaMiesieczna
{
    public abstract string Kod { get; }

    public string Nazwa => translator.T($"raport.metryka.{Kod}");

    public abstract string RequiredPermission { get; }

    public abstract Task<Result<IReadOnlyList<decimal>>> MiesiaceAsync(int rok, CancellationToken cancellationToken);

    protected static Result<IReadOnlyList<decimal>> Zbierz(IEnumerable<(int Miesiac, decimal Kwota)> dane)
    {
        var wynik = new decimal[12];
        foreach (var (miesiac, kwota) in dane)
        {
            wynik[miesiac - 1] += kwota;
        }

        return wynik;
    }
}

internal sealed class PrzychodyKpirMetryka(IWpisKpirRepository wpisy, IRuleSetResolver reguly, ITranslator translator) : MetrykaMiesieczna(translator)
{
    public override string Kod => "kpir_przychody";

    public override string RequiredPermission => "kpir.odczyt";

    public override async Task<Result<IReadOnlyList<decimal>>> MiesiaceAsync(int rok, CancellationToken cancellationToken)
    {
        var dane = await KpirPrzychodyKosztyRaport.MiesiaceAsync(wpisy, reguly, rok, cancellationToken).ConfigureAwait(false);
        return dane.IsFailure ? dane.Error : dane.Value.Przychody;
    }
}

internal sealed class KosztyKpirMetryka(IWpisKpirRepository wpisy, IRuleSetResolver reguly, ITranslator translator) : MetrykaMiesieczna(translator)
{
    public override string Kod => "kpir_koszty";

    public override string RequiredPermission => "kpir.odczyt";

    public override async Task<Result<IReadOnlyList<decimal>>> MiesiaceAsync(int rok, CancellationToken cancellationToken)
    {
        var dane = await KpirPrzychodyKosztyRaport.MiesiaceAsync(wpisy, reguly, rok, cancellationToken).ConfigureAwait(false);
        return dane.IsFailure ? dane.Error : dane.Value.Koszty;
    }
}

internal sealed class PrzychodyRyczaltMetryka(IServiceProvider services, ITranslator translator) : MetrykaMiesieczna(translator)
{
    public override string Kod => "ryczalt_przychody";

    public override string RequiredPermission => "ryczalt.odczyt";

    public override async Task<Result<IReadOnlyList<decimal>>> MiesiaceAsync(int rok, CancellationToken cancellationToken) =>
        Zbierz((await services.GetRequiredService<IEwidencjaPrzychodowRepository>().ZaksiegowaneAsync(rok, cancellationToken).ConfigureAwait(false)).Select(w => (w.Miesiac, w.Razem)));
}

internal sealed class SprzedazNettoMetryka(IFakturaRepository faktury, Microsoft.Extensions.Options.IOptions<RaportyOptions> options, ITranslator translator) : MetrykaMiesieczna(translator)
{
    public override string Kod => "sprzedaz_netto";

    public override string RequiredPermission => "faktury.odczyt";

    public override async Task<Result<IReadOnlyList<decimal>>> MiesiaceAsync(int rok, CancellationToken cancellationToken)
    {
        var limit = options.Value.MaksRekordowZrodla;
        var lista = await FakturyZrodlo.WystawioneAsync(faktury, new DateOnly(rok, 1, 1), new DateOnly(rok, 12, 31), limit, cancellationToken).ConfigureAwait(false);
        if (lista.Count > limit)
        {
            return RaportySupport.ZaDuzoDanych;
        }

        return lista.FirstOrDefault(f => f.PodsumowaniePln is null) is { } bezKursu
            ? Error.BusinessRule("raporty.brak_kursu", $"Faktura {bezKursu.Numer} nie ma kursu waluty, więc sumy w złotych byłyby niepełne.").WithArgs(("numer", bezKursu.Numer))
            : Zbierz(lista.Select(f => (f.DataWystawienia.Month, f.PodsumowaniePln!.Sum(s => s.Netto))));
    }
}
