using System.Reflection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Tenancy.Behaviors;

/// <summary>Sprawdza <see cref="RequiresPermissionAttribute"/> na podstawie uprawnień członkostwa w bieżącym tenancie (deny by default).</summary>
[PipelineOrder(200)]
public sealed class AuthorizationBehavior<TRequest, TResponse>(ICurrentPermissions permissions)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly string? RequiredPermission = typeof(TRequest).GetCustomAttribute<RequiresPermissionAttribute>()?.Code;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (RequiredPermission is null)
        {
            return await next().ConfigureAwait(false);
        }

        var effective = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return effective is null
            ? TResponse.Failure(Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy."))
            : !effective.Has(RequiredPermission)
                ? TResponse.Failure(Error.Forbidden("auth.brak_uprawnienia", "Brak uprawnienia do wykonania operacji."))
                : await next().ConfigureAwait(false);
    }
}

/// <summary>Żądania <see cref="ITenantScoped"/> wymagają ustawionego tenanta i aktywnego członkostwa.</summary>
[PipelineOrder(400)]
public sealed class TenantContextBehavior<TRequest, TResponse>(ITenantContext tenant, ICurrentPermissions permissions)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool IsScoped = typeof(ITenantScoped).IsAssignableFrom(typeof(TRequest));

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!IsScoped)
        {
            return await next().ConfigureAwait(false);
        }

        if (tenant.Current is null || await permissions.GetAsync(cancellationToken).ConfigureAwait(false) is null)
        {
            return TResponse.Failure(Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy."));
        }

        return await next().ConfigureAwait(false);
    }
}
