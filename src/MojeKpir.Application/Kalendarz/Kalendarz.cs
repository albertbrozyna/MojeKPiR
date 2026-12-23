using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kalendarz;

// ---------- DTO ----------

public sealed record TerminWlasnyDto(
    Guid Id, string Tytul, string? Opis, DateOnly Data, string Czestotliwosc, int Interwal, DateOnly? PowtarzajDo, int? LiczbaWystapien, string Przesuniecie,
    IReadOnlyList<int> PrzypomnijDniWczesniej, Guid? AdresatUserId, bool Aktywny, bool Ukonczony, DateTimeOffset UtworzonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "termin-kalendarza";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static TerminWlasnyDto Z(TerminWlasny t) => new(
        t.Id.Value, t.Tytul, t.Opis, t.Data, t.Czestotliwosc.ToString(), t.Interwal, t.PowtarzajDo, t.LiczbaWystapien, t.Przesuniecie.ToString(), t.PrzypomnijDniWczesniej,
        t.AdresatUserId, t.Aktywny, t.UkonczonoO is not null, t.UtworzonoO);
}

public sealed record TerminWlasnyDane(
    string Tytul, DateOnly Data, string? Opis = null, string Czestotliwosc = "Brak", int Interwal = 1, DateOnly? PowtarzajDo = null, int? LiczbaWystapien = null,
    string Przesuniecie = "Brak", IReadOnlyList<int>? PrzypomnijDniWczesniej = null, Guid? AdresatUserId = null, bool Aktywny = true);

/// <summary>
/// Wpis widoku kalendarza: termin własny albo termin ze źródła; <see cref="Status"/> to <c>Wlasny</c>, <c>Zweryfikowane</c> lub <c>Niezweryfikowane</c>.
/// <see cref="Id"/> służy do oznaczania wykonania; <see cref="Kwota"/> — ile zostało do zapłaty, gdy jest znana i użytkownik może ją zobaczyć.
/// </summary>
public sealed record WpisKalendarzaDto(
    string Id, DateOnly Data, string Tytul, string? Opis, string Zrodlo, string ZrodloNazwa, string Status, Guid? TerminId, string? Klucz, string? Podstawa,
    bool Wykonany = false, decimal? Kwota = null, string? Link = null);

public sealed record ZrodloTerminowDto(string Kod, string Nazwa, string Status, bool Wlaczone, bool WlaczoneDomyslnie, string? Uwagi);

// ---------- Wspólne ----------

internal static class KalendarzSupport
{
    public const string ZrodloWlasne = "wlasny";

    public static readonly Error NieIstnieje = Error.NotFound("kalendarz.nie_istnieje", "Termin nie istnieje.");

    public static readonly Error ZrodloNieIstnieje = Error.NotFound("kalendarz.zrodlo_nie_istnieje", "Źródło terminów nie istnieje.");

    public static bool PoprawnaNazwaEnum<T>(string? s)
        where T : struct, Enum =>
        s is not null && Enum.TryParse<T>(s, true, out var v) && Enum.IsDefined(v);

    public static Powtarzanie Powtarzanie(TerminWlasnyDane d) =>
        new(Enum.Parse<CzestotliwoscPowtarzania>(d.Czestotliwosc, true), d.Interwal, d.PowtarzajDo, d.LiczbaWystapien);

    public static async Task<Result> SprawdzAdresataAsync(Guid? adresat, ICzlonkostwoRepository czlonkowie, CancellationToken cancellationToken)
    {
        if (adresat is null)
        {
            return Result.Success();
        }

        var c = await czlonkowie.GetAsync(new UserId(adresat.Value), cancellationToken).ConfigureAwait(false);
        return c is { JestAktywne: true } ? Result.Success() : Error.Validation("kalendarz.adresat", "Adresat musi być aktywnym członkiem firmy.");
    }
}

internal sealed class TerminWlasnyDaneValidator : AbstractValidator<TerminWlasnyDane>
{
    public TerminWlasnyDaneValidator()
    {
        RuleFor(x => x.Tytul).NotEmpty().MaximumLength(ReguliKalendarza.MaksTytul);
        RuleFor(x => x.Opis).MaximumLength(ReguliKalendarza.MaksOpis);
        RuleFor(x => x.Czestotliwosc).Must(KalendarzSupport.PoprawnaNazwaEnum<CzestotliwoscPowtarzania>).WithMessage("Nieznana częstotliwość powtarzania.");
        RuleFor(x => x.Przesuniecie).Must(KalendarzSupport.PoprawnaNazwaEnum<PrzesuniecieNaDzienRoboczy>).WithMessage("Nieznany sposób przesunięcia na dzień roboczy.");
        RuleFor(x => x.Interwal).InclusiveBetween(1, Powtarzanie.MaksInterwal);
        RuleFor(x => x.LiczbaWystapien).InclusiveBetween(1, Powtarzanie.MaksLiczba).When(x => x.LiczbaWystapien is not null);
        RuleFor(x => x.PrzypomnijDniWczesniej).Must(l => l is null || (l.Count <= ReguliKalendarza.MaksPrzypomnien && l.All(d => d is >= 0 and <= ReguliKalendarza.MaksDniWczesniej)))
            .WithMessage($"Przypomnienia: do {ReguliKalendarza.MaksPrzypomnien} wartości 0–{ReguliKalendarza.MaksDniWczesniej}.");
    }
}

/// <summary>Zbiera wpisy kalendarza (terminy własne + włączone źródła) z przesunięciami na dzień roboczy; wspólne dla widoku i joba przypomnień.</summary>
internal sealed class KalendarzZbieracz(
    ITerminWlasnyRepository terminy, IUstawienieZrodlaRepository ustawienia, IEnumerable<IDeadlineSource> zrodla, IEnumerable<IZrodloTerminowFirmy> zrodlaFirmy,
    IWykonanieTerminuRepository wykonania, DniWolneKatalog dniWolne)
{
    /// <summary><paramref name="doFirmy"/> — koniec przedziału dla źródeł liczących terminy z danych firmy (są droższe, a przypomnienia patrzą na nie tylko kilka dni naprzód).</summary>
    public async Task<IReadOnlyList<WpisZPrzypomnieniami>> ZbierzAsync(DateOnly od, DateOnly @do, DateOnly doFirmy, CancellationToken cancellationToken)
    {
        var wykonane = await wykonania.KluczeAsync(cancellationToken).ConfigureAwait(false);
        var wynik = new List<WpisZPrzypomnieniami>();
        foreach (var t in await terminy.ListAsync(true, cancellationToken).ConfigureAwait(false))
        {
            foreach (var data in t.Wystapienia(od, @do, dniWolne.CzyWolny))
            {
                var id = $"{KalendarzSupport.ZrodloWlasne}:{t.Id.Value:N}:{data:yyyyMMdd}";
                wynik.Add(new WpisZPrzypomnieniami(
                    new WpisKalendarzaDto(id, data, t.Tytul, t.Opis, KalendarzSupport.ZrodloWlasne, "Własne", "Wlasny", t.Id.Value, null, null, wykonane.Contains(id)),
                    t.PrzypomnijDniWczesniej, t.AdresatUserId));
            }
        }

        var stan = (await ustawienia.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(u => u.Kod, u => u.Wlaczone, StringComparer.Ordinal);
        foreach (var z in zrodla.Where(z => stan.TryGetValue(z.Kod, out var wl) ? wl : z.WlaczoneDomyslnie))
        {
            foreach (var p in z.Terminy(od, @do, dniWolne.CzyWolny).Where(p => p.Data >= od && p.Data <= @do))
            {
                wynik.Add(Wpis(z.Kod, z.Nazwa, z.Status, p, null));
            }
        }

        foreach (var z in zrodlaFirmy.Where(z => stan.GetValueOrDefault(z.Kod, true)))
        {
            wynik.AddRange((await z.TerminyAsync(od, doFirmy, cancellationToken).ConfigureAwait(false)).Select(p => Wpis(z.Kod, z.Nazwa, StatusZrodlaTerminow.Zweryfikowane, p, z.UprawnienieDoSzczegolow)));
        }

        return [.. wynik.OrderBy(w => w.Wpis.Data).ThenBy(w => w.Wpis.Tytul, StringComparer.Ordinal)];

        WpisZPrzypomnieniami Wpis(string kod, string nazwa, StatusZrodlaTerminow status, TerminZrodla p, string? uprawnienie)
        {
            var id = $"{kod}:{p.Klucz}";
            return new WpisZPrzypomnieniami(
                new WpisKalendarzaDto(id, p.Data, p.Tytul, p.Opis, kod, nazwa, status.ToString(), null, p.Klucz, p.Podstawa, p.Wykonany || wykonane.Contains(id), p.Kwota, p.Link), null, null, uprawnienie);
        }
    }
}

/// <summary><paramref name="Uprawnienie"/> — wymagane, by zobaczyć kwotę, opis i odnośnik.</summary>
internal sealed record WpisZPrzypomnieniami(WpisKalendarzaDto Wpis, IReadOnlyList<int>? Dni, Guid? Adresat, string? Uprawnienie = null);

// ---------- Zapytania ----------

[RequiresPermission("kalendarz.odczyt")]
[AllowApiKey]
public sealed record PodgladKalendarza(DateOnly Od, DateOnly Do) : IQuery<IReadOnlyList<WpisKalendarzaDto>>, ITenantScoped;

public sealed class PodgladKalendarzaValidator : AbstractValidator<PodgladKalendarza>
{
    public PodgladKalendarzaValidator(IOptions<KalendarzOptions> options)
    {
        RuleFor(x => x.Do).GreaterThanOrEqualTo(x => x.Od).WithMessage("Koniec przedziału nie może być wcześniejszy niż początek.");
        RuleFor(x => x).Must(x => x.Do.DayNumber - x.Od.DayNumber <= options.Value.MaksZakresDni).WithMessage($"Przedział do {options.Value.MaksZakresDni} dni.").OverridePropertyName("Do");
    }
}

internal sealed class PodgladKalendarzaHandler(KalendarzZbieracz zbieracz, ICurrentPermissions uprawnienia) : IRequestHandler<PodgladKalendarza, Result<IReadOnlyList<WpisKalendarzaDto>>>
{
    public async Task<Result<IReadOnlyList<WpisKalendarzaDto>>> Handle(PodgladKalendarza request, CancellationToken cancellationToken)
    {
        var u = await uprawnienia.GetAsync(cancellationToken).ConfigureAwait(false);
        return (await zbieracz.ZbierzAsync(request.Od, request.Do, request.Do, cancellationToken).ConfigureAwait(false))
            .Select(w => w.Uprawnienie is null || u?.Has(w.Uprawnienie) == true ? w.Wpis : w.Wpis with { Kwota = null, Opis = null, Link = null }).ToList();
    }
}

[RequiresPermission("kalendarz.odczyt")]
[AllowApiKey]
public sealed record ListaTerminowWlasnych : IQuery<IReadOnlyList<TerminWlasnyDto>>, ITenantScoped;

internal sealed class ListaTerminowWlasnychHandler(ITerminWlasnyRepository repo) : IRequestHandler<ListaTerminowWlasnych, Result<IReadOnlyList<TerminWlasnyDto>>>
{
    public async Task<Result<IReadOnlyList<TerminWlasnyDto>>> Handle(ListaTerminowWlasnych request, CancellationToken cancellationToken) =>
        (await repo.ListAsync(false, cancellationToken).ConfigureAwait(false)).Select(TerminWlasnyDto.Z).ToList();
}

[RequiresPermission("kalendarz.odczyt")]
[AllowApiKey]
public sealed record PobierzTerminWlasny(Guid Id) : IQuery<TerminWlasnyDto>, ITenantScoped;

internal sealed class PobierzTerminWlasnyHandler(ITerminWlasnyRepository repo) : IRequestHandler<PobierzTerminWlasny, Result<TerminWlasnyDto>>
{
    public async Task<Result<TerminWlasnyDto>> Handle(PobierzTerminWlasny request, CancellationToken cancellationToken) =>
        await repo.GetAsync(new TerminWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is { } t ? TerminWlasnyDto.Z(t) : KalendarzSupport.NieIstnieje;
}

[RequiresPermission("kalendarz.odczyt")]
[AllowApiKey]
public sealed record ListaZrodelTerminow : IQuery<IReadOnlyList<ZrodloTerminowDto>>, ITenantScoped;

internal sealed class ListaZrodelTerminowHandler(IEnumerable<IDeadlineSource> zrodla, IEnumerable<IZrodloTerminowFirmy> zrodlaFirmy, IUstawienieZrodlaRepository ustawienia)
    : IRequestHandler<ListaZrodelTerminow, Result<IReadOnlyList<ZrodloTerminowDto>>>
{
    public async Task<Result<IReadOnlyList<ZrodloTerminowDto>>> Handle(ListaZrodelTerminow request, CancellationToken cancellationToken)
    {
        var stan = (await ustawienia.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(u => u.Kod, u => u.Wlaczone, StringComparer.Ordinal);
        return zrodla.Select(ZrodloDto.Z).Concat(zrodlaFirmy.Select(ZrodloDto.Z)).OrderBy(z => z.Kod, StringComparer.Ordinal)
            .Select(z => stan.TryGetValue(z.Kod, out var wl) ? z with { Wlaczone = wl } : z).ToList();
    }
}

/// <summary>Opis źródła w stanie domyślnym.</summary>
internal static class ZrodloDto
{
    public static ZrodloTerminowDto Z(IDeadlineSource z) => new(z.Kod, z.Nazwa, z.Status.ToString(), z.WlaczoneDomyslnie, z.WlaczoneDomyslnie, z.Uwagi);

    public static ZrodloTerminowDto Z(IZrodloTerminowFirmy z) => new(z.Kod, z.Nazwa, nameof(StatusZrodlaTerminow.Zweryfikowane), true, true, null);
}

// ---------- Komendy ----------

[RequiresPermission("kalendarz.zarzadzanie")]
[AllowApiKey]
public sealed record UtworzTerminWlasny(TerminWlasnyDane Dane) : ICommand<TerminWlasnyDto>, ITenantScoped;

public sealed class UtworzTerminWlasnyValidator : AbstractValidator<UtworzTerminWlasny>
{
    public UtworzTerminWlasnyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new TerminWlasnyDaneValidator());
}

internal sealed class UtworzTerminWlasnyHandler(
    ITerminWlasnyRepository repo, ICzlonkostwoRepository czlonkowie, ITenantContext tenant, IIdGenerator ids, TimeProvider time, IOptions<KalendarzOptions> options)
    : IRequestHandler<UtworzTerminWlasny, Result<TerminWlasnyDto>>
{
    public async Task<Result<TerminWlasnyDto>> Handle(UtworzTerminWlasny request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if ((await repo.ListAsync(false, cancellationToken).ConfigureAwait(false)).Count >= options.Value.MaksTerminow)
        {
            return Error.BusinessRule("kalendarz.limit", $"Najwyżej {options.Value.MaksTerminow} terminów własnych.");
        }

        var d = request.Dane;
        var adresat = await KalendarzSupport.SprawdzAdresataAsync(d.AdresatUserId, czlonkowie, cancellationToken).ConfigureAwait(false);
        if (adresat.IsFailure)
        {
            return adresat.Error;
        }

        var nowy = TerminWlasny.Utworz(
            new TerminWlasnyId(ids.NewId()), tenantId, d.Tytul, d.Opis, d.Data, KalendarzSupport.Powtarzanie(d), Enum.Parse<PrzesuniecieNaDzienRoboczy>(d.Przesuniecie, true),
            d.PrzypomnijDniWczesniej ?? [], d.AdresatUserId, d.Aktywny, time.GetUtcNow());
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        repo.Add(nowy.Value);
        return TerminWlasnyDto.Z(nowy.Value);
    }
}

[RequiresPermission("kalendarz.zarzadzanie")]
[AllowApiKey]
public sealed record ZmienTerminWlasny(Guid Id, TerminWlasnyDane Dane) : ICommand<TerminWlasnyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "termin-kalendarza";

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienTerminWlasnyValidator : AbstractValidator<ZmienTerminWlasny>
{
    public ZmienTerminWlasnyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new TerminWlasnyDaneValidator());
}

internal sealed class ZmienTerminWlasnyHandler(ITerminWlasnyRepository repo, ICzlonkostwoRepository czlonkowie) : IRequestHandler<ZmienTerminWlasny, Result<TerminWlasnyDto>>
{
    public async Task<Result<TerminWlasnyDto>> Handle(ZmienTerminWlasny request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new TerminWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } t)
        {
            return KalendarzSupport.NieIstnieje;
        }

        var d = request.Dane;
        var adresat = await KalendarzSupport.SprawdzAdresataAsync(d.AdresatUserId, czlonkowie, cancellationToken).ConfigureAwait(false);
        if (adresat.IsFailure)
        {
            return adresat.Error;
        }

        var wynik = t.Zmien(d.Tytul, d.Opis, d.Data, KalendarzSupport.Powtarzanie(d), Enum.Parse<PrzesuniecieNaDzienRoboczy>(d.Przesuniecie, true), d.PrzypomnijDniWczesniej ?? [], d.AdresatUserId, d.Aktywny);
        return wynik.IsFailure ? wynik.Error : TerminWlasnyDto.Z(t);
    }
}

[RequiresPermission("kalendarz.zarzadzanie")]
[AllowApiKey]
public sealed record UsunTerminWlasny(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "termin-kalendarza";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunTerminWlasnyHandler(ITerminWlasnyRepository repo) : IRequestHandler<UsunTerminWlasny, Result>
{
    public async Task<Result> Handle(UsunTerminWlasny request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new TerminWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } t)
        {
            return KalendarzSupport.NieIstnieje;
        }

        t.OznaczUsuniety();
        repo.Remove(t);
        return Result.Success();
    }
}

[RequiresPermission("kalendarz.zarzadzanie")]
[AllowApiKey]
public sealed record UkonczTerminWlasny(Guid Id) : ICommand<TerminWlasnyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "termin-kalendarza";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UkonczTerminWlasnyHandler(ITerminWlasnyRepository repo, TimeProvider time) : IRequestHandler<UkonczTerminWlasny, Result<TerminWlasnyDto>>
{
    public async Task<Result<TerminWlasnyDto>> Handle(UkonczTerminWlasny request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new TerminWlasnyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } t)
        {
            return KalendarzSupport.NieIstnieje;
        }

        var wynik = t.Ukoncz(time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : TerminWlasnyDto.Z(t);
    }
}

/// <summary>Włącza/wyłącza źródło terminów dla firmy (rejestr <see cref="IDeadlineSource"/>); nieznany kod → 404.</summary>
[RequiresPermission("kalendarz.zarzadzanie")]
public sealed record UstawZrodloTerminow(string Kod, bool Wlaczone) : ICommand<ZrodloTerminowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "zrodlo-terminow";

    string IAuditSubject.ResourceId => Kod;
}

public sealed class UstawZrodloTerminowValidator : AbstractValidator<UstawZrodloTerminow>
{
    public UstawZrodloTerminowValidator() => RuleFor(x => x.Kod).NotEmpty().MaximumLength(ReguliKalendarza.MaksKodZrodla);
}

internal sealed class UstawZrodloTerminowHandler(
    IEnumerable<IDeadlineSource> zrodla, IEnumerable<IZrodloTerminowFirmy> zrodlaFirmy, IUstawienieZrodlaRepository repo, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<UstawZrodloTerminow, Result<ZrodloTerminowDto>>
{
    public async Task<Result<ZrodloTerminowDto>> Handle(UstawZrodloTerminow request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (zrodla.Select(ZrodloDto.Z).Concat(zrodlaFirmy.Select(ZrodloDto.Z)).FirstOrDefault(z => z.Kod == request.Kod) is not { } zrodlo)
        {
            return KalendarzSupport.ZrodloNieIstnieje;
        }

        var istniejace = (await repo.ListAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(u => u.Kod == zrodlo.Kod);
        if (istniejace is null)
        {
            repo.Add(UstawienieZrodlaTerminow.Utworz(new UstawienieZrodlaTerminowId(ids.NewId()), tenantId, zrodlo.Kod, request.Wlaczone));
        }
        else
        {
            istniejace.Ustaw(request.Wlaczone);
        }

        return zrodlo with { Wlaczone = request.Wlaczone };
    }
}

// ---------- Uprawnienia i nawigacja ----------

internal sealed class KalendarzPermissionProvider : IPermissionProvider
{
    public string Modul => "Kalendarz";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("kalendarz", "odczyt", "Podgląd kalendarza terminów, terminów własnych i źródeł terminów"),
        new("kalendarz", "zarzadzanie", "Tworzenie, zmiana i usuwanie terminów własnych oraz włączanie źródeł terminów"),
    ];
}

internal sealed class KalendarzNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("kalendarz", "Kalendarz", "/kalendarz", "calendar", "kalendarz.odczyt", 12, "Kalendarz"),
    ];
}
