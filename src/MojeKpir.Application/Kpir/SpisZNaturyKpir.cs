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

/// <summary>Klucze reguł spisu z natury i rozliczenia rocznego (etap 07b-2) — wartości wyłącznie w danych <c>Reguly/Dane/kpir/spis.json</c> i <c>rozliczenie.json</c>.</summary>
public static class KpirSpisRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<MetodaWycenySpisu>> MetodyWycenySpisu = new("kpir.metody_wyceny_spisu");

    /// <summary>Przyczyny spisu, przy których przepis wskazuje konkretny dzień roku.</summary>
    public static readonly RuleKey<IReadOnlyList<DzienSpisuZNatury>> DniSpisu = new("kpir.dni_spisu_z_natury");

    public static readonly RuleKey<RozliczenieRoczneKpir> RozliczenieRoczne = new("kpir.rozliczenie_roczne");
}

internal sealed class KpirSpisRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KpirSpisRuleKeys.MetodyWycenySpisu.Name, typeof(IReadOnlyList<MetodaWycenySpisu>), "Metody wyceny pozycji spisu z natury", "słownik"),
        new(KpirSpisRuleKeys.DniSpisu.Name, typeof(IReadOnlyList<DzienSpisuZNatury>), "Dzień roku, na który sporządza się spis z danej przyczyny", "słownik"),
        new(KpirSpisRuleKeys.RozliczenieRoczne.Name, typeof(RozliczenieRoczneKpir), "Rozliczenie roczne księgi: pola wzoru i źródła remanentu dla dochodu rocznego", "wzór"),
    ];
}

internal sealed class SpisZNaturyPermissionProvider : IPermissionProvider
{
    public string Modul => "Kpir";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("kpir", "spis", "Sporządzanie, zatwierdzanie i wpisywanie do księgi spisów z natury"),
    ];
}

// ---------- Kontrakty ----------

public interface ISpisZNaturyRepository
{
    void Add(SpisZNatury spis);

    void Remove(SpisZNatury spis);

    Task<SpisZNatury?> GetAsync(SpisZNaturyId id, CancellationToken cancellationToken);

    /// <summary>Spisy z datą w roku (najwyżej 500), wg daty spisu i utworzenia.</summary>
    Task<IReadOnlyList<SpisZNatury>> ListAsync(int rok, CancellationToken cancellationToken);

    /// <summary>Zatwierdzone spisy z datą w latach <paramref name="rokOd"/>–<paramref name="rokDo"/> (remanent początkowy i końcowy roku).</summary>
    Task<IReadOnlyList<SpisZNatury>> ZatwierdzoneAsync(int rokOd, int rokDo, CancellationToken cancellationToken);
}

// ---------- DTO ----------

public sealed record DanePozycjiSpisuDto(
    string? Opis,
    string? JednostkaMiary,
    decimal Ilosc,
    decimal? Cena,
    bool Obcy = false,
    string? Wlasciciel = null,
    bool PozaZakladem = false,
    string? MetodaWyceny = null,
    decimal? CenaZakupu = null,
    decimal? KosztMaterialow = null)
{
    internal DanePozycjiSpisu DoDomeny() => new(Opis, JednostkaMiary, Ilosc, Cena, Obcy, Wlasciciel, PozaZakladem, MetodaWyceny, CenaZakupu, KosztMaterialow);
}

public sealed record DaneSpisuZNaturyDto(
    string? Przyczyna,
    DateOnly DataSpisu,
    string? Wlasciciel,
    IReadOnlyList<DanePozycjiSpisuDto>? Pozycje,
    decimal? WskaznikKosztowUbocznychProc = null,
    decimal PomniejszenieArt22p = 0m,
    decimal PomniejszenieNieuregulowane = 0m,
    string? Uwagi = null)
{
    internal DaneSpisuZNatury DoDomeny() => new(
        Przyczyna, DataSpisu, Wlasciciel, Pozycje?.Select(p => p.DoDomeny()).ToList(), WskaznikKosztowUbocznychProc, PomniejszenieArt22p, PomniejszenieNieuregulowane, Uwagi);
}

public sealed record PozycjaSpisuDto(
    int Lp, string Opis, string JednostkaMiary, decimal Ilosc, decimal? Cena, decimal? CenaWyceny, decimal Wartosc, bool Obcy, string? Wlasciciel, bool PozaZakladem,
    string? MetodaWyceny, decimal? CenaZakupu, decimal? KosztMaterialow);

public sealed record SpisZNaturyDto(
    Guid Id, string Przyczyna, string PrzyczynaEtykieta, DateOnly DataSpisu, int Rok, string Wlasciciel, string Status, IReadOnlyList<PozycjaSpisuDto> Pozycje,
    decimal? WskaznikKosztowUbocznychProc, decimal WartoscPozycji, decimal PomniejszenieArt22p, decimal PomniejszenieNieuregulowane, decimal WartoscSpisu, string? Uwagi,
    DateOnly? DataZakonczenia, DateOnly? DataWyceny, DateOnly? TerminWyceny, Guid? WpisKpirId, string Klauzula, DateTimeOffset UtworzonoO, DateTimeOffset? ZatwierdzonoO,
    string? OstrzezenieDaty = null)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => SpisZNaturyKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static SpisZNaturyDto Z(SpisZNatury s, ITranslator translator, int terminWycenyDni, IReadOnlyList<DzienSpisuZNatury> dni) => new(
        s.Id.Value, s.Przyczyna, translator.T($"kpir.przyczyna_spisu.{s.Przyczyna}"), s.DataSpisu, s.Rok, s.Wlasciciel, s.Status.ToString(),
        [.. s.Pozycje.Select(p => new PozycjaSpisuDto(
            p.Lp, p.Opis, p.JednostkaMiary, p.Ilosc, p.Cena, p.CenaWyceny, p.Wartosc, p.Obcy, p.Wlasciciel, p.PozaZakladem, p.MetodaWyceny, p.CenaZakupu, p.KosztMaterialow))],
        s.WskaznikKosztowUbocznychProc, s.WartoscPozycji, s.PomniejszenieArt22p, s.PomniejszenieNieuregulowane, s.WartoscSpisu, s.Uwagi,
        s.DataZakonczenia, s.DataWyceny, s.DataZakonczenia?.AddDays(terminWycenyDni), s.WpisKpirId,
        translator.T("kpir.spis.klauzula", new Dictionary<string, object?> { ["pozycja"] = s.OstatniaPozycja }), s.UtworzonoO, s.ZatwierdzonoO,
        dni.FirstOrDefault(d => d.Kod == s.Przyczyna) is { } dzien && !dzien.Zgodny(s.DataSpisu)
            ? translator.T("kpir.spis.ostrzezenie_daty", new Dictionary<string, object?>
            {
                ["przyczyna"] = translator.T($"kpir.przyczyna_spisu.{s.Przyczyna}"), ["dzien"] = new DateOnly(s.Rok, dzien.Miesiac, dzien.Dzien).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            })
            : null);
}

public sealed record SpisZNaturyPodsumowanieDto(
    Guid Id, string Przyczyna, string PrzyczynaEtykieta, DateOnly DataSpisu, string Status, int LiczbaPozycji, decimal WartoscSpisu, Guid? WpisKpirId);

public sealed record MetodaWycenySpisuDto(string Kod, string Etykieta, string Jednostka, bool WymagaCenyZakupu, bool WymagaKosztuMaterialow, bool StosujWskaznikKosztowUbocznych);

// ---------- Wsparcie ----------

public static class SpisZNaturyKpirSupport
{
    public const string TypZasobu = "spis-z-natury-kpir";

    public static readonly Error NieIstnieje = Error.NotFound("kpir.spis_nie_istnieje", "Spis z natury nie istnieje.");

    public static DateOnly Dzis(TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    /// <summary>Słowniki spisu obowiązujące w dniu spisu: przyczyny (§ 20), metody wyceny (§ 22) i termin wyceny w dniach (§ 22 ust. 7).</summary>
    public static async Task<Result<(IReadOnlyList<PrzyczynaSpisuZNatury> Przyczyny, IReadOnlyList<MetodaWycenySpisu> Metody, int TerminDni, IReadOnlyList<DzienSpisuZNatury> Daty)>> SlownikiAsync(
        IRuleSetResolver reguly, DateOnly data, CancellationToken ct)
    {
        var zestaw = await reguly.ForAsync(data, ct).ConfigureAwait(false);
        var przyczyny = zestaw.Get(KpirRuleKeys.PrzyczynySpisuZNatury);
        var metody = zestaw.Get(KpirSpisRuleKeys.MetodyWycenySpisu);
        var termin = zestaw.Get(KpirRuleKeys.SpisTerminWycenyDni);
        var brak = przyczyny.IsFailure ? przyczyny.Error : metody.IsFailure ? metody.Error : termin.IsFailure ? termin.Error : null;
        if (brak is not null)
        {
            return brak;
        }

        var poprawne = SlownikKpir.Waliduj(przyczyny.Value);
        if (poprawne.IsSuccess)
        {
            poprawne = SlownikKpir.Waliduj(metody.Value);
        }

        return poprawne.IsFailure
            ? poprawne.Error
            : (przyczyny.Value, metody.Value, termin.Value, zestaw.Get(KpirSpisRuleKeys.DniSpisu) is { IsSuccess: true } dni ? dni.Value : []);
    }
}

public sealed class DaneSpisuZNaturyDtoValidator : AbstractValidator<DaneSpisuZNaturyDto>
{
    public DaneSpisuZNaturyDtoValidator()
    {
        RuleFor(x => x.DataSpisu).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data spisu: rok 2000–2200.");
        RuleFor(x => x.Pozycje).Must(p => p is null || p.Count <= SpisZNatury.MaksymalnaLiczbaPozycji).WithMessage($"Najwyżej {SpisZNatury.MaksymalnaLiczbaPozycji} pozycji.");
    }
}

// ---------- Zapytania ----------

[RequiresPermission("kpir.odczyt")]
public sealed record ListaSpisowZNatury(int Rok) : IQuery<IReadOnlyList<SpisZNaturyPodsumowanieDto>>, ITenantScoped;

public sealed class ListaSpisowZNaturyValidator : AbstractValidator<ListaSpisowZNatury>
{
    public ListaSpisowZNaturyValidator() => RuleFor(x => x.Rok).Must(KpirWalidacja.Rok).WithErrorCode("kpir.okres").WithMessage("Rok 2000–2200.");
}

internal sealed class ListaSpisowZNaturyHandler(ISpisZNaturyRepository spisy, ITranslator translator)
    : IRequestHandler<ListaSpisowZNatury, Result<IReadOnlyList<SpisZNaturyPodsumowanieDto>>>
{
    public async Task<Result<IReadOnlyList<SpisZNaturyPodsumowanieDto>>> Handle(ListaSpisowZNatury request, CancellationToken cancellationToken)
    {
        var lista = await spisy.ListAsync(request.Rok, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<SpisZNaturyPodsumowanieDto>>.Success(
        [
            .. lista.Select(s => new SpisZNaturyPodsumowanieDto(
                s.Id.Value, s.Przyczyna, translator.T($"kpir.przyczyna_spisu.{s.Przyczyna}"), s.DataSpisu, s.Status.ToString(), s.Pozycje.Count, s.WartoscSpisu, s.WpisKpirId)),
        ]);
    }
}

[RequiresPermission("kpir.odczyt")]
public sealed record PobierzSpisZNatury(Guid Id) : IQuery<SpisZNaturyDto>, ITenantScoped;

internal sealed class PobierzSpisZNaturyHandler(ISpisZNaturyRepository spisy, IRuleSetResolver reguly, ITranslator translator)
    : IRequestHandler<PobierzSpisZNatury, Result<SpisZNaturyDto>>
{
    public async Task<Result<SpisZNaturyDto>> Handle(PobierzSpisZNatury request, CancellationToken cancellationToken)
    {
        if (await spisy.GetAsync(new SpisZNaturyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } spis)
        {
            return SpisZNaturyKpirSupport.NieIstnieje;
        }

        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, spis.DataSpisu, cancellationToken).ConfigureAwait(false);
        return slowniki.IsFailure ? slowniki.Error : SpisZNaturyDto.Z(spis, translator, slowniki.Value.TerminDni, slowniki.Value.Daty);
    }
}

/// <summary>Metody wyceny pozycji spisu (§ 22) obowiązujące w danym dniu (domyślnie dziś) — słownik formularza spisu.</summary>
[RequiresPermission("kpir.odczyt")]
public sealed record MetodyWycenySpisuKpir(DateOnly? NaDzien) : IQuery<IReadOnlyList<MetodaWycenySpisuDto>>, ITenantScoped;

public sealed class MetodyWycenySpisuKpirValidator : AbstractValidator<MetodyWycenySpisuKpir>
{
    public MetodyWycenySpisuKpirValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

internal sealed class MetodyWycenySpisuKpirHandler(IRuleSetResolver reguly, ITranslator translator, TimeProvider time)
    : IRequestHandler<MetodyWycenySpisuKpir, Result<IReadOnlyList<MetodaWycenySpisuDto>>>
{
    public async Task<Result<IReadOnlyList<MetodaWycenySpisuDto>>> Handle(MetodyWycenySpisuKpir request, CancellationToken cancellationToken)
    {
        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, KpirDaty.Dzien(request.NaDzien, time), cancellationToken).ConfigureAwait(false);
        return slowniki.IsFailure
            ? slowniki.Error
            : Result<IReadOnlyList<MetodaWycenySpisuDto>>.Success(
            [
                .. slowniki.Value.Metody.Select(m => new MetodaWycenySpisuDto(
                    m.Kod, translator.T($"kpir.metoda_wyceny.{m.Kod}"), m.Jednostka, m.WymagaCenyZakupu, m.WymagaKosztuMaterialow, m.StosujWskaznikKosztowUbocznych)),
            ]);
    }
}

// ---------- Komendy ----------

[RequiresPermission("kpir.spis")]
public sealed record UtworzSpisZNatury(DaneSpisuZNaturyDto Dane) : ICommand<SpisZNaturyDto>, ITenantScoped;

public sealed class UtworzSpisZNaturyValidator : AbstractValidator<UtworzSpisZNatury>
{
    public UtworzSpisZNaturyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneSpisuZNaturyDtoValidator());
}

internal sealed class UtworzSpisZNaturyHandler(
    ISpisZNaturyRepository spisy, IRuleSetResolver reguly, ITranslator translator, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UtworzSpisZNatury, Result<SpisZNaturyDto>>
{
    public async Task<Result<SpisZNaturyDto>> Handle(UtworzSpisZNatury request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, request.Dane.DataSpisu, cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        var spis = SpisZNatury.Utworz(new SpisZNaturyId(ids.NewId()), tenantId, request.Dane.DoDomeny(), slowniki.Value.Przyczyny, slowniki.Value.Metody, time.GetUtcNow());
        if (spis.IsFailure)
        {
            return spis.Error;
        }

        spisy.Add(spis.Value);
        return SpisZNaturyDto.Z(spis.Value, translator, slowniki.Value.TerminDni, slowniki.Value.Daty);
    }
}

[RequiresPermission("kpir.spis")]
public sealed record ZmienSpisZNatury(Guid Id, DaneSpisuZNaturyDto Dane) : ICommand<SpisZNaturyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SpisZNaturyKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienSpisZNaturyValidator : AbstractValidator<ZmienSpisZNatury>
{
    public ZmienSpisZNaturyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new DaneSpisuZNaturyDtoValidator());
}

internal sealed class ZmienSpisZNaturyHandler(ISpisZNaturyRepository spisy, IRuleSetResolver reguly, ITranslator translator)
    : IRequestHandler<ZmienSpisZNatury, Result<SpisZNaturyDto>>
{
    public async Task<Result<SpisZNaturyDto>> Handle(ZmienSpisZNatury request, CancellationToken cancellationToken)
    {
        if (await spisy.GetAsync(new SpisZNaturyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } spis)
        {
            return SpisZNaturyKpirSupport.NieIstnieje;
        }

        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, request.Dane.DataSpisu, cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        var wynik = spis.Zmien(request.Dane.DoDomeny(), slowniki.Value.Przyczyny, slowniki.Value.Metody);
        return wynik.IsFailure ? wynik.Error : SpisZNaturyDto.Z(spis, translator, slowniki.Value.TerminDni, slowniki.Value.Daty);
    }
}

[RequiresPermission("kpir.spis")]
public sealed record UsunSpisZNatury(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SpisZNaturyKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunSpisZNaturyHandler(ISpisZNaturyRepository spisy) : IRequestHandler<UsunSpisZNatury, Result>
{
    public async Task<Result> Handle(UsunSpisZNatury request, CancellationToken cancellationToken)
    {
        if (await spisy.GetAsync(new SpisZNaturyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } spis)
        {
            return SpisZNaturyKpirSupport.NieIstnieje;
        }

        var mozna = spis.MoznaUsunac();
        if (mozna.IsFailure)
        {
            return mozna;
        }

        spisy.Remove(spis);
        return Result.Success();
    }
}

/// <summary>Zatwierdzenie spisu: data zakończenia i data wyceny (wycena najpóźniej w 14 dni od zakończenia — § 22 ust. 7, termin z reguły).</summary>
[RequiresPermission("kpir.spis")]
public sealed record ZatwierdzSpisZNatury(Guid Id, DateOnly DataZakonczenia, DateOnly DataWyceny) : ICommand<SpisZNaturyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SpisZNaturyKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZatwierdzSpisZNaturyValidator : AbstractValidator<ZatwierdzSpisZNatury>
{
    public ZatwierdzSpisZNaturyValidator()
    {
        RuleFor(x => x.DataZakonczenia).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data zakończenia: rok 2000–2200.");
        RuleFor(x => x.DataWyceny).Must(KpirWalidacja.Data).WithErrorCode("kpir.data").WithMessage("Data wyceny: rok 2000–2200.");
    }
}

internal sealed class ZatwierdzSpisZNaturyHandler(ISpisZNaturyRepository spisy, IRuleSetResolver reguly, ITranslator translator, TimeProvider time)
    : IRequestHandler<ZatwierdzSpisZNatury, Result<SpisZNaturyDto>>
{
    public async Task<Result<SpisZNaturyDto>> Handle(ZatwierdzSpisZNatury request, CancellationToken cancellationToken)
    {
        if (await spisy.GetAsync(new SpisZNaturyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } spis)
        {
            return SpisZNaturyKpirSupport.NieIstnieje;
        }

        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, spis.DataSpisu, cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        var wynik = spis.Zatwierdz(request.DataZakonczenia, request.DataWyceny, slowniki.Value.TerminDni, SpisZNaturyKpirSupport.Dzis(time), time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : SpisZNaturyDto.Z(spis, translator, slowniki.Value.TerminDni, slowniki.Value.Daty);
    }
}

/// <summary>Cofnięcie zatwierdzenia spisu (poprawka) — tylko dopóki jego wartość nie została wpisana do księgi.</summary>
[RequiresPermission("kpir.spis")]
public sealed record OtworzSpisZNatury(Guid Id) : ICommand<SpisZNaturyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SpisZNaturyKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class OtworzSpisZNaturyHandler(ISpisZNaturyRepository spisy, IWpisKpirRepository wpisy, IRuleSetResolver reguly, ITranslator translator)
    : IRequestHandler<OtworzSpisZNatury, Result<SpisZNaturyDto>>
{
    public async Task<Result<SpisZNaturyDto>> Handle(OtworzSpisZNatury request, CancellationToken cancellationToken)
    {
        if (await spisy.GetAsync(new SpisZNaturyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } spis)
        {
            return SpisZNaturyKpirSupport.NieIstnieje;
        }

        if (spis.WpisKpirId is { } wpisId && await wpisy.GetAsync(new WpisKpirId(wpisId), cancellationToken).ConfigureAwait(false) is null)
        {
            spis.ZwolnijWpis();
        }

        var slowniki = await SpisZNaturyKpirSupport.SlownikiAsync(reguly, spis.DataSpisu, cancellationToken).ConfigureAwait(false);
        if (slowniki.IsFailure)
        {
            return slowniki.Error;
        }

        var wynik = spis.Otworz();
        return wynik.IsFailure ? wynik.Error : SpisZNaturyDto.Z(spis, translator, slowniki.Value.TerminDni, slowniki.Value.Daty);
    }
}

/// <summary>
/// Wpisanie wartości zatwierdzonego spisu do księgi (§ 22 ust. 6): zapis zbiorczy w buforze z opisem spisu i wartością w kolumnie wolnej wzoru
/// (nie wchodzi do sum kolumn 9–16; dochód liczy się ze spisów, nie z tej kolumny — objaśnienie 22). Zapis księguje się jak każdy inny.
/// </summary>
[RequiresPermission("kpir.spis")]
public sealed record WpiszSpisDoKsiegi(Guid Id) : ICommand<WpisKpirDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SpisZNaturyKpirSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class WpiszSpisDoKsiegiHandler(
    ISpisZNaturyRepository spisy, IWpisKpirRepository wpisy, IOkresKpirRepository okresy, IRuleSetResolver reguly, ITranslator translator,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<WpiszSpisDoKsiegi, Result<WpisKpirDto>>
{
    public async Task<Result<WpisKpirDto>> Handle(WpiszSpisDoKsiegi request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

        if (await spisy.GetAsync(new SpisZNaturyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } spis)
        {
            return SpisZNaturyKpirSupport.NieIstnieje;
        }

        if (spis.Status != StatusSpisuZNatury.Zatwierdzony)
        {
            return Error.BusinessRule("kpir.spis_niezatwierdzony", "Do księgi wpisuje się tylko zatwierdzony spis.");
        }

        if (spis.WpisKpirId is { } istniejacy)
        {
            if (await wpisy.GetAsync(new WpisKpirId(istniejacy), cancellationToken).ConfigureAwait(false) is not null)
            {
                return Error.BusinessRule("kpir.spis_wpisany", "Wartość spisu jest już wpisana do księgi.");
            }

            spis.ZwolnijWpis();
        }

        if (spis.WartoscSpisu == 0m)
        {
            return Error.BusinessRule("kpir.spis_zerowy", "Spis o zerowej wartości nie wymaga wpisu do księgi.");
        }

        var otwarty = await KsiegaKpirSupport.SprawdzOtwartyAsync(okresy, spis.DataSpisu, cancellationToken).ConfigureAwait(false);
        if (otwarty.IsFailure)
        {
            return otwarty.Error;
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, spis.DataSpisu, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return wzor.Error;
        }

        var opis = wzor.Value.Pola.FirstOrDefault(p => p.Grupa == GrupaPolaKpir.Opis && p.Rodzaj == RodzajPolaKpir.Tekst);
        var wolna = wzor.Value.Pola.FirstOrDefault(p => p.Grupa == GrupaPolaKpir.Wolna && p.Rodzaj == RodzajPolaKpir.Kwota);
        if (opis is null || wolna is null)
        {
            return Error.Validation("kpir.wzor_niepoprawny", "Wzór księgi nie ma pola opisu albo kolumny wolnej.");
        }

        var tekst = translator.T(
            "kpir.spis.opis_wpisu",
            new Dictionary<string, object?> { ["data"] = spis.DataSpisu.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), ["przyczyna"] = translator.T($"kpir.przyczyna_spisu.{spis.Przyczyna}") });
        var dane = new DaneWpisuKpir(
            spis.DataSpisu, true, new Dictionary<string, string?> { [opis.Kod] = tekst.Length > WpisKpir.MaksymalnaDlugoscTekstu ? tekst[..WpisKpir.MaksymalnaDlugoscTekstu] : tekst },
            null, new Dictionary<string, decimal> { [wolna.Kod] = spis.WartoscSpisu });
        var wpis = WpisKpir.Utworz(new WpisKpirId(ids.NewId()), tenantId, wzor.Value, dane, null, time.GetUtcNow());
        if (wpis.IsFailure)
        {
            return wpis.Error;
        }

        var powiazanie = spis.PowiazZWpisem(wpis.Value.Id.Value);
        if (powiazanie.IsFailure)
        {
            return powiazanie.Error;
        }

        wpisy.Add(wpis.Value);
        return WpisKpirDto.Z(wpis.Value);
    }
}
