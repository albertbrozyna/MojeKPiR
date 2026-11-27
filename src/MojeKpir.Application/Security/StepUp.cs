using System.Reflection;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Security.StepUp;

/// <summary>Operacja krytyczna: wymaga świeżego silnego uwierzytelnienia (<c>auth_time</c> w oknie z <c>Security:StepUpWindow</c>); klucz API nigdy jej nie spełnia.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class RequiresStepUpAttribute : Attribute;

public sealed class SecurityOptions
{
    public const string Section = "Security";

    public TimeSpan StepUpWindow { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Wymuszanie MFA dla ról Owner/Accountant (żądania tenantowe bez MFA → 403 <c>mfa_wymagane</c>).</summary>
    public bool RequireMfaForPrivilegedRoles { get; set; } = true;
}

[PipelineOrder(250)]
public sealed class StepUpBehavior<TRequest, TResponse>(ICurrentUser user, TimeProvider time, Microsoft.Extensions.Options.IOptions<SecurityOptions> options)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
    where TResponse : IResultFactory<TResponse>
{
    private static readonly bool Required = typeof(TRequest).GetCustomAttribute<RequiresStepUpAttribute>() is not null;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (Required && (user.IsApiKey || user.AuthTime is not { } authTime || time.GetUtcNow() - authTime > options.Value.StepUpWindow))
        {
            return TResponse.Failure(Error.Forbidden("auth.step_up_wymagany", "Operacja wymaga ponownego potwierdzenia tożsamości."));
        }

        return await next().ConfigureAwait(false);
    }
}
