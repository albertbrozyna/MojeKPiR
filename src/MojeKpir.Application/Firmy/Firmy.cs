using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Adresy;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Firmy;

public interface IFirmaRepository
{
    void Add(Firma firma);

    /// <summary>Profil firmy bieżącego tenanta (filtr + RLS) wraz z osiami czasu ustawień.</summary>
    Task<Firma?> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Kontrakt publiczny dla innych modułów: ustawienia firmy obowiązujące w danym dniu.</summary>
public interface IFirmaQueries
{
    Task<UstawieniaNaDzienDto?> UstawieniaNaDzienAsync(DateOnly dzien, CancellationToken cancellationToken);
}

public sealed class FirmyOptions
{
    public const string Section = "Firmy";

    /// <summary>Czy można wybrać ryczałt (wymaga modułu Ryczałt); wyłączane konfiguracją <c>Firmy:RyczaltDostepny</c>.</summary>
    public bool RyczaltDostepny { get; set; } = true;
}

/// <summary>Rejestr strażników zmian ustawień firmy (OCP): moduł KPiR dokłada „okres zamknięty” bez edycji tego kodu.</summary>
public interface IUstawienieFirmyGuard
{
    Task<Result> SprawdzAsync(RodzajUstawienia rodzaj, DateOnly obowiazujeOd, CancellationToken cancellationToken);
}

public sealed record AdresDto(string? Ulica, string? NrBudynku, string? NrLokalu, string? KodPocztowy, string? Miejscowosc, string Kraj)
{
    public static AdresDto? Z(Adres? a) => a is null ? null : new(a.Ulica, a.NrBudynku, a.NrLokalu, a.KodPocztowy, a.Miejscowosc, a.Kraj.Value);

    internal Result<Adres> DoDomeny()
    {
        var kraj = KodKraju.Create(Kraj);
        return kraj.IsFailure ? kraj.Error : Adres.Create(Ulica, NrBudynku, NrLokalu, KodPocztowy, Miejscowosc, kraj.Value);
    }
}

public sealed record FirmaProfilDto(
    Guid Id, string? Nip, string? Regon, string NazwaPelna, string? NazwaSkrocona, AdresDto? AdresSiedziby, AdresDto? AdresDzialalnosci,
    IReadOnlyList<string> KodyPkd, string? Email, string? Telefon, DateOnly? DataRozpoczeciaDzialalnosci, DateOnly? DataRozpoczeciaEwidencji, bool Kompletna)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-profil";

    string Security.IAuditSubject.ResourceId => Id.ToString();

    internal static FirmaProfilDto Z(Firma f) => new(
        f.Id.Value, f.Nip, f.Regon, f.NazwaPelna, f.NazwaSkrocona, AdresDto.Z(f.AdresSiedziby), AdresDto.Z(f.AdresDzialalnosci),
        f.KodyPkd, f.Email, f.Telefon, f.DataRozpoczeciaDzialalnosci, f.DataRozpoczeciaEwidencji, f.Kompletna);
}

public sealed record UstawienieDto(string Rodzaj, DateOnly ObowiazujeOd, string Wartosc)
{
    internal static UstawienieDto Z(UstawienieFirmy u) => new(u.Rodzaj.ToString(), u.ObowiazujeOd, u.Wartosc);
}

public sealed record UstawieniaNaDzienDto(DateOnly Dzien, IReadOnlyDictionary<string, UstawienieDto> Ustawienia);

[RequiresPermission("firma.odczyt")]
[AllowApiKey]
public sealed record PobierzFirme : IQuery<FirmaProfilDto>, ITenantScoped;

internal sealed class PobierzFirmeHandler(IFirmaRepository firmy, ITenantContext tenant, ITenantRepository tenants)
    : IRequestHandler<PobierzFirme, Result<FirmaProfilDto>>
{
    public async Task<Result<FirmaProfilDto>> Handle(PobierzFirme request, CancellationToken cancellationToken)
    {
        if (await firmy.GetAsync(cancellationToken).ConfigureAwait(false) is { } firma)
        {
            return FirmaProfilDto.Z(firma);
        }

        // Profil powstaje przy pierwszym uzupełnieniu; do tego czasu zwracamy szkic z nazwą z rejestru tenantów.
        var t = tenant.Current is { } id ? await tenants.GetAsync(id, cancellationToken).ConfigureAwait(false) : null;
        return t is null
            ? TenancyErrors.NoTenant
            : new FirmaProfilDto(t.Id.Value, null, null, t.Nazwa, null, null, null, [], null, null, null, null, false);
    }
}

public sealed record UzupelnijDaneFirmyDane(
    string? Nip, string? Regon, string? NazwaPelna, string? NazwaSkrocona, AdresDto? AdresSiedziby, AdresDto? AdresDzialalnosci,
    IReadOnlyList<string>? KodyPkd, string? Email, string? Telefon, DateOnly? DataRozpoczeciaDzialalnosci, DateOnly? DataRozpoczeciaEwidencji);

/// <summary>Uzupełnia/zmienia profil firmy (tworzy go przy pierwszym zapisie). Współbieżność: token xmin (409).</summary>
[RequiresPermission("firma.edycja")]
public sealed record UzupelnijDaneFirmy(UzupelnijDaneFirmyDane Dane) : ICommand<FirmaProfilDto>, ITenantScoped;

public sealed class UzupelnijDaneFirmyValidator : AbstractValidator<UzupelnijDaneFirmy>
{
    public UzupelnijDaneFirmyValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.NazwaPelna).NotEmpty().MaximumLength(Firma.MaksymalnaDlugoscNazwy).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Email).EmailAddress().MaximumLength(254).When(x => x.Dane?.Email is { Length: > 0 });
        RuleFor(x => x.Dane.Telefon).MaximumLength(32).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.NazwaSkrocona).MaximumLength(Firma.MaksymalnaDlugoscNazwy).When(x => x.Dane is not null);
    }
}

internal sealed class UzupelnijDaneFirmyHandler(IFirmaRepository firmy, ITenantContext tenant)
    : IRequestHandler<UzupelnijDaneFirmy, Result<FirmaProfilDto>>
{
    public async Task<Result<FirmaProfilDto>> Handle(UzupelnijDaneFirmy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var siedziba = WPolsce(d.AdresSiedziby)?.DoDomeny();
        var dzialalnosc = WPolsce(d.AdresDzialalnosci)?.DoDomeny();
        if (siedziba is { IsFailure: true } bladSiedziby)
        {
            return bladSiedziby.Error;
        }

        if (dzialalnosc is { IsFailure: true } bladDzialalnosci)
        {
            return bladDzialalnosci.Error;
        }

        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (firma is null)
        {
            firma = Firma.Utworz(tenantId, d.NazwaPelna ?? string.Empty);
            firmy.Add(firma);
        }

        var wynik = firma.UzupelnijDane(
            d.Nip, d.Regon, d.NazwaPelna, d.NazwaSkrocona, siedziba?.Value, dzialalnosc?.Value, d.KodyPkd, d.Email, d.Telefon,
            d.DataRozpoczeciaDzialalnosci, d.DataRozpoczeciaEwidencji);
        return wynik.IsFailure ? wynik.Error : FirmaProfilDto.Z(firma);
    }

    /// <summary>Program jest dla firm w Polsce, więc pusty kraj w adresie firmy to Polska.</summary>
    private static AdresDto? WPolsce(AdresDto? adres) =>
        adres is null || !string.IsNullOrWhiteSpace(adres.Kraj) ? adres : adres with { Kraj = "PL" };
}

[RequiresPermission("firma.odczyt")]
[AllowApiKey]
public sealed record UstawieniaNaDzien(DateOnly? Dzien) : IQuery<UstawieniaNaDzienDto>, ITenantScoped;

internal sealed class UstawieniaNaDzienHandler(IFirmaRepository firmy, TimeProvider time)
    : IRequestHandler<UstawieniaNaDzien, Result<UstawieniaNaDzienDto>>
{
    public async Task<Result<UstawieniaNaDzienDto>> Handle(UstawieniaNaDzien request, CancellationToken cancellationToken)
    {
        var dzien = request.Dzien ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        var wynik = new Dictionary<string, UstawienieDto>();
        if (firma is not null)
        {
            foreach (var rodzaj in Enum.GetValues<RodzajUstawienia>())
            {
                if (firma.NaDzien(rodzaj, dzien) is { } u)
                {
                    wynik[rodzaj.ToString()] = UstawienieDto.Z(u);
                }
            }
        }

        return new UstawieniaNaDzienDto(dzien, wynik);
    }
}

[RequiresPermission("firma.odczyt")]
[AllowApiKey]
public sealed record HistoriaUstawien(RodzajUstawienia? Rodzaj) : IQuery<IReadOnlyList<UstawienieDto>>, ITenantScoped;

internal sealed class HistoriaUstawienHandler(IFirmaRepository firmy) : IRequestHandler<HistoriaUstawien, Result<IReadOnlyList<UstawienieDto>>>
{
    public async Task<Result<IReadOnlyList<UstawienieDto>>> Handle(HistoriaUstawien request, CancellationToken cancellationToken)
    {
        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<UstawienieDto> lista = firma is null
            ? []
            : [.. firma.Ustawienia
                .Where(u => request.Rodzaj is null || u.Rodzaj == request.Rodzaj)
                .OrderBy(u => u.Rodzaj).ThenBy(u => u.ObowiazujeOd)
                .Select(UstawienieDto.Z)];
        return Result<IReadOnlyList<UstawienieDto>>.Success(lista);
    }
}

/// <summary>Zmiana ustawienia podatkowego od podanego dnia (append-only na osi czasu; poprzednie wartości zostają w historii).</summary>
[RequiresPermission("firma.ustawienia-podatkowe")]
public sealed record UstawUstawienieFirmy(RodzajUstawienia Rodzaj, DateOnly OdDnia, string? Wartosc) : ICommand<UstawienieDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "firma-ustawienie";

    string Security.IAuditSubject.ResourceId => Rodzaj.ToString();
}

public sealed class UstawUstawienieFirmyValidator : AbstractValidator<UstawUstawienieFirmy>
{
    public UstawUstawienieFirmyValidator()
    {
        RuleFor(x => x.Rodzaj).IsInEnum();
        RuleFor(x => x.Wartosc).NotEmpty().MaximumLength(32);
        RuleFor(x => x.OdDnia).Must(d => d.Year is >= 2000 and <= 2100).WithMessage("Data poza dozwolonym zakresem.");
    }
}

internal sealed class UstawUstawienieFirmyHandler(
    IFirmaRepository firmy, IEnumerable<IUstawienieFirmyGuard> guards, IEnumerable<IWartosciUstawienia> wartosci, IIdGenerator ids, IOptions<FirmyOptions> options)
    : IRequestHandler<UstawUstawienieFirmy, Result<UstawienieDto>>
{
    public async Task<Result<UstawienieDto>> Handle(UstawUstawienieFirmy request, CancellationToken cancellationToken)
    {
        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (firma is null)
        {
            return Error.BusinessRule("firma.brak_profilu", "Najpierw uzupełnij dane firmy.");
        }

        if (request is { Rodzaj: RodzajUstawienia.FormaOpodatkowania } && !options.Value.RyczaltDostepny
            && string.Equals(request.Wartosc?.Trim(), "Ryczalt", StringComparison.OrdinalIgnoreCase))
        {
            return Error.BusinessRule("firma.ryczalt_niedostepny", "Ryczałt jest wyłączony w tej instalacji.");
        }

        if (wartosci.FirstOrDefault(w => w.Rodzaj == request.Rodzaj) is { } slownik
            && !(await slownik.DozwoloneAsync(request.OdDnia, cancellationToken).ConfigureAwait(false)).Contains(request.Wartosc?.Trim(), StringComparer.Ordinal))
        {
            return Error.Validation(
                "firma.ustawienie_niepoprawne", "Niedozwolona wartość ustawienia.", new Dictionary<string, string[]> { ["wartosc"] = ["Wybierz wartość obowiązującą w tym dniu."] });
        }

        foreach (var guard in guards)
        {
            var g = await guard.SprawdzAsync(request.Rodzaj, request.OdDnia, cancellationToken).ConfigureAwait(false);
            if (g.IsFailure)
            {
                return g.Error;
            }
        }

        var wynik = firma.UstawOd(new UstawienieFirmyId(ids.NewId()), request.Rodzaj, request.OdDnia, request.Wartosc);
        return wynik.IsFailure ? wynik.Error : UstawienieDto.Z(wynik.Value);
    }
}

internal sealed class FirmaPermissionProvider : IPermissionProvider
{
    public string Modul => "Firmy";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("firma", "odczyt", "Podgląd danych i ustawień firmy"),
        new("firma", "edycja", "Edycja danych firmy"),
        new("firma", "ustawienia-podatkowe", "Zmiana ustawień podatkowych firmy"),
        new("firma", "stan-poczatkowy", "Wprowadzanie i zatwierdzanie stanu początkowego"),
    ];
}

internal sealed class FirmaQueries(IFirmaRepository firmy) : IFirmaQueries
{
    public async Task<UstawieniaNaDzienDto?> UstawieniaNaDzienAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (firma is null)
        {
            return null;
        }

        var wynik = Enum.GetValues<RodzajUstawienia>()
            .Select(r => firma.NaDzien(r, dzien))
            .OfType<UstawienieFirmy>()
            .ToDictionary(u => u.Rodzaj.ToString(), UstawienieDto.Z);
        return new UstawieniaNaDzienDto(dzien, wynik);
    }
}

/// <summary>Strażnik rdzenia: ustawienie nie może obowiązywać przed datą rozpoczęcia ewidencji (domena sprawdza to też niezależnie).</summary>
internal sealed class DataRozpoczeciaEwidencjiGuard(IFirmaRepository firmy) : IUstawienieFirmyGuard
{
    public async Task<Result> SprawdzAsync(RodzajUstawienia rodzaj, DateOnly obowiazujeOd, CancellationToken cancellationToken)
    {
        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        return firma?.DataRozpoczeciaEwidencji is { } start && obowiazujeOd < start
            ? Error.BusinessRule("firma.ustawienie_przed_ewidencja", "Ustawienie nie może obowiązywać przed datą rozpoczęcia ewidencji.")
            : Result.Success();
    }
}
