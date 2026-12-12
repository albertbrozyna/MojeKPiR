using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kalendarz;

// ---------- DTO ----------

public sealed record PowiadomienieDto(
    Guid Id, string Typ, string Tytul, string Tresc, string Poziom, string? Link, DateTimeOffset UtworzonoO, DateTimeOffset? PrzeczytanoO, bool Przeczytane)
{
    internal static PowiadomienieDto Z(Powiadomienie p) => new(p.Id.Value, p.Typ, p.Tytul, p.Tresc, p.Poziom.ToString(), p.Link, p.UtworzonoO, p.PrzeczytanoO, p.Przeczytane);
}

public sealed record PreferencjePowiadomienDto(IReadOnlyList<string> Kanaly, string Tryb, IReadOnlyList<string> WyciszoneTypy);

public sealed record PreferencjePowiadomienDane(IReadOnlyList<string> Kanaly, string Tryb = "Natychmiast", IReadOnlyList<string>? WyciszoneTypy = null);

public sealed record KanalPowiadomienDto(string Kod, string Nazwa, bool Obowiazkowy);

internal static class PowiadomieniaSupport
{
    public static readonly Error NieIstnieje = Error.NotFound("powiadomienia.nie_istnieje", "Powiadomienie nie istnieje.");

    public static readonly Error BrakUzytkownika = Error.Forbidden("powiadomienia.brak_uzytkownika", "Skrzynka powiadomień jest dostępna tylko dla zalogowanego użytkownika (nie dla klucza API bez użytkownika).");

    public static PreferencjePowiadomienDto Domyslne { get; } = new(PreferencjePowiadomien.DomyslneKanaly, TrybPowiadomienPocztowych.Natychmiast.ToString(), []);
}

// ---------- Zapytania ----------

[RequiresPermission("powiadomienia.odczyt")]
[AllowApiKey]
public sealed record ListaPowiadomien(bool TylkoNieprzeczytane = false, DateTimeOffset? Przed = null, int Limit = 50) : IQuery<IReadOnlyList<PowiadomienieDto>>, ITenantScoped;

public sealed class ListaPowiadomienValidator : AbstractValidator<ListaPowiadomien>
{
    public ListaPowiadomienValidator() => RuleFor(x => x.Limit).InclusiveBetween(1, 200);
}

internal sealed class ListaPowiadomienHandler(IPowiadomienieRepository repo, ICurrentUser user) : IRequestHandler<ListaPowiadomien, Result<IReadOnlyList<PowiadomienieDto>>>
{
    public async Task<Result<IReadOnlyList<PowiadomienieDto>>> Handle(ListaPowiadomien request, CancellationToken cancellationToken) =>
        user.UserId is not { } u
            ? PowiadomieniaSupport.BrakUzytkownika
            : (await repo.ListAsync(u.Value, request.TylkoNieprzeczytane, request.Przed, request.Limit, cancellationToken).ConfigureAwait(false)).Select(PowiadomienieDto.Z).ToList();
}

[RequiresPermission("powiadomienia.odczyt")]
[AllowApiKey]
public sealed record LiczbaNieprzeczytanychPowiadomien : IQuery<int>, ITenantScoped;

internal sealed class LiczbaNieprzeczytanychPowiadomienHandler(IPowiadomienieRepository repo, ICurrentUser user) : IRequestHandler<LiczbaNieprzeczytanychPowiadomien, Result<int>>
{
    public async Task<Result<int>> Handle(LiczbaNieprzeczytanychPowiadomien request, CancellationToken cancellationToken) =>
        user.UserId is not { } u ? PowiadomieniaSupport.BrakUzytkownika : await repo.CountUnreadAsync(u.Value, cancellationToken).ConfigureAwait(false);
}

[RequiresPermission("powiadomienia.odczyt")]
[AllowApiKey]
public sealed record KanalyPowiadomien : IQuery<IReadOnlyList<KanalPowiadomienDto>>, ITenantScoped;

internal sealed class KanalyPowiadomienHandler(IEnumerable<INotificationChannel> kanaly) : IRequestHandler<KanalyPowiadomien, Result<IReadOnlyList<KanalPowiadomienDto>>>
{
    public Task<Result<IReadOnlyList<KanalPowiadomienDto>>> Handle(KanalyPowiadomien request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<IReadOnlyList<KanalPowiadomienDto>>>(kanaly.OrderBy(k => k.Kod, StringComparer.Ordinal).Select(k => new KanalPowiadomienDto(k.Kod, k.Nazwa, k.Obowiazkowy)).ToList());
}

[RequiresPermission("powiadomienia.odczyt")]
[AllowApiKey]
public sealed record PobierzPreferencjePowiadomien : IQuery<PreferencjePowiadomienDto>, ITenantScoped;

internal sealed class PobierzPreferencjePowiadomienHandler(IPreferencjePowiadomienRepository repo, ICurrentUser user) : IRequestHandler<PobierzPreferencjePowiadomien, Result<PreferencjePowiadomienDto>>
{
    public async Task<Result<PreferencjePowiadomienDto>> Handle(PobierzPreferencjePowiadomien request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } u)
        {
            return PowiadomieniaSupport.BrakUzytkownika;
        }

        return await repo.GetAsync(u.Value, cancellationToken).ConfigureAwait(false) is { } p
            ? new PreferencjePowiadomienDto(p.Kanaly, p.Tryb.ToString(), p.WyciszoneTypy)
            : PowiadomieniaSupport.Domyslne;
    }
}

// ---------- Komendy (wyłącznie na własnej skrzynce) ----------

[RequiresPermission("powiadomienia.odczyt")]
[AllowApiKey]
public sealed record OznaczPowiadomieniePrzeczytane(Guid Id) : ICommand<PowiadomienieDto>, ITenantScoped;

internal sealed class OznaczPowiadomieniePrzeczytaneHandler(IPowiadomienieRepository repo, ICurrentUser user, TimeProvider time)
    : IRequestHandler<OznaczPowiadomieniePrzeczytane, Result<PowiadomienieDto>>
{
    public async Task<Result<PowiadomienieDto>> Handle(OznaczPowiadomieniePrzeczytane request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } u)
        {
            return PowiadomieniaSupport.BrakUzytkownika;
        }

        if (await repo.GetAsync(new PowiadomienieId(request.Id), u.Value, cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PowiadomieniaSupport.NieIstnieje;
        }

        p.OznaczPrzeczytane(time.GetUtcNow());
        return PowiadomienieDto.Z(p);
    }
}

[RequiresPermission("powiadomienia.odczyt")]
[AllowApiKey]
public sealed record OznaczWszystkiePowiadomieniaPrzeczytane : ICommand<int>, ITenantScoped;

internal sealed class OznaczWszystkiePowiadomieniaPrzeczytaneHandler(IPowiadomienieRepository repo, ICurrentUser user, TimeProvider time)
    : IRequestHandler<OznaczWszystkiePowiadomieniaPrzeczytane, Result<int>>
{
    public async Task<Result<int>> Handle(OznaczWszystkiePowiadomieniaPrzeczytane request, CancellationToken cancellationToken) =>
        user.UserId is not { } u ? PowiadomieniaSupport.BrakUzytkownika : await repo.MarkAllReadAsync(u.Value, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
}

[RequiresPermission("powiadomienia.odczyt")]
[AllowApiKey]
public sealed record UsunPowiadomienie(Guid Id) : ICommand, ITenantScoped;

internal sealed class UsunPowiadomienieHandler(IPowiadomienieRepository repo, ICurrentUser user) : IRequestHandler<UsunPowiadomienie, Result>
{
    public async Task<Result> Handle(UsunPowiadomienie request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } u)
        {
            return PowiadomieniaSupport.BrakUzytkownika;
        }

        if (await repo.GetAsync(new PowiadomienieId(request.Id), u.Value, cancellationToken).ConfigureAwait(false) is not { } p)
        {
            return PowiadomieniaSupport.NieIstnieje;
        }

        repo.Remove(p);
        return Result.Success();
    }
}

[RequiresPermission("powiadomienia.odczyt")]
public sealed record UstawPreferencjePowiadomien(PreferencjePowiadomienDane Dane) : ICommand<PreferencjePowiadomienDto>, ITenantScoped;

public sealed class UstawPreferencjePowiadomienValidator : AbstractValidator<UstawPreferencjePowiadomien>
{
    public UstawPreferencjePowiadomienValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.Kanaly).NotNull().Must(k => k is { Count: <= ReguliPowiadomien.MaksKanalow }).When(x => x.Dane is not null);
        RuleForEach(x => x.Dane.Kanaly).Must(ReguliPowiadomien.PoprawnyKod).WithMessage("Niepoprawny kod kanału.").When(x => x.Dane?.Kanaly is not null);
        RuleFor(x => x.Dane.Tryb).Must(KalendarzSupport.PoprawnaNazwaEnum<TrybPowiadomienPocztowych>).WithMessage("Nieznany tryb powiadomień e-mail.").When(x => x.Dane is not null);
        RuleFor(x => x.Dane.WyciszoneTypy).Must(w => w is null || w.Count <= ReguliPowiadomien.MaksWyciszonych).When(x => x.Dane is not null);
        RuleForEach(x => x.Dane.WyciszoneTypy).Must(ReguliPowiadomien.PoprawnyKod).WithMessage("Niepoprawny kod typu.").When(x => x.Dane?.WyciszoneTypy is not null);
    }
}

internal sealed class UstawPreferencjePowiadomienHandler(
    IPreferencjePowiadomienRepository repo, IEnumerable<INotificationChannel> kanaly, ICurrentUser user, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<UstawPreferencjePowiadomien, Result<PreferencjePowiadomienDto>>
{
    public async Task<Result<PreferencjePowiadomienDto>> Handle(UstawPreferencjePowiadomien request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } u)
        {
            return PowiadomieniaSupport.BrakUzytkownika;
        }

        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var znane = kanaly.ToDictionary(k => k.Kod, StringComparer.Ordinal);
        var nieznane = request.Dane.Kanaly.Where(k => !znane.ContainsKey(k)).Distinct(StringComparer.Ordinal).ToList();
        if (nieznane.Count > 0)
        {
            return Error.Validation("powiadomienia.kanal_nieznany", $"Nieznane kanały: {string.Join(", ", nieznane)}.");
        }

        // Kanały obowiązkowe (skrzynka) są zawsze włączone.
        var wybrane = request.Dane.Kanaly.Concat(znane.Values.Where(k => k.Obowiazkowy).Select(k => k.Kod)).ToList();
        var tryb = Enum.Parse<TrybPowiadomienPocztowych>(request.Dane.Tryb, true);
        var p = await repo.GetAsync(u.Value, cancellationToken).ConfigureAwait(false);
        if (p is null)
        {
            var nowe = PreferencjePowiadomien.Utworz(new PreferencjePowiadomienId(ids.NewId()), tenantId, u.Value, wybrane, tryb, request.Dane.WyciszoneTypy ?? []);
            if (nowe.IsFailure)
            {
                return nowe.Error;
            }

            repo.Add(nowe.Value);
            p = nowe.Value;
        }
        else
        {
            var wynik = p.Ustaw(wybrane, tryb, request.Dane.WyciszoneTypy ?? []);
            if (wynik.IsFailure)
            {
                return wynik.Error;
            }
        }

        return new PreferencjePowiadomienDto(p.Kanaly, p.Tryb.ToString(), p.WyciszoneTypy);
    }
}

// ---------- Uprawnienia i nawigacja ----------

internal sealed class PowiadomieniaPermissionProvider : IPermissionProvider
{
    public string Modul => "Powiadomienia";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("powiadomienia", "odczyt", "Własna skrzynka powiadomień: lista, oznaczanie jako przeczytane, usuwanie i preferencje"),
    ];
}

internal sealed class PowiadomieniaNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("powiadomienia", "Powiadomienia", "/powiadomienia", "bell", "powiadomienia.odczyt", 13, "Kalendarz"),
    ];
}
