using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Tenancy;

public sealed record UprawnienieDto(string Kod, string Akcja, string Opis, bool TylkoWlasciciel);

public sealed record GrupaUprawnienDto(string Modul, string Zasob, IReadOnlyList<UprawnienieDto> Uprawnienia);

/// <summary>Katalog uprawnień pogrupowany po module i zasobie (dla UI zarządzania rolami).</summary>
[RequiresPermission("role.odczyt")]
[AllowApiKey]
public sealed record KatalogUprawnien : IQuery<IReadOnlyList<GrupaUprawnienDto>>, ITenantScoped;

internal sealed class KatalogUprawnienHandler(PermissionCatalog catalog, Tlumaczenia.ITranslator translator) : IRequestHandler<KatalogUprawnien, Result<IReadOnlyList<GrupaUprawnienDto>>>
{
    public Task<Result<IReadOnlyList<GrupaUprawnienDto>>> Handle(KatalogUprawnien request, CancellationToken cancellationToken)
    {
        IReadOnlyList<GrupaUprawnienDto> groups = catalog.All
            .GroupBy(d => (Modul: catalog.ModulOf(d.Kod), d.Zasob))
            .OrderBy(g => g.Key.Modul, StringComparer.Ordinal).ThenBy(g => g.Key.Zasob, StringComparer.Ordinal)
            .Select(g => new GrupaUprawnienDto(
                g.Key.Modul,
                g.Key.Zasob,
                [.. g.Select(d => new UprawnienieDto(d.Kod, d.Akcja, translator.Has("permission." + d.Kod) ? translator.T("permission." + d.Kod) : d.Opis, d.Tags.HasFlag(PermissionTags.TylkoWlasciciel)))]))
            .ToList();
        return Task.FromResult(Result<IReadOnlyList<GrupaUprawnienDto>>.Success(groups));
    }
}

/// <summary>Efektywne uprawnienia zalogowanego użytkownika w bieżącej firmie (dla UI); bez osobnego uprawnienia.</summary>
public sealed record MojeUprawnienia : IQuery<IReadOnlyList<string>>;

internal sealed class MojeUprawnieniaHandler(ICurrentPermissions permissions) : IRequestHandler<MojeUprawnienia, Result<IReadOnlyList<string>>>
{
    public async Task<Result<IReadOnlyList<string>>> Handle(MojeUprawnienia request, CancellationToken cancellationToken)
    {
        var effective = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return effective is null
            ? TenancyErrors.NoTenant
            : Result<IReadOnlyList<string>>.Success([.. effective.Codes.Order(StringComparer.Ordinal)]);
    }
}
