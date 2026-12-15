using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

/// <summary>Klucze reguł KPiR (etap 07a-0) — wartości wyłącznie w danych <c>Reguly/Dane/kpir/*.json</c>, zweryfikowane (V-01, V-18).</summary>
public static class KpirRuleKeys
{
    public static readonly RuleKey<WzorKpir> Wzor = new("kpir.wzor");

    public static readonly RuleKey<IReadOnlyList<PodstawaDowoduWewnetrznego>> PodstawyDowoduWewnetrznego = new("kpir.podstawy_dowodu_wewnetrznego");

    public static readonly RuleKey<IReadOnlyList<PrzyczynaSpisuZNatury>> PrzyczynySpisuZNatury = new("kpir.przyczyny_spisu_z_natury");

    public static readonly RuleKey<IReadOnlyList<TerminZapisuKpir>> TerminyZapisow = new("kpir.terminy_zapisow");

    public static readonly RuleKey<int> SpisTerminWycenyDni = new("kpir.spis_termin_wyceny_dni");
}

internal sealed class KpirRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KpirRuleKeys.Wzor.Name, typeof(WzorKpir), "Wzór podatkowej księgi przychodów i rozchodów: kolumny, sumy, mapowanie na JPK_PKPIR", "wzór"),
        new(KpirRuleKeys.PodstawyDowoduWewnetrznego.Name, typeof(IReadOnlyList<PodstawaDowoduWewnetrznego>), "Dopuszczalne podstawy dowodu wewnętrznego", "słownik"),
        new(KpirRuleKeys.PrzyczynySpisuZNatury.Name, typeof(IReadOnlyList<PrzyczynaSpisuZNatury>), "Przyczyny sporządzenia spisu z natury", "słownik"),
        new(KpirRuleKeys.TerminyZapisow.Name, typeof(IReadOnlyList<TerminZapisuKpir>), "Terminy dokonywania zapisów w księdze", "słownik"),
        new(KpirRuleKeys.SpisTerminWycenyDni.Name, typeof(int), "Termin wyceny spisu z natury od dnia jego zakończenia", "dni"),
    ];
}

internal sealed class KpirPermissionProvider : IPermissionProvider
{
    public string Modul => "Kpir";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("kpir", "odczyt", "Podgląd podatkowej księgi przychodów i rozchodów, jej wzoru i słowników"),
    ];
}

public sealed record PoleKpirDto(
    int Kolumna, string Kod, string Etykieta, string EtykietaKlucz, string Rodzaj, string Grupa, string GrupaEtykieta, string Sumowanie,
    IReadOnlyList<string> SumaZ, bool PustyDlaZapisowZbiorczych, bool PustyGdyIdentyfikator, IReadOnlyList<string> PolaJpk);

public sealed record WzorKpirDto(string Wersja, string? StrukturaJpk, DateOnly NaDzien, DateOnly ObowiazujeOd, DateOnly? ObowiazujeDo, ZrodloReguly Zrodlo, IReadOnlyList<PoleKpirDto> Pola);

public sealed record PozycjaSlownikaKpirDto(string Kod, string Etykieta, string Jednostka, IReadOnlyList<string> WymaganePola, string? Rodzaj, int? Dzien);

public sealed record SlownikiKpirDto(
    DateOnly NaDzien,
    IReadOnlyList<PozycjaSlownikaKpirDto> PodstawyDowoduWewnetrznego,
    IReadOnlyList<PozycjaSlownikaKpirDto> PrzyczynySpisuZNatury,
    IReadOnlyList<PozycjaSlownikaKpirDto> TerminyZapisow,
    int SpisTerminWycenyDni);

/// <summary>Wzór księgi obowiązujący w danym dniu (domyślnie dziś) — dane do formularzy, wydruku i JPK; etykiety w języku użytkownika.</summary>
[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record PobierzWzorKpir(DateOnly? NaDzien) : IQuery<WzorKpirDto>, ITenantScoped;

/// <summary>Słowniki KPiR obowiązujące w danym dniu (domyślnie dziś).</summary>
[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record PobierzSlownikiKpir(DateOnly? NaDzien) : IQuery<SlownikiKpirDto>, ITenantScoped;

public sealed class PobierzWzorKpirValidator : AbstractValidator<PobierzWzorKpir>
{
    public PobierzWzorKpirValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

public sealed class PobierzSlownikiKpirValidator : AbstractValidator<PobierzSlownikiKpir>
{
    public PobierzSlownikiKpirValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

internal static class KpirDaty
{
    public static bool WZakresie(DateOnly? data) => data is null || (data.Value.Year >= 2000 && data.Value.Year <= 2200);

    public static DateOnly Dzien(DateOnly? data, TimeProvider time) => data ?? DateOnly.FromDateTime(time.GetLocalNow().DateTime);
}

internal sealed class PobierzWzorKpirHandler(IRuleSetResolver resolver, IRuleStore store, ITranslator translator, TimeProvider time)
    : IRequestHandler<PobierzWzorKpir, Result<WzorKpirDto>>
{
    public async Task<Result<WzorKpirDto>> Handle(PobierzWzorKpir request, CancellationToken cancellationToken)
    {
        var dzien = KpirDaty.Dzien(request.NaDzien, time);
        var reguly = await resolver.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        var wzor = reguly.Get(KpirRuleKeys.Wzor);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var poprawny = wzor.Value.Waliduj();
        if (poprawny.IsFailure)
        {
            return poprawny.Error;
        }

        var rekord = HistoriaReguly.Rozwiaz(await store.ListAsync(KpirRuleKeys.Wzor.Name, cancellationToken).ConfigureAwait(false), KpirRuleKeys.Wzor.Name, dzien);
        if (rekord.IsFailure)
        {
            return rekord.Error;
        }

        var pola = wzor.Value.Pola
            .OrderBy(p => p.Kolumna)
            .Select(p => new PoleKpirDto(
                p.Kolumna, p.Kod, translator.T($"kpir.pole.{p.Kod}"), $"kpir.pole.{p.Kod}", p.Rodzaj.ToString(), p.Grupa.ToString(),
                translator.T($"kpir.grupa.{p.Grupa.ToString().ToLowerInvariant()}"), p.Sumowanie.ToString(), p.SumaZ ?? [],
                p.PustyDlaZapisowZbiorczych, p.PustyGdyIdentyfikator, p.PolaJpk ?? []))
            .ToList();
        return new WzorKpirDto(wzor.Value.Wersja, wzor.Value.StrukturaJpk, dzien, rekord.Value.ObowiazujeOd, rekord.Value.ObowiazujeDo, rekord.Value.Zrodlo, pola);
    }
}

internal sealed class PobierzSlownikiKpirHandler(IRuleSetResolver resolver, ITranslator translator, TimeProvider time)
    : IRequestHandler<PobierzSlownikiKpir, Result<SlownikiKpirDto>>
{
    public async Task<Result<SlownikiKpirDto>> Handle(PobierzSlownikiKpir request, CancellationToken cancellationToken)
    {
        var dzien = KpirDaty.Dzien(request.NaDzien, time);
        var reguly = await resolver.ForAsync(dzien, cancellationToken).ConfigureAwait(false);
        var podstawy = reguly.Get(KpirRuleKeys.PodstawyDowoduWewnetrznego);
        var przyczyny = reguly.Get(KpirRuleKeys.PrzyczynySpisuZNatury);
        var terminy = reguly.Get(KpirRuleKeys.TerminyZapisow);
        var wycena = reguly.Get(KpirRuleKeys.SpisTerminWycenyDni);
        var brak = podstawy.IsFailure ? podstawy.Error : przyczyny.IsFailure ? przyczyny.Error : terminy.IsFailure ? terminy.Error : wycena.IsFailure ? wycena.Error : null;
        if (brak is not null)
        {
            return brak;
        }

        var bledy = new[] { SlownikKpir.Waliduj(podstawy.Value), SlownikKpir.Waliduj(przyczyny.Value), SlownikKpir.Waliduj(terminy.Value) }.FirstOrDefault(r => r.IsFailure, Result.Success());
        if (bledy.IsFailure)
        {
            return bledy.Error;
        }

        return new SlownikiKpirDto(
            dzien,
            [.. podstawy.Value.Select(p => new PozycjaSlownikaKpirDto(p.Kod, translator.T($"kpir.dowod_wewnetrzny.{p.Kod}"), p.Jednostka, p.WymaganePola ?? [], null, null))],
            [.. przyczyny.Value.Select(p => new PozycjaSlownikaKpirDto(p.Kod, translator.T($"kpir.przyczyna_spisu.{p.Kod}"), p.Jednostka, [], null, null))],
            [.. terminy.Value.Select(t => new PozycjaSlownikaKpirDto(
                t.Kod, translator.T($"kpir.termin_zapisu.{t.Kod}", new Dictionary<string, object?> { ["dzien"] = t.Dzien }), t.Jednostka, [], t.Rodzaj.ToString(), t.Dzien))],
            wycena.Value);
    }
}
