using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Security;

public sealed record AuditPage(IReadOnlyList<AuditEntryDto> Items, long? NextCursor);

[RequiresPermission("audyt.przegladaj")]
public sealed record ListaAudytu(
    DateTimeOffset? From, DateTimeOffset? To, Guid? ActorId, string? Action, string? ResourceType, string? ResourceId, long? Cursor, int Limit = 50)
    : IQuery<AuditPage>, ITenantScoped;

internal sealed class ListaAudytuHandler(IAuditLog audit) : IRequestHandler<ListaAudytu, Result<AuditPage>>
{
    public async Task<Result<AuditPage>> Handle(ListaAudytu request, CancellationToken cancellationToken)
    {
        var limit = Math.Clamp(request.Limit, 1, 200);
        var items = await audit.QueryAsync(
            new AuditQuery(request.From, request.To, request.ActorId, request.Action, request.ResourceType, request.ResourceId, request.Cursor, limit), cancellationToken)
            .ConfigureAwait(false);
        return new AuditPage(items, items.Count == limit ? items[^1].Seq : null);
    }
}

[RequiresPermission("audyt.przegladaj")]
public sealed record PobierzWpisAudytu(Guid Id) : IQuery<AuditEntryDto>, ITenantScoped;

internal sealed class PobierzWpisAudytuHandler(IAuditLog audit) : IRequestHandler<PobierzWpisAudytu, Result<AuditEntryDto>>
{
    public async Task<Result<AuditEntryDto>> Handle(PobierzWpisAudytu request, CancellationToken cancellationToken)
    {
        var entry = await audit.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        return entry is null ? Error.NotFound("audyt.nie_znaleziono", "Nie znaleziono wpisu audytu.") : entry;
    }
}

/// <summary>Weryfikacja łańcucha hashy audytu tenanta w zakresie <c>seq</c>.</summary>
[RequiresPermission("audyt.weryfikuj")]
public sealed record WeryfikujAudyt(long? OdSeq, long? DoSeq) : IQuery<AuditVerification>, ITenantScoped;

internal sealed class WeryfikujAudytHandler(IAuditLog audit) : IRequestHandler<WeryfikujAudyt, Result<AuditVerification>>
{
    public async Task<Result<AuditVerification>> Handle(WeryfikujAudyt request, CancellationToken cancellationToken) =>
        await audit.VerifyAsync(request.OdSeq, request.DoSeq, cancellationToken).ConfigureAwait(false);
}

internal sealed class AuditPermissionProvider : Tenancy.Permissions.IPermissionProvider
{
    public string Modul => "Security";

    public IEnumerable<Tenancy.Permissions.PermissionDefinition> Permissions =>
    [
        new("audyt", "przegladaj", "Przeglądanie dziennika audytu", Tenancy.Permissions.PermissionTags.DlaAudytora),
        new("audyt", "weryfikuj", "Weryfikacja łańcucha audytu", Tenancy.Permissions.PermissionTags.DlaAudytora),
    ];
}
