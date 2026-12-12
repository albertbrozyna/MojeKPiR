using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

public interface ISeriaNumeracjiRepository
{
    void Add(SeriaNumeracji seria);

    Task<SeriaNumeracji?> GetAsync(SeriaNumeracjiId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<SeriaNumeracji>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>Liczniki serii per okres. Zwiększenie wykonywane atomowo (blokada wiersza do końca transakcji) — brak luk i duplikatów.</summary>
public interface ILicznikNumeracji
{
    /// <summary>Zwiększa licznik i zwraca nowy numer; rollback transakcji wycofuje też zwiększenie.</summary>
    Task<long> NastepnyAsync(SeriaNumeracjiId seria, string okres, CancellationToken cancellationToken);

    /// <summary>Ostatnio wydany numer w okresie (0, gdy nic nie wydano).</summary>
    Task<long> OstatniAsync(SeriaNumeracjiId seria, string okres, CancellationToken cancellationToken);
}

/// <summary>Kontrakt dla modułów wystawiających dokumenty (05a faktura): nadaje numer w transakcji wywołującego.</summary>
public interface INumeracjaService
{
    Task<Result<string>> NadajNumerAsync(string typDokumentu, DateOnly dataDokumentu, CancellationToken cancellationToken);
}

internal sealed class NumeracjaService(ISeriaNumeracjiRepository serie, ILicznikNumeracji liczniki) : INumeracjaService
{
    public async Task<Result<string>> NadajNumerAsync(string typDokumentu, DateOnly dataDokumentu, CancellationToken cancellationToken)
    {
        var typ = typDokumentu.Trim().ToUpperInvariant();
        var aktywne = (await serie.ListAsync(cancellationToken).ConfigureAwait(false)).Where(s => s.Aktywna && s.TypyDokumentow.Contains(typ)).ToList();
        if (aktywne.Count != 1)
        {
            return Error.BusinessRule(
                aktywne.Count == 0 ? "numeracja.brak_serii" : "numeracja.wiele_serii",
                aktywne.Count == 0 ? $"Brak aktywnej serii numeracji dla typu {typ}." : $"Wiele aktywnych serii numeracji dla typu {typ}.");
        }

        var seria = aktywne[0];
        var okres = WzorzecNumeru.KluczOkresu(seria.Reset, dataDokumentu);
        var numer = await liczniki.NastepnyAsync(seria.Id, okres, cancellationToken).ConfigureAwait(false);
        return seria.ParsowanyWzorzec.Formatuj(numer, dataDokumentu);
    }
}

public sealed record SeriaNumeracjiDto(Guid Id, string Kod, string Nazwa, IReadOnlyList<string> TypyDokumentow, string Wzorzec, string Reset, bool Aktywna)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "seria-numeracji";

    string Security.IAuditSubject.ResourceId => Id.ToString();

    internal static SeriaNumeracjiDto Z(SeriaNumeracji s) => new(s.Id.Value, s.Kod, s.Nazwa, s.TypyDokumentow, s.Wzorzec, s.Reset.ToString(), s.Aktywna);
}

internal static class NumeracjaSupport
{
    public static readonly Error NieIstnieje = Error.NotFound("numeracja.nie_istnieje", "Seria numeracji nie istnieje.");

    /// <summary>Dla każdego typu co najwyżej jedna aktywna seria (wybór serii przy zatwierdzaniu musi być jednoznaczny).</summary>
    public static Error? Kolizja(IEnumerable<SeriaNumeracji> inne, IEnumerable<string> typy)
    {
        var zajete = inne.Where(s => s.Aktywna).SelectMany(s => s.TypyDokumentow).ToHashSet(StringComparer.Ordinal);
        var kolizja = typy.Select(t => t.Trim().ToUpperInvariant()).FirstOrDefault(zajete.Contains);
        return kolizja is null ? null : Error.Conflict("numeracja.typ_zajety", $"Typ {kolizja} ma już aktywną serię numeracji.");
    }
}

[RequiresPermission("numeracja.odczyt")]
[AllowApiKey]
public sealed record ListaSeriiNumeracji : IQuery<IReadOnlyList<SeriaNumeracjiDto>>, ITenantScoped;

internal sealed class ListaSeriiNumeracjiHandler(ISeriaNumeracjiRepository serie) : IRequestHandler<ListaSeriiNumeracji, Result<IReadOnlyList<SeriaNumeracjiDto>>>
{
    public async Task<Result<IReadOnlyList<SeriaNumeracjiDto>>> Handle(ListaSeriiNumeracji request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<SeriaNumeracjiDto>>.Success([.. (await serie.ListAsync(cancellationToken).ConfigureAwait(false)).OrderBy(s => s.Kod, StringComparer.Ordinal).Select(SeriaNumeracjiDto.Z)]);
}

public sealed record SeriaNumeracjiDane(string? Kod, string? Nazwa, IReadOnlyList<string>? TypyDokumentow, string? Wzorzec, ResetNumeracji Reset);

[RequiresPermission("numeracja.zarzadzaj")]
public sealed record UtworzSerieNumeracji(SeriaNumeracjiDane Dane) : ICommand<SeriaNumeracjiDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzSerieNumeracjiValidator : AbstractValidator<UtworzSerieNumeracji>
{
    public UtworzSerieNumeracjiValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class UtworzSerieNumeracjiHandler(ISeriaNumeracjiRepository serie, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<UtworzSerieNumeracji, Result<SeriaNumeracjiDto>>
{
    public async Task<Result<SeriaNumeracjiDto>> Handle(UtworzSerieNumeracji request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var nowa = SeriaNumeracji.Utworz(new SeriaNumeracjiId(ids.NewId()), tenantId, d.Kod, d.Nazwa, d.TypyDokumentow, d.Wzorzec, d.Reset);
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        var istniejace = await serie.ListAsync(cancellationToken).ConfigureAwait(false);
        if (istniejace.Any(s => s.Kod == nowa.Value.Kod))
        {
            return Error.Conflict("numeracja.kod_zajety", "Seria o tym kodzie już istnieje.");
        }

        if (NumeracjaSupport.Kolizja(istniejace, nowa.Value.TypyDokumentow) is { } kolizja)
        {
            return kolizja;
        }

        serie.Add(nowa.Value);
        return SeriaNumeracjiDto.Z(nowa.Value);
    }
}

[RequiresPermission("numeracja.zarzadzaj")]
public sealed record ZmienSerieNumeracji(Guid Id, SeriaNumeracjiDane Dane) : ICommand<SeriaNumeracjiDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "seria-numeracji";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ZmienSerieNumeracjiHandler(ISeriaNumeracjiRepository serie, ILicznikNumeracji liczniki, TimeProvider time)
    : IRequestHandler<ZmienSerieNumeracji, Result<SeriaNumeracjiDto>>
{
    public async Task<Result<SeriaNumeracjiDto>> Handle(ZmienSerieNumeracji request, CancellationToken cancellationToken)
    {
        var wszystkie = await serie.ListAsync(cancellationToken).ConfigureAwait(false);
        var seria = wszystkie.FirstOrDefault(s => s.Id.Value == request.Id);
        if (seria is null)
        {
            return NumeracjaSupport.NieIstnieje;
        }

        var d = request.Dane;
        if (seria.Aktywna && d.TypyDokumentow is not null && NumeracjaSupport.Kolizja(wszystkie.Where(s => s.Id != seria.Id), d.TypyDokumentow) is { } kolizja)
        {
            return kolizja;
        }

        var okres = WzorzecNumeru.KluczOkresu(seria.Reset, DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
        var wydano = await liczniki.OstatniAsync(seria.Id, okres, cancellationToken).ConfigureAwait(false) > 0;
        var wynik = seria.Zmien(d.Nazwa, d.TypyDokumentow, d.Wzorzec, d.Reset, wydano);
        return wynik.IsFailure ? wynik.Error : SeriaNumeracjiDto.Z(seria);
    }
}

[RequiresPermission("numeracja.zarzadzaj")]
public sealed record DezaktywujSerie(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "seria-numeracji";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class DezaktywujSerieHandler(ISeriaNumeracjiRepository serie) : IRequestHandler<DezaktywujSerie, Result>
{
    public async Task<Result> Handle(DezaktywujSerie request, CancellationToken cancellationToken) =>
        await serie.GetAsync(new SeriaNumeracjiId(request.Id), cancellationToken).ConfigureAwait(false) is { } s ? s.Dezaktywuj() : NumeracjaSupport.NieIstnieje;
}

public sealed record PodgladNumeruDto(string Numer, string Okres);

/// <summary>Podgląd następnego numeru (bez zwiększania licznika) — numer jest nadawany dopiero przy zatwierdzeniu dokumentu.</summary>
[RequiresPermission("numeracja.odczyt")]
[AllowApiKey]
public sealed record PodgladNastepnegoNumeru(Guid Id, DateOnly? Data) : IQuery<PodgladNumeruDto>, ITenantScoped;

internal sealed class PodgladNastepnegoNumeruHandler(ISeriaNumeracjiRepository serie, ILicznikNumeracji liczniki, TimeProvider time)
    : IRequestHandler<PodgladNastepnegoNumeru, Result<PodgladNumeruDto>>
{
    public async Task<Result<PodgladNumeruDto>> Handle(PodgladNastepnegoNumeru request, CancellationToken cancellationToken)
    {
        var seria = await serie.GetAsync(new SeriaNumeracjiId(request.Id), cancellationToken).ConfigureAwait(false);
        if (seria is null)
        {
            return NumeracjaSupport.NieIstnieje;
        }

        var data = request.Data ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        var okres = WzorzecNumeru.KluczOkresu(seria.Reset, data);
        var nastepny = await liczniki.OstatniAsync(seria.Id, okres, cancellationToken).ConfigureAwait(false) + 1;
        return new PodgladNumeruDto(seria.ParsowanyWzorzec.Formatuj(nastepny, data), okres);
    }
}

internal sealed class NumeracjaPermissionProvider : IPermissionProvider
{
    public string Modul => "Dokumenty";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("numeracja", "odczyt", "Podgląd serii numeracji dokumentów"),
        new("numeracja", "zarzadzaj", "Tworzenie i zmiana serii numeracji dokumentów"),
    ];
}

internal sealed class NumeracjaNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("numeracja", "Numeracja dokumentów", "/ustawienia/numeracja", "format_list_numbered", "numeracja.odczyt", 25, "Ustawienia"),
    ];
}
