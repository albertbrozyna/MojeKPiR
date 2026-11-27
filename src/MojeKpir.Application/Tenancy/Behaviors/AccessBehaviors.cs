using System.Reflection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Tenancy.Behaviors;

/// <summary>Klucz API ma dostęp wyłącznie do żądań oznaczonych <see cref="AllowApiKeyAttribute"/> (zarządzanie członkami, rolami, kluczami, MFA itp. jest wykluczone).</summary>
[PipelineOrder(120)]
public sealed class ApiKeyAccessBehavior<TRequest, TResponse>(ICurrentUser user)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Allowed = typeof(TRequest).GetCustomAttribute<AllowApiKeyAttribute>() is not null;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken) =>
        user.IsApiKey && !Allowed
            ? TResponse.Failure(Error.Forbidden("auth.klucz_api_niedozwolony", "Ta operacja nie jest dostępna dla kluczy API."))
            : await next().ConfigureAwait(false);
}

/// <summary>
/// Użytkownik z rolą Owner/Accountant w bieżącej firmie musi uwierzytelnić się z MFA (<c>amr</c> zawiera <c>mfa</c>);
/// w przeciwnym razie żądania firmy są odrzucane (<c>mfa_wymagane</c>), a dostępne pozostają endpointy konta/MFA.
/// </summary>
[PipelineOrder(210)]
public sealed class MfaEnforcementBehavior<TRequest, TResponse>(ICurrentUser user, ICurrentPermissions permissions, IOptions<SecurityOptions> options)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Scoped = typeof(ITenantScoped).IsAssignableFrom(typeof(TRequest));

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (Scoped && options.Value.RequireMfaForPrivilegedRoles && !user.IsApiKey && !user.AuthenticationMethods.Contains("mfa"))
        {
            var effective = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
            if (effective is { Privileged: true })
            {
                return TResponse.Failure(Error.Forbidden("mfa_wymagane", "Rola właściciela lub księgowego wymaga włączonego uwierzytelniania dwuskładnikowego."));
            }
        }

        return await next().ConfigureAwait(false);
    }
}
