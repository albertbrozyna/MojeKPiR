using System.Reflection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Security;

internal static class AuditHelpers
{
    public static bool IsAudited(Type request) =>
        typeof(IBaseCommand).IsAssignableFrom(request) && request.GetCustomAttribute<NieAudytowaneAttribute>() is null;

    /// <summary>Aktor wpisu: operator biura (gdy uprawnienia wynikają z powiązania biuro–klient), klucz API albo użytkownik.</summary>
    public static (AuditActorType Type, Guid? Id, Guid? OfficeId) ActorWithOffice(ICurrentUser user, MojeKpir.Application.Biuro.IOfficeAccessContext office) =>
        office is { Active: true, OperatorId: { } operatorId, OfficeId: { } officeId } ? (AuditActorType.OfficeOperator, operatorId, officeId)
        : (Actor(user).Type, Actor(user).Id, null);

    public static (AuditActorType Type, Guid? Id) Actor(ICurrentUser user) =>
        user is { IsApiKey: true, ApiKeyId: { } keyId } ? (AuditActorType.ApiKey, keyId)
        : user.UserId is { } id ? (AuditActorType.User, id.Value) : (AuditActorType.Anonymous, null);

    public static (string? Type, string? Id) Subject(object request, object? response)
    {
        if (request is IAuditSubject r)
        {
            return (r.ResourceType, r.ResourceId);
        }

        return response is IAuditSubject s ? (s.ResourceType, s.ResourceId) : (null, null);
    }

    /// <summary>Wartość wyniku (<c>Result&lt;T&gt;.Value</c>) bez znajomości T — do ustalenia zasobu z odpowiedzi.</summary>
    public static object? ValueOf<TResponse>(TResponse response) =>
        response is IOperationResult { IsSuccess: true } && typeof(TResponse).IsGenericType
            ? typeof(TResponse).GetProperty("Value")?.GetValue(response)
            : null;
}

/// <summary>
/// Audyt sukcesu w tej samej transakcji co zmiana (wewnątrz UoW): akcja, zasób, przed/po z kolektora zmian EF.
/// Wpis i zmiana powstają razem albo wcale.
/// </summary>
[PipelineOrder(800)]
public sealed class AuditBehavior<TRequest, TResponse>(IAuditLog audit, IAuditChangeCollector changes, ICurrentUser user, MojeKpir.Application.Biuro.IOfficeAccessContext office)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Audited = AuditHelpers.IsAudited(typeof(TRequest));

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var response = await next().ConfigureAwait(false);
        if (!Audited || response is IOperationResult { IsFailure: true })
        {
            return response;
        }

        var (actorType, actorId, officeId) = AuditHelpers.ActorWithOffice(user, office);
        var (resourceType, resourceId) = AuditHelpers.Subject(request!, AuditHelpers.ValueOf(response));
        var diff = changes.Collect();
        await audit.AppendAsync(
            new AuditRecord(actorType, actorId, typeof(TRequest).Name, resourceType, resourceId, AuditOutcome.Success, null, diff.Before, diff.After, officeId),
            cancellationToken).ConfigureAwait(false);
        return response;
    }
}

/// <summary>
/// Audyt porażek (poza walidacją) w osobnej transakcji, bo komenda wycofuje swoją. Obejmuje odmowy uprawnień i nieudane logowania.
/// </summary>
[PipelineOrder(150)]
public sealed class AuditFailureBehavior<TRequest, TResponse>(IAuditLog audit, ICurrentUser user, ITenantContext tenant, MojeKpir.Application.Biuro.IOfficeAccessContext office)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Audited = AuditHelpers.IsAudited(typeof(TRequest));

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var response = await next().ConfigureAwait(false);
        if (Audited && response is IOperationResult { IsFailure: true, Error.Type: not ErrorType.Validation } failure)
        {
            var (actorType, actorId, officeId) = AuditHelpers.ActorWithOffice(user, office);
            var (resourceType, resourceId) = AuditHelpers.Subject(request!, null);
            await audit.AppendIndependentAsync(
                new AuditRecord(actorType, actorId, typeof(TRequest).Name, resourceType, resourceId, AuditOutcome.Failure, failure.Error.Code, null, null, officeId),
                tenant.Current,
                user.UserId?.Value,
                cancellationToken).ConfigureAwait(false);
        }

        return response;
    }
}
