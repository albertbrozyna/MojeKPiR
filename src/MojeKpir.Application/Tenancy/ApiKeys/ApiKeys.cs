using System.Security.Cryptography;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Tenancy.ApiKeys;

/// <summary>Format klucza: <c>mkp_{tenant:N}_{sekret}</c>; id tenanta nie jest tajny (pozwala ustawić kontekst przed wyszukaniem po prefiksie).</summary>
public static class ApiKeyFormat
{
    public const string Scheme = "ApiKey";
    public const string Prefix = "mkp_";
    public const int PrefixLength = 8;

    public static (string Key, string Prefix, string Hash) Generate(MojeKpir.Domain.SharedKernel.Primitives.TenantId tenant)
    {
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(30)).Replace('+', 'A').Replace('/', 'B').TrimEnd('=');
        return ($"{Prefix}{tenant.Value:N}_{secret}", secret[..PrefixLength], RefreshTokenSecret.Hash(secret));
    }

    /// <summary>Rozbiera klucz na tenanta, prefiks i hash sekretu; <c>null</c> przy złym formacie.</summary>
    public static (MojeKpir.Domain.SharedKernel.Primitives.TenantId Tenant, string Prefix, string Hash)? Parse(string key)
    {
        if (!key.StartsWith(Prefix, StringComparison.Ordinal) || key.Length < Prefix.Length + 33 + PrefixLength || key[Prefix.Length + 32] != '_')
        {
            return null;
        }

        if (!Guid.TryParseExact(key.AsSpan(Prefix.Length, 32), "N", out var tenant))
        {
            return null;
        }

        var secret = key[(Prefix.Length + 33)..];
        return secret.Length < PrefixLength ? null : (new(tenant), secret[..PrefixLength], RefreshTokenSecret.Hash(secret));
    }
}

public sealed record KluczApiDto(Guid Id, string Nazwa, string Prefiks, IReadOnlyCollection<string> Uprawnienia, DateTimeOffset WygasaO, DateTimeOffset? OstatnioUzyto, bool Odwolany)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "klucz-api";

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed record UtworzonyKluczApiDto(KluczApiDto Klucz, string Sekret);

/// <summary>Tworzy klucz API (sekret zwracany raz); zakres ⊆ uprawnienia twórcy, wygasanie obowiązkowe (max z konfiguracji).</summary>
[RequiresPermission("klucze-api.zarzadzaj")]
[RequiresStepUp]
public sealed record UtworzKluczApi(string Nazwa, IReadOnlyList<string> Uprawnienia, int DniWaznosci) : ICommand<UtworzonyKluczApiDto>, ITenantScoped;

public sealed class UtworzKluczApiValidator : AbstractValidator<UtworzKluczApi>
{
    public UtworzKluczApiValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(KluczApi.MaksymalnaDlugoscNazwy);
        RuleFor(x => x.Uprawnienia).NotEmpty().Must(u => u.Count <= 200);
        RuleFor(x => x.DniWaznosci).InclusiveBetween(1, 3650);
    }
}

internal sealed class UtworzKluczApiHandler(
    ITenantContext tenant, ICurrentUser user, IKluczApiRepository keys, PermissionCatalog catalog, ICurrentPermissions permissions,
    IIdGenerator ids, TimeProvider time, IOptions<TenancyOptions> options) : IRequestHandler<UtworzKluczApi, Result<UtworzonyKluczApiDto>>
{
    public async Task<Result<UtworzonyKluczApiDto>> Handle(UtworzKluczApi request, CancellationToken cancellationToken)
    {
        var actor = (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))!;
        var check = RolaMapping.CheckPermissions(request.Uprawnienia, catalog, actor);
        if (check.IsFailure)
        {
            return check.Error;
        }

        var tenantId = tenant.RequireTenant();
        var (key, prefix, hash) = ApiKeyFormat.Generate(tenantId);
        var now = time.GetUtcNow();
        var created = KluczApi.Utworz(
            new KluczApiId(ids.NewId()), tenantId, request.Nazwa, prefix, hash, request.Uprawnienia, user.UserId!.Value, now,
            now.AddDays(request.DniWaznosci), options.Value.ApiKeyMaxLifetime);
        if (created.IsFailure)
        {
            return created.Error;
        }

        keys.Add(created.Value);
        return new UtworzonyKluczApiDto(created.Value.ToDto(), key);
    }
}

internal static class ApiKeyMapping
{
    public static KluczApiDto ToDto(this KluczApi k) => new(k.Id.Value, k.Nazwa, k.Prefiks, k.Uprawnienia, k.WygasaO, k.OstatnioUzyto, k.Odwolany);
}

[RequiresPermission("klucze-api.zarzadzaj")]
[RequiresStepUp]
public sealed record OdwolajKluczApi(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "klucz-api";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class OdwolajKluczApiHandler(IKluczApiRepository keys) : IRequestHandler<OdwolajKluczApi, Result>
{
    public async Task<Result> Handle(OdwolajKluczApi request, CancellationToken cancellationToken)
    {
        var key = await keys.GetAsync(new KluczApiId(request.Id), cancellationToken).ConfigureAwait(false);
        if (key is null)
        {
            return Error.NotFound("klucz_api.nie_znaleziono", "Nie znaleziono klucza API.");
        }

        key.Odwolaj();
        return Result.Success();
    }
}

[RequiresPermission("klucze-api.odczyt")]
public sealed record ListaKluczyApi : IQuery<IReadOnlyList<KluczApiDto>>, ITenantScoped;

internal sealed class ListaKluczyApiHandler(IKluczApiRepository keys) : IRequestHandler<ListaKluczyApi, Result<IReadOnlyList<KluczApiDto>>>
{
    public async Task<Result<IReadOnlyList<KluczApiDto>>> Handle(ListaKluczyApi request, CancellationToken cancellationToken)
    {
        IReadOnlyList<KluczApiDto> list = (await keys.ListAsync(cancellationToken).ConfigureAwait(false)).Select(k => k.ToDto()).ToList();
        return Result<IReadOnlyList<KluczApiDto>>.Success(list);
    }
}
