using System.Globalization;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

/// <summary>Klucze reguł ewidencji towarzyszących księdze (etap 07b-1, ADR-070) — wartości wyłącznie w danych <c>Reguly/Dane/kpir/ewidencje.json</c>.</summary>
public static class KpirEwidencjeRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy>> RodzajePozycji = new("kpir.rodzaje_pozycji_ewidencji_sprzedazy");

    public static readonly RuleKey<RegulaMetodyKasowej> MetodaKasowa = new("kpir.metoda_kasowa");
}

internal sealed class KpirEwidencjeRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KpirEwidencjeRuleKeys.RodzajePozycji.Name, typeof(IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy>), "Rodzaje pozycji zestawienia sprzedaży i ewidencji raportów fiskalnych", "słownik"),
        new(KpirEwidencjeRuleKeys.MetodaKasowa.Name, typeof(RegulaMetodyKasowej), "Metoda kasowa PIT: limit przychodów, termin oświadczenia, termin powstania przychodu", "warunki"),
    ];
}

internal sealed class KpirEwidencjePermissionProvider : IPermissionProvider
{
    public string Modul => "Kpir";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("kpir", "ewidencje", "Prowadzenie zestawienia sprzedaży, raportów fiskalnych, ewidencji faktur kasowych i metody kasowej"),
    ];
}

public interface IEwidencjaSprzedazyRepository
{
    void Add(EwidencjaSprzedazyKpir ewidencja);

    void Remove(EwidencjaSprzedazyKpir ewidencja);

    Task<EwidencjaSprzedazyKpir?> GetAsync(EwidencjaSprzedazyId id, CancellationToken cancellationToken);

    Task<bool> IstniejeAsync(RodzajEwidencjiSprzedazy rodzaj, int rok, int miesiac, CancellationToken cancellationToken);

    /// <summary>Ewidencje roku (opcjonalnie jednego rodzaju) wg miesiąca.</summary>
    Task<IReadOnlyList<EwidencjaSprzedazyKpir>> ListAsync(int rok, RodzajEwidencjiSprzedazy? rodzaj, CancellationToken cancellationToken);
}

// ---------- DTO ----------

public sealed record DanePozycjiEwidencjiSprzedazyDto(string? Rodzaj, DateOnly Data, decimal Kwota, string? Numer = null, string? OznaczenieRaportu = null, string? Przyczyna = null)
{
    internal DanePozycjiEwidencjiSprzedazy DoDomeny() => new(Rodzaj, Data, Kwota, Numer, OznaczenieRaportu, Przyczyna);
}

/// <summary>Ewidencja miesiąca: rodzaj (<c>ZestawienieSprzedazy</c> | <c>KasaRejestrujaca</c>), rok, miesiąc i pozycje.</summary>
public sealed record DaneEwidencjiSprzedazyDto(string? Rodzaj, int Rok, int Miesiac, IReadOnlyList<DanePozycjiEwidencjiSprzedazyDto>? Pozycje, string? Uwagi = null);

public sealed record PozycjaEwidencjiSprzedazyDto(
    int Lp, string Rodzaj, string RodzajEtykieta, DateOnly Data, decimal Kwota, decimal KwotaWKsiedze, string? Numer, string? OznaczenieRaportu, string? Przyczyna);

public sealed record EwidencjaSprzedazyDto(
    Guid Id, string Rodzaj, int Rok, int Miesiac, string Status, IReadOnlyList<PozycjaEwidencjiSprzedazyDto> Pozycje, decimal Suma, string? Uwagi,
    IReadOnlyList<Guid> WpisyKpir, DateTimeOffset UtworzonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjeSprzedazySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    /// <summary>DTO z <c>Lp</c> przesuniętym o liczbę pozycji wcześniejszych miesięcy (numeracja ciągła w roku — <see cref="EwidencjeSprzedazySupport.PrzesuniecieLpAsync"/>).</summary>
    internal static async Task<EwidencjaSprzedazyDto> ZAsync(EwidencjaSprzedazyKpir e, IEwidencjaSprzedazyRepository ewidencje, ITranslator translator, CancellationToken ct) =>
        Z(e, translator, await EwidencjeSprzedazySupport.PrzesuniecieLpAsync(ewidencje, e, ct).ConfigureAwait(false));

    internal static EwidencjaSprzedazyDto Z(EwidencjaSprzedazyKpir e, ITranslator translator, int przesuniecieLp) => new(
        e.Id.Value, e.Rodzaj.ToString(), e.Rok, e.Miesiac, EwidencjeSprzedazySupport.Status(e),
        [.. e.Pozycje.Select(p => new PozycjaEwidencjiSprzedazyDto(
            p.Lp + przesuniecieLp, p.Rodzaj, translator.T($"kpir.pozycja_ewidencji.{p.Rodzaj}"), p.Data, p.Kwota, p.KwotaWKsiedze, p.Numer, p.OznaczenieRaportu, p.Przyczyna))],
        e.Suma, e.Uwagi, e.WpisyKpir, e.UtworzonoO);
}

public sealed record EwidencjaSprzedazyPodsumowanieDto(Guid Id, string Rodzaj, int Rok, int Miesiac, string Okres, int LiczbaPozycji, decimal Suma, string Status);

public sealed record RodzajPozycjiEwidencjiDto(
    string Kod, string Etykieta, string Jednostka, string Ewidencja, string Wpis, string PoleKsiegi, int Znak, bool WymagaNumeru, bool WymagaOznaczeniaRaportu,
    bool WymagaPrzyczyny, bool NaKoniecMiesiaca, IReadOnlyList<string> Wyklucza);

// ---------- Wsparcie ----------

public static class EwidencjeSprzedazySupport
{
    public const string TypZasobu = "ewidencja-sprzedazy-kpir";

    public static readonly Error NieIstnieje = Error.NotFound("kpir.ewidencja_nie_istnieje", "Ewidencja sprzedaży nie istnieje.");

    public static string Status(EwidencjaSprzedazyKpir e) => e.Wpisana ? "Wpisana" : "Otwarta";

    /// <summary>
    /// Liczba porządkowa zestawienia sprzedaży (§ 17 ust. 1) jest ciągła od początku roku (decyzja właściciela 2026-12-17, P-13; zestawienie zakładane
    /// na 1 stycznia — § 19): domena numeruje pozycje w obrębie miesiąca, a widok dodaje liczbę pozycji zestawień wcześniejszych miesięcy roku.
    /// Ewidencja raportów fiskalnych zachowuje numerację miesięczną.
    /// </summary>
    public static async Task<int> PrzesuniecieLpAsync(IEwidencjaSprzedazyRepository ewidencje, EwidencjaSprzedazyKpir e, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(ewidencje);
        ArgumentNullException.ThrowIfNull(e);
        if (e.Rodzaj != RodzajEwidencjiSprzedazy.ZestawienieSprzedazy || e.Miesiac == 1)
        {
            return 0;
        }

        var rok = await ewidencje.ListAsync(e.Rok, RodzajEwidencjiSprzedazy.ZestawienieSprzedazy, ct).ConfigureAwait(false);
        return rok.Where(x => x.Miesiac < e.Miesiac).Sum(x => x.Pozycje.Count);
    }

    public static RodzajEwidencjiSprzedazy? Rodzaj(string? wartosc) =>
        Enum.TryParse<RodzajEwidencjiSprzedazy>(wartosc, ignoreCase: false, out var r) && Enum.IsDefined(r) && !int.TryParse(wartosc, out _) ? r : null;

    /// <summary>Rodzaje pozycji obowiązujące w dniu (koniec miesiąca ewidencji) — z walidacją spójności danych reguły.</summary>
    public static async Task<Result<IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy>>> RodzajeAsync(IRuleSetResolver reguly, DateOnly data, CancellationToken ct)
    {
        var rodzaje = (await reguly.ForAsync(data, ct).ConfigureAwait(false)).Get(KpirEwidencjeRuleKeys.RodzajePozycji);
        if (rodzaje.IsFailure)
        {
            return rodzaje.Error;
        }

        var poprawne = SlownikKpir.Waliduj(rodzaje.Value);
        if (poprawne.IsFailure)
        {
            return poprawne.Error;
        }

        var kody = rodzaje.Value.Select(r => r.Kod).ToHashSet(StringComparer.Ordinal);
        return rodzaje.Value.Any(r => r.Znak is not (1 or -1) || string.IsNullOrWhiteSpace(r.PoleKsiegi) || !Enum.IsDefined(r.Ewidencja) || !Enum.IsDefined(r.Wpis)
                || (r.Wyklucza ?? []).Any(w => !kody.Contains(w)))
            ? Error.Validation("kpir.slownik_niepoprawny", "Rodzaje pozycji ewidencji sprzedaży w danych są niespójne (znak ±1, pole księgi, wykluczenia).")
            : Result<IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy>>.Success(rodzaje.Value);
    }

    /// <summary>Zwolnienie powiązania z księgą, gdy żaden z zapisów utworzonych z ewidencji już nie istnieje (usunięte z bufora).</summary>
    public static async Task OdswiezWpisyAsync(EwidencjaSprzedazyKpir e, IWpisKpirRepository wpisy, CancellationToken ct)
    {
        if (e.Wpisana && (await wpisy.GetManyAsync(e.WpisyKpir.ToList(), ct).ConfigureAwait(false)).Count == 0)
        {
            e.ZwolnijWpisy();
        }
    }
}

public sealed class DaneEwidencjiSprzedazyDtoValidator : AbstractValidator<DaneEwidencjiSprzedazyDto>
{
    public DaneEwidencjiSprzedazyDtoValidator()
    {
        RuleFor(x => x.Rodzaj).Must(r => EwidencjeSprzedazySupport.Rodzaj(r) is not null).WithErrorCode("kpir.ewidencja_rodzaj")
            .WithMessage("Rodzaj ewidencji: ZestawienieSprzedazy albo KasaRejestrujaca.");
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.Miesiac).InclusiveBetween(1, 12).WithErrorCode("kpir.okres").WithMessage("Miesiąc 1–12.");
        RuleFor(x => x.Pozycje).Must(p => p is null || p.Count <= EwidencjaSprzedazyKpir.MaksymalnaLiczbaPozycji)
            .WithMessage($"Najwyżej {EwidencjaSprzedazyKpir.MaksymalnaLiczbaPozycji} pozycji.");
    }
}

// ---------- Zapytania ----------

[RequiresPermission("kpir.odczyt")]
public sealed record ListaEwidencjiSprzedazy(int Rok, string? Rodzaj) : IQuery<IReadOnlyList<EwidencjaSprzedazyPodsumowanieDto>>, ITenantScoped;

public sealed class ListaEwidencjiSprzedazyValidator : AbstractValidator<ListaEwidencjiSprzedazy>
{
    public ListaEwidencjiSprzedazyValidator()
    {
        RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
        RuleFor(x => x.Rodzaj).Must(r => string.IsNullOrEmpty(r) || EwidencjeSprzedazySupport.Rodzaj(r) is not null).WithErrorCode("kpir.ewidencja_rodzaj")
            .WithMessage("Rodzaj ewidencji: ZestawienieSprzedazy albo KasaRejestrujaca.");
    }
}

internal sealed class ListaEwidencjiSprzedazyHandler(IEwidencjaSprzedazyRepository ewidencje)
    : IRequestHandler<ListaEwidencjiSprzedazy, Result<IReadOnlyList<EwidencjaSprzedazyPodsumowanieDto>>>
{
    public async Task<Result<IReadOnlyList<EwidencjaSprzedazyPodsumowanieDto>>> Handle(ListaEwidencjiSprzedazy request, CancellationToken cancellationToken)
    {
        var lista = await ewidencje.ListAsync(request.Rok, EwidencjeSprzedazySupport.Rodzaj(request.Rodzaj), cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<EwidencjaSprzedazyPodsumowanieDto>>.Success(
        [
            .. lista.Select(e => new EwidencjaSprzedazyPodsumowanieDto(
                e.Id.Value, e.Rodzaj.ToString(), e.Rok, e.Miesiac, $"{e.Rok:D4}-{e.Miesiac:D2}", e.Pozycje.Count, e.Suma, EwidencjeSprzedazySupport.Status(e))),
        ]);
    }
}

[RequiresPermission("kpir.odczyt")]
public sealed record PobierzEwidencjeSprzedazy(Guid Id) : IQuery<EwidencjaSprzedazyDto>, ITenantScoped;

internal sealed class PobierzEwidencjeSprzedazyHandler(IEwidencjaSprzedazyRepository ewidencje, ITranslator translator)
    : IRequestHandler<PobierzEwidencjeSprzedazy, Result<EwidencjaSprzedazyDto>>
{
    public async Task<Result<EwidencjaSprzedazyDto>> Handle(PobierzEwidencjeSprzedazy request, CancellationToken cancellationToken) =>
        await ewidencje.GetAsync(new EwidencjaSprzedazyId(request.Id), cancellationToken).ConfigureAwait(false) is { } e
            ? await EwidencjaSprzedazyDto.ZAsync(e, ewidencje, translator, cancellationToken).ConfigureAwait(false)
            : EwidencjeSprzedazySupport.NieIstnieje;
}

/// <summary>Rodzaje pozycji ewidencji sprzedaży (§ 12, § 17) obowiązujące w danym dniu (domyślnie dziś) — słownik formularza.</summary>
[RequiresPermission("kpir.odczyt")]
public sealed record RodzajePozycjiEwidencjiSprzedazy(DateOnly? NaDzien) : IQuery<IReadOnlyList<RodzajPozycjiEwidencjiDto>>, ITenantScoped;

public sealed class RodzajePozycjiEwidencjiSprzedazyValidator : AbstractValidator<RodzajePozycjiEwidencjiSprzedazy>
{
    public RodzajePozycjiEwidencjiSprzedazyValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

internal sealed class RodzajePozycjiEwidencjiSprzedazyHandler(IRuleSetResolver reguly, ITranslator translator, TimeProvider time)
    : IRequestHandler<RodzajePozycjiEwidencjiSprzedazy, Result<IReadOnlyList<RodzajPozycjiEwidencjiDto>>>
{
    public async Task<Result<IReadOnlyList<RodzajPozycjiEwidencjiDto>>> Handle(RodzajePozycjiEwidencjiSprzedazy request, CancellationToken cancellationToken)
    {
        var rodzaje = await EwidencjeSprzedazySupport.RodzajeAsync(reguly, KpirDaty.Dzien(request.NaDzien, time), cancellationToken).ConfigureAwait(false);
        return rodzaje.IsFailure
            ? rodzaje.Error
            : Result<IReadOnlyList<RodzajPozycjiEwidencjiDto>>.Success(
            [
                .. rodzaje.Value.Select(r => new RodzajPozycjiEwidencjiDto(
                    r.Kod, translator.T($"kpir.pozycja_ewidencji.{r.Kod}"), r.Jednostka, r.Ewidencja.ToString(), r.Wpis.ToString(), r.PoleKsiegi, r.Znak, r.WymagaNumeru,
                    r.WymagaOznaczeniaRaportu, r.WymagaPrzyczyny, r.NaKoniecMiesiaca, r.Wyklucza ?? [])),
            ]);
    }
}

// ---------- Komendy ----------

[RequiresPermission("kpir.ewidencje")]
public sealed record UtworzEwidencjeSprzedazy(DaneEwidencjiSprzedazyDto Dane) : ICommand<EwidencjaSprzedazyDto>, ITenantScoped;

public sealed class UtworzEwidencjeSprzedazyValidator : AbstractValidator<UtworzEwidencjeSprzedazy>
{
    public UtworzEwidencjeSprzedazyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneEwidencjiSprzedazyDtoValidator());
}

internal sealed class UtworzEwidencjeSprzedazyHandler(
    IEwidencjaSprzedazyRepository ewidencje, IOkresKpirRepository okresy, IRuleSetResolver reguly, ITranslator translator, ITenantContext tenant, IIdGenerator ids,
    TimeProvider time)
    : IRequestHandler<UtworzEwidencjeSprzedazy, Result<EwidencjaSprzedazyDto>>
{
    public async Task<Result<EwidencjaSprzedazyDto>> Handle(UtworzEwidencjeSprzedazy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var rodzaj = EwidencjeSprzedazySupport.Rodzaj(d.Rodzaj)!.Value;
        if (await ewidencje.IstniejeAsync(rodzaj, d.Rok, d.Miesiac, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("kpir.ewidencja_istnieje", "Ewidencja tego rodzaju za ten miesiąc już istnieje — dopisz pozycje do niej.");
        }

        var koniec = new DateOnly(d.Rok, d.Miesiac, 1).AddMonths(1).AddDays(-1);
        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, koniec, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var rodzaje = await EwidencjeSprzedazySupport.RodzajeAsync(reguly, koniec, cancellationToken).ConfigureAwait(false);
        if (rodzaje.IsFailure)
        {
            return rodzaje.Error;
        }

        var e = EwidencjaSprzedazyKpir.Utworz(
            new EwidencjaSprzedazyId(ids.NewId()), tenantId, new DaneEwidencjiSprzedazy(rodzaj, d.Rok, d.Miesiac, d.Pozycje?.Select(p => p.DoDomeny()).ToList(), d.Uwagi),
            rodzaje.Value, time.GetUtcNow());
        if (e.IsFailure)
        {
            return e.Error;
        }

        ewidencje.Add(e.Value);
        return await EwidencjaSprzedazyDto.ZAsync(e.Value, ewidencje, translator, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zmiana pozycji i uwag ewidencji (rodzaj i miesiąc są stałe) — przed wpisem do księgi i w otwartym miesiącu.</summary>
[RequiresPermission("kpir.ewidencje")]
public sealed record ZmienEwidencjeSprzedazy(Guid Id, DaneEwidencjiSprzedazyDto Dane) : ICommand<EwidencjaSprzedazyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjeSprzedazySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienEwidencjeSprzedazyValidator : AbstractValidator<ZmienEwidencjeSprzedazy>
{
    public ZmienEwidencjeSprzedazyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneEwidencjiSprzedazyDtoValidator());
}

internal sealed class ZmienEwidencjeSprzedazyHandler(
    IEwidencjaSprzedazyRepository ewidencje, IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly, ITranslator translator)
    : IRequestHandler<ZmienEwidencjeSprzedazy, Result<EwidencjaSprzedazyDto>>
{
    public async Task<Result<EwidencjaSprzedazyDto>> Handle(ZmienEwidencjeSprzedazy request, CancellationToken cancellationToken)
    {
        if (await ewidencje.GetAsync(new EwidencjaSprzedazyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } e)
        {
            return EwidencjeSprzedazySupport.NieIstnieje;
        }

        var d = request.Dane;
        if (EwidencjeSprzedazySupport.Rodzaj(d.Rodzaj) != e.Rodzaj || d.Rok != e.Rok || d.Miesiac != e.Miesiac)
        {
            return Error.Validation(
                "kpir.ewidencja_okres_staly", "Rodzaju ewidencji ani miesiąca nie zmienia się — utwórz ewidencję innego miesiąca.",
                new Dictionary<string, string[]>(StringComparer.Ordinal) { ["miesiac"] = ["Rodzaj, rok i miesiąc muszą być zgodne z ewidencją."] });
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, e.KoniecMiesiaca, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        await EwidencjeSprzedazySupport.OdswiezWpisyAsync(e, wpisy, cancellationToken).ConfigureAwait(false);
        var rodzaje = await EwidencjeSprzedazySupport.RodzajeAsync(reguly, e.KoniecMiesiaca, cancellationToken).ConfigureAwait(false);
        if (rodzaje.IsFailure)
        {
            return rodzaje.Error;
        }

        var wynik = e.Zmien(d.Pozycje?.Select(p => p.DoDomeny()).ToList(), d.Uwagi, rodzaje.Value);
        return wynik.IsFailure ? wynik.Error : await EwidencjaSprzedazyDto.ZAsync(e, ewidencje, translator, cancellationToken).ConfigureAwait(false);
    }
}

[RequiresPermission("kpir.ewidencje")]
public sealed record UsunEwidencjeSprzedazy(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjeSprzedazySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunEwidencjeSprzedazyHandler(IEwidencjaSprzedazyRepository ewidencje, IWpisKpirRepository wpisy, IOkresKpirRepository okresy)
    : IRequestHandler<UsunEwidencjeSprzedazy, Result>
{
    public async Task<Result> Handle(UsunEwidencjeSprzedazy request, CancellationToken cancellationToken)
    {
        if (await ewidencje.GetAsync(new EwidencjaSprzedazyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } e)
        {
            return EwidencjeSprzedazySupport.NieIstnieje;
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, e.KoniecMiesiaca, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty;
        }

        await EwidencjeSprzedazySupport.OdswiezWpisyAsync(e, wpisy, cancellationToken).ConfigureAwait(false);
        var mozna = e.MoznaUsunac();
        if (mozna.IsFailure)
        {
            return mozna;
        }

        ewidencje.Remove(e);
        return Result.Success();
    }
}

/// <summary>
/// Wpis ewidencji do księgi (zapisy w buforze, ADR-070): pozycje rodzajów „zbiorczy miesięczny” — jedną pozycją na koniec miesiąca (§ 11 ust. 3 pkt 2),
/// pozostałe — zapis z każdej pozycji z jej datą i znakiem (raport dobowy/miesięczny, korekta ze znakiem minus — § 12 ust. 1, 2 i 5). Zapisy są
/// zbiorcze (bez kol. 3–7 — objaśnienie 1 wzoru); miesiąc księgi musi być otwarty.
/// </summary>
[RequiresPermission("kpir.ewidencje")]
public sealed record WpiszEwidencjeDoKsiegi(Guid Id) : ICommand<EwidencjaSprzedazyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => EwidencjeSprzedazySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WpiszEwidencjeDoKsiegiHandler(
    IEwidencjaSprzedazyRepository ewidencje, IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly, ITranslator translator,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<WpiszEwidencjeDoKsiegi, Result<EwidencjaSprzedazyDto>>
{
    public async Task<Result<EwidencjaSprzedazyDto>> Handle(WpiszEwidencjeDoKsiegi request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        if (await ewidencje.GetAsync(new EwidencjaSprzedazyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } e)
        {
            return EwidencjeSprzedazySupport.NieIstnieje;
        }

        await EwidencjeSprzedazySupport.OdswiezWpisyAsync(e, wpisy, cancellationToken).ConfigureAwait(false);
        if (e.Wpisana)
        {
            return Error.BusinessRule("kpir.ewidencja_wpisana", "Ewidencja jest już wpisana do księgi — usuń jej zapisy z bufora albo użyj storna.");
        }

        if (e.Pozycje.Count == 0)
        {
            return Error.BusinessRule("kpir.ewidencja_pusta", "Ewidencja nie ma pozycji do wpisania do księgi.");
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, e.KoniecMiesiaca, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, e.KoniecMiesiaca, cancellationToken).ConfigureAwait(false);
        var rodzaje = await EwidencjeSprzedazySupport.RodzajeAsync(reguly, e.KoniecMiesiaca, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure || rodzaje.IsFailure)
        {
            return wzor.IsFailure ? wzor.Error : rodzaje.Error;
        }

        var opis = wzor.Value.Pola.FirstOrDefault(p => p.Grupa == GrupaPolaKpir.Opis && p.Rodzaj == RodzajPolaKpir.Tekst);
        if (opis is null)
        {
            return Error.Validation("kpir.wzor_niepoprawny", "Wzór księgi nie ma pola opisu.");
        }

        var okres = $"{e.Rok:D4}-{e.Miesiac:D2}";
        var przesuniecie = await EwidencjeSprzedazySupport.PrzesuniecieLpAsync(ewidencje, e, cancellationToken).ConfigureAwait(false);
        var dane = new List<DaneWpisuKpir>();
        foreach (var grupa in e.Pozycje.GroupBy(p => rodzaje.Value.FirstOrDefault(r => r.Kod == p.Rodzaj)))
        {
            if (grupa.Key is null || wzor.Value.Pole(grupa.Key.PoleKsiegi) is not { Rodzaj: RodzajPolaKpir.Kwota, SumaZ: null or { Count: 0 } })
            {
                return Error.Validation("kpir.ewidencja_pole_ksiegi", "Rodzaj pozycji nie istnieje w danych albo wskazuje kolumnę księgi spoza wzoru.");
            }

            var pole = grupa.Key.PoleKsiegi;
            if (grupa.Key.Wpis == SposobWpisuEwidencji.ZbiorczyMiesieczny)
            {
                var tekst = translator.T(
                    $"kpir.ewidencja.opis_wpisu.{grupa.Key.Kod}", new Dictionary<string, object?> { ["okres"] = okres, ["od"] = grupa.Min(p => p.Lp) + przesuniecie, ["do"] = grupa.Max(p => p.Lp) + przesuniecie });
                dane.Add(Zapis(e.KoniecMiesiaca, opis.Kod, tekst, pole, grupa.Sum(p => p.KwotaWKsiedze)));
                continue;
            }

            dane.AddRange(grupa.Select(p => Zapis(p.Data, opis.Kod, translator.T(
                $"kpir.ewidencja.opis_wpisu.{grupa.Key.Kod}",
                new Dictionary<string, object?>
                {
                    ["okres"] = okres, ["data"] = p.Data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["numer"] = p.Numer ?? string.Empty,
                    ["raport"] = p.OznaczenieRaportu ?? string.Empty, ["przyczyna"] = p.Przyczyna ?? string.Empty,
                }), pole, p.KwotaWKsiedze)));
        }

        var utworzone = new List<WpisKpir>(dane.Count);
        foreach (var d in dane.OrderBy(d => d.DataZdarzenia))
        {
            var wpis = WpisKpir.Utworz(new WpisKpirId(ids.NewId()), tenantId, wzor.Value, d, null, time.GetUtcNow());
            if (wpis.IsFailure)
            {
                return wpis.Error;
            }

            utworzone.Add(wpis.Value);
        }

        var powiazanie = e.PowiazZWpisami([.. utworzone.Select(w => w.Id.Value)]);
        if (powiazanie.IsFailure)
        {
            return powiazanie.Error;
        }

        utworzone.ForEach(wpisy.Add);
        return EwidencjaSprzedazyDto.Z(e, translator, przesuniecie);
    }

    private static DaneWpisuKpir Zapis(DateOnly data, string poleOpisu, string tekst, string poleKwoty, decimal kwota) => new(
        data, true, new Dictionary<string, string?> { [poleOpisu] = tekst.Length > WpisKpir.MaksymalnaDlugoscTekstu ? tekst[..WpisKpir.MaksymalnaDlugoscTekstu] : tekst },
        null, new Dictionary<string, decimal> { [poleKwoty] = kwota });
}
