using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Akcje;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Webhooki;

namespace MojeKpir.Application.Webhooki;

// ---------- DTO ----------

public sealed record SubskrypcjaWebhookaDto(
    Guid Id, string Nazwa, string Url, IReadOnlyList<string> TypyZdarzen, bool Aktywna, DateTimeOffset UtworzonoO, DateTimeOffset SekretZmienionoO)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "webhook";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static SubskrypcjaWebhookaDto Z(SubskrypcjaWebhooka s) => new(s.Id.Value, s.Nazwa, s.Url, s.TypyZdarzen, s.Aktywna, s.UtworzonoO, s.SekretZmienionoO);
}

/// <summary>Sekret podpisu jest zwracany wyłącznie raz (utworzenie, rotacja); w bazie jest tylko zaszyfrowany.</summary>
public sealed record SubskrypcjaZSekretemDto(SubskrypcjaWebhookaDto Subskrypcja, string Sekret) : IAuditSubject
{
    string IAuditSubject.ResourceType => "webhook";

    string IAuditSubject.ResourceId => Subskrypcja.Id.ToString();
}

public sealed record DostawaWebhookaDto(
    Guid Id, Guid SubskrypcjaId, string TypZdarzenia, string Status, int Proby, int? KodHttp, string? Odpowiedz, bool Test,
    DateTimeOffset UtworzonoO, DateTimeOffset? OstatniaProbaO, DateTimeOffset? DostarczonoO)
{
    internal static DostawaWebhookaDto Z(DostawaWebhooka d) => new(
        d.Id.Value, d.SubskrypcjaId.Value, d.TypZdarzenia, d.Status.ToString(), d.Proby, d.KodHttp, d.Odpowiedz, d.Test, d.UtworzonoO, d.OstatniaProbaO, d.DostarczonoO);
}

public sealed record WebhookDane(string Nazwa, string Url, IReadOnlyList<string> TypyZdarzen, bool Aktywna = true);

// ---------- Walidacja wspólna ----------

internal sealed class WebhookDaneValidator : AbstractValidator<WebhookDane>
{
    public WebhookDaneValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(ReguliWebhookow.MaksNazwa);
        RuleFor(x => x.Url).NotEmpty().MaximumLength(ReguliWebhookow.MaksUrl);
        RuleFor(x => x.TypyZdarzen).NotNull().Must(t => t is { Count: > 0 and <= ReguliWebhookow.MaksTypow }).WithMessage($"Typy zdarzeń: 1–{ReguliWebhookow.MaksTypow}.");
        RuleForEach(x => x.TypyZdarzen).NotEmpty().MaximumLength(ReguliWebhookow.MaksKodTypu).When(x => x.TypyZdarzen is not null);
    }
}

internal static class WebhookiWalidacja
{
    /// <summary>Sprawdza adres (HTTPS, allowlista instancji) i to, że typy zdarzeń istnieją w katalogu publicznych kontraktów.</summary>
    public static Result Sprawdz(WebhookDane dane, IWebhookEventCatalog katalog, WebhookOptions options)
    {
        var url = WebhookUrlPolicy.Waliduj(dane.Url, options.DozwoloneHosty);
        if (url.IsFailure)
        {
            return url.Error;
        }

        var nieznane = dane.TypyZdarzen.Where(t => !katalog.IsSubscribable(t)).Distinct(StringComparer.Ordinal).ToList();
        return nieznane.Count == 0
            ? Result.Success()
            : Error.Validation("webhooki.typ_nieznany", $"Nieznane lub niedostępne typy zdarzeń: {string.Join(", ", nieznane)}.");
    }
}

// ---------- Zapytania ----------

[RequiresPermission("webhooki.odczyt")]
public sealed record KatalogZdarzenWebhookow : IQuery<IReadOnlyList<string>>, ITenantScoped;

internal sealed class KatalogZdarzenWebhookowHandler(IWebhookEventCatalog katalog) : IRequestHandler<KatalogZdarzenWebhookow, Result<IReadOnlyList<string>>>
{
    public Task<Result<IReadOnlyList<string>>> Handle(KatalogZdarzenWebhookow request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<IReadOnlyList<string>>>(katalog.Types.ToList());
}

[RequiresPermission("webhooki.odczyt")]
public sealed record ListaWebhookow : IQuery<IReadOnlyList<SubskrypcjaWebhookaDto>>, ITenantScoped;

internal sealed class ListaWebhookowHandler(ISubskrypcjaWebhookaRepository repo) : IRequestHandler<ListaWebhookow, Result<IReadOnlyList<SubskrypcjaWebhookaDto>>>
{
    public async Task<Result<IReadOnlyList<SubskrypcjaWebhookaDto>>> Handle(ListaWebhookow request, CancellationToken cancellationToken) =>
        (await repo.ListAsync(cancellationToken).ConfigureAwait(false)).Select(SubskrypcjaWebhookaDto.Z).ToList();
}

[RequiresPermission("webhooki.odczyt")]
public sealed record PobierzWebhook(Guid Id) : IQuery<SubskrypcjaWebhookaDto>, ITenantScoped;

internal sealed class PobierzWebhookHandler(ISubskrypcjaWebhookaRepository repo) : IRequestHandler<PobierzWebhook, Result<SubskrypcjaWebhookaDto>>
{
    public async Task<Result<SubskrypcjaWebhookaDto>> Handle(PobierzWebhook request, CancellationToken cancellationToken) =>
        await repo.GetAsync(new SubskrypcjaWebhookaId(request.Id), cancellationToken).ConfigureAwait(false) is { } s ? SubskrypcjaWebhookaDto.Z(s) : WebhookiSupport.NieIstnieje;
}

[RequiresPermission("webhooki.odczyt")]
public sealed record ListaDostawWebhooka(Guid Id, string? Status, DateTimeOffset? Przed, int Limit = 50) : IQuery<IReadOnlyList<DostawaWebhookaDto>>, ITenantScoped;

public sealed class ListaDostawWebhookaValidator : AbstractValidator<ListaDostawWebhooka>
{
    public ListaDostawWebhookaValidator()
    {
        RuleFor(x => x.Limit).InclusiveBetween(1, 200);
        RuleFor(x => x.Status).Must(s => Enum.TryParse<StatusDostawyWebhooka>(s, true, out var v) && Enum.IsDefined(v)).When(x => x.Status is not null)
            .WithMessage("Nieznany status dostawy.");
    }
}

internal sealed class ListaDostawWebhookaHandler(ISubskrypcjaWebhookaRepository repo, IDostawaWebhookaRepository dostawy)
    : IRequestHandler<ListaDostawWebhooka, Result<IReadOnlyList<DostawaWebhookaDto>>>
{
    public async Task<Result<IReadOnlyList<DostawaWebhookaDto>>> Handle(ListaDostawWebhooka request, CancellationToken cancellationToken)
    {
        var id = new SubskrypcjaWebhookaId(request.Id);
        if (await repo.GetAsync(id, cancellationToken).ConfigureAwait(false) is null)
        {
            return WebhookiSupport.NieIstnieje;
        }

        StatusDostawyWebhooka? status = request.Status is null ? null : Enum.Parse<StatusDostawyWebhooka>(request.Status, true);
        return (await dostawy.ListAsync(id, status, request.Przed, request.Limit, cancellationToken).ConfigureAwait(false)).Select(DostawaWebhookaDto.Z).ToList();
    }
}

// ---------- Komendy ----------

[RequiresPermission("webhooki.zarzadzanie")]
public sealed record UtworzWebhook(WebhookDane Dane) : ICommand<SubskrypcjaZSekretemDto>, ITenantScoped;

public sealed class UtworzWebhookValidator : AbstractValidator<UtworzWebhook>
{
    public UtworzWebhookValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new WebhookDaneValidator());
}

internal sealed class UtworzWebhookHandler(
    ISubskrypcjaWebhookaRepository repo, IWebhookEventCatalog katalog, IOptions<WebhookOptions> hosty, IFieldEncryptor encryptor, ITenantContext tenant, IIdGenerator ids, TimeProvider time, IOptions<WebhookiOptions> options)
    : IRequestHandler<UtworzWebhook, Result<SubskrypcjaZSekretemDto>>
{
    public async Task<Result<SubskrypcjaZSekretemDto>> Handle(UtworzWebhook request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var sprawdzenie = WebhookiWalidacja.Sprawdz(request.Dane, katalog, hosty.Value);
        if (sprawdzenie.IsFailure)
        {
            return sprawdzenie.Error;
        }

        if ((await repo.ListAsync(cancellationToken).ConfigureAwait(false)).Count >= options.Value.MaksSubskrypcji)
        {
            return Error.BusinessRule("webhooki.limit", $"Najwyżej {options.Value.MaksSubskrypcji} subskrypcji webhooków.");
        }

        var id = new SubskrypcjaWebhookaId(ids.NewId());
        var sekret = AkcjeWlasneSekret.Nowy();
        var zaszyfrowany = await encryptor.EncryptAsync(sekret, WebhookiSupport.Kontekst(tenantId, id.Value), cancellationToken).ConfigureAwait(false);
        var d = request.Dane;
        var nowa = SubskrypcjaWebhooka.Utworz(id, tenantId, d.Nazwa, d.Url, d.TypyZdarzen, d.Aktywna, zaszyfrowany, time.GetUtcNow());
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        repo.Add(nowa.Value);
        return new SubskrypcjaZSekretemDto(SubskrypcjaWebhookaDto.Z(nowa.Value), sekret);
    }
}

[RequiresPermission("webhooki.zarzadzanie")]
public sealed record ZmienWebhook(Guid Id, WebhookDane Dane) : ICommand<SubskrypcjaWebhookaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "webhook";

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienWebhookValidator : AbstractValidator<ZmienWebhook>
{
    public ZmienWebhookValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new WebhookDaneValidator());
}

internal sealed class ZmienWebhookHandler(ISubskrypcjaWebhookaRepository repo, IWebhookEventCatalog katalog, IOptions<WebhookOptions> hosty) : IRequestHandler<ZmienWebhook, Result<SubskrypcjaWebhookaDto>>
{
    public async Task<Result<SubskrypcjaWebhookaDto>> Handle(ZmienWebhook request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new SubskrypcjaWebhookaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return WebhookiSupport.NieIstnieje;
        }

        var sprawdzenie = WebhookiWalidacja.Sprawdz(request.Dane, katalog, hosty.Value);
        if (sprawdzenie.IsFailure)
        {
            return sprawdzenie.Error;
        }

        var d = request.Dane;
        var wynik = s.Zmien(d.Nazwa, d.Url, d.TypyZdarzen, d.Aktywna);
        return wynik.IsFailure ? wynik.Error : SubskrypcjaWebhookaDto.Z(s);
    }
}

[RequiresPermission("webhooki.zarzadzanie")]
public sealed record UsunWebhook(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "webhook";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunWebhookHandler(ISubskrypcjaWebhookaRepository repo, IDostawaWebhookaRepository dostawy) : IRequestHandler<UsunWebhook, Result>
{
    public async Task<Result> Handle(UsunWebhook request, CancellationToken cancellationToken)
    {
        var id = new SubskrypcjaWebhookaId(request.Id);
        if (await repo.GetAsync(id, cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return WebhookiSupport.NieIstnieje;
        }

        await dostawy.RemoveForSubscriptionAsync(id, cancellationToken).ConfigureAwait(false);
        s.OznaczUsunieta();
        repo.Remove(s);
        return Result.Success();
    }
}

[RequiresPermission("webhooki.zarzadzanie")]
public sealed record RotujSekretWebhooka(Guid Id) : ICommand<SubskrypcjaZSekretemDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "webhook";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class RotujSekretWebhookaHandler(ISubskrypcjaWebhookaRepository repo, IFieldEncryptor encryptor, ITenantContext tenant, TimeProvider time)
    : IRequestHandler<RotujSekretWebhooka, Result<SubskrypcjaZSekretemDto>>
{
    public async Task<Result<SubskrypcjaZSekretemDto>> Handle(RotujSekretWebhooka request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await repo.GetAsync(new SubskrypcjaWebhookaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return WebhookiSupport.NieIstnieje;
        }

        var sekret = AkcjeWlasneSekret.Nowy();
        s.RotujSekret(await encryptor.EncryptAsync(sekret, WebhookiSupport.Kontekst(tenantId, s.Id.Value), cancellationToken).ConfigureAwait(false), time.GetUtcNow());
        return new SubskrypcjaZSekretemDto(SubskrypcjaWebhookaDto.Z(s), sekret);
    }
}

/// <summary>Test-ping: synchroniczna wysyłka syntetycznego zdarzenia <c>webhooki.ping.v1</c> tą samą ścieżką (SSRF, podpis) co zwykłe dostawy; wynik trafia do dziennika.</summary>
[RequiresPermission("webhooki.zarzadzanie")]
public sealed record PingWebhooka(Guid Id) : ICommand<DostawaWebhookaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "webhook";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PingWebhookaHandler(
    ISubskrypcjaWebhookaRepository repo, IDostawaWebhookaRepository dostawy, IWebhookSender sender, IWebhookEnvelopeFactory envelope, IFieldEncryptor encryptor,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time, IOptions<WebhookOptions> hosty, IOptions<WebhookiOptions> options)
    : IRequestHandler<PingWebhooka, Result<DostawaWebhookaDto>>
{
    public async Task<Result<DostawaWebhookaDto>> Handle(PingWebhooka request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await repo.GetAsync(new SubskrypcjaWebhookaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return WebhookiSupport.NieIstnieje;
        }

        var uri = WebhookUrlPolicy.Waliduj(s.Url, hosty.Value.DozwoloneHosty);
        if (uri.IsFailure)
        {
            return uri.Error;
        }

        var teraz = time.GetUtcNow();
        if (await dostawy.CountTestsSinceAsync(teraz.AddMinutes(-1), cancellationToken).ConfigureAwait(false) >= options.Value.MaksPingowNaMinute)
        {
            return Error.BusinessRule("webhooki.ping_limit", $"Najwyżej {options.Value.MaksPingowNaMinute} test-pingów na minutę.");
        }

        var sekret = await encryptor.DecryptAsync(s.SekretZaszyfrowany, WebhookiSupport.Kontekst(tenantId, s.Id.Value), cancellationToken).ConfigureAwait(false);
        var id = new DostawaWebhookaId(ids.NewId());
        var body = envelope.BuildPing(id.Value, tenantId.Value, s.Id.Value, teraz);
        var wynik = await sender.SendAsync(new WebhookSendRequest(uri.Value, body, id.Value, ReguliWebhookow.TypPing, sekret), cancellationToken).ConfigureAwait(false);
        var dostawa = DostawaWebhooka.UtworzTest(id, tenantId, s.Id, body, wynik, teraz);
        dostawy.Add(dostawa);
        return DostawaWebhookaDto.Z(dostawa);
    }
}

[RequiresPermission("webhooki.zarzadzanie")]
public sealed record PonowDostaweWebhooka(Guid Id, Guid DostawaId) : ICommand<DostawaWebhookaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "webhook";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PonowDostaweWebhookaHandler(ISubskrypcjaWebhookaRepository repo, IDostawaWebhookaRepository dostawy) : IRequestHandler<PonowDostaweWebhooka, Result<DostawaWebhookaDto>>
{
    public async Task<Result<DostawaWebhookaDto>> Handle(PonowDostaweWebhooka request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new SubskrypcjaWebhookaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return WebhookiSupport.NieIstnieje;
        }

        if (await dostawy.GetAsync(new DostawaWebhookaId(request.DostawaId), cancellationToken).ConfigureAwait(false) is not { } d || d.SubskrypcjaId != s.Id)
        {
            return WebhookiSupport.DostawaNieIstnieje;
        }

        if (d.Test)
        {
            return Error.BusinessRule("webhooki.ponowienie_testu", "Test-pingu nie ponawia się — wyślij nowy.");
        }

        var wynik = d.Ponow();
        return wynik.IsFailure ? wynik.Error : DostawaWebhookaDto.Z(d);
    }
}

// ---------- Uprawnienia i nawigacja ----------

internal sealed class WebhookiPermissionProvider : IPermissionProvider
{
    public string Modul => "Webhooki";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("webhooki", "odczyt", "Podgląd subskrypcji webhooków i dziennika dostaw"),
        new("webhooki", "zarzadzanie", "Tworzenie, zmiana, rotacja sekretu, test i ponawianie webhooków wychodzących", PermissionTags.TylkoWlasciciel),
    ];
}

internal sealed class WebhookiNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("webhooki", "Webhooki", "/ustawienia/webhooki", "tune", "webhooki.odczyt", 135, "Ustawienia"),
    ];
}
