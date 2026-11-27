using MojeKpir.Api.Endpoints;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Authentication;
using MojeKpir.Application.Identity.Passwords;
using MojeKpir.Application.Identity.Registration;
using MojeKpir.Application.Identity.Sessions;

namespace MojeKpir.Api.Identity;

public sealed class RegisterEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/register", async (ZarejestrujKonto command, IDispatcher dispatcher, IdentityRateLimiter limiter, CancellationToken ct) =>
                !limiter.TryAcquire("register", command.Email ?? string.Empty)
                    ? AuthSupport.TooManyRequests()
                    : (await dispatcher.Send(command, ct)).Accepted())
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class ConfirmEmailEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/confirm-email", async (PotwierdzEmail command, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(command, ct)).ToHttpResult())
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class ResendConfirmationEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/resend-confirmation", async (PonowWyslaniePotwierdzenia command, IDispatcher dispatcher, IdentityRateLimiter limiter, CancellationToken ct) =>
                !limiter.TryAcquire("resend", command.Email ?? string.Empty)
                    ? AuthSupport.TooManyRequests()
                    : (await dispatcher.Send(command, ct)).Accepted())
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class LoginEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/login", async (Zaloguj command, IDispatcher dispatcher, IdentityRateLimiter limiter, TimeProvider time, HttpContext http, CancellationToken ct) =>
            {
                if (!limiter.TryAcquire("login", command.Email ?? string.Empty))
                {
                    return AuthSupport.TooManyRequests();
                }

                return (await dispatcher.Send(command, ct)).ToTokenResult(time, http);
            })
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class RefreshEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/refresh", async (OdswiezToken command, IDispatcher dispatcher, TimeProvider time, HttpContext http, CancellationToken ct) =>
                (await dispatcher.Send(command, ct)).ToTokenResult(time, http))
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class LogoutEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/logout", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new Wyloguj(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class ForgotPasswordEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/forgot-password", async (ZapomnialemHasla command, IDispatcher dispatcher, IdentityRateLimiter limiter, CancellationToken ct) =>
                !limiter.TryAcquire("forgot", command.Email ?? string.Empty)
                    ? AuthSupport.TooManyRequests()
                    : (await dispatcher.Send(command, ct)).Accepted())
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}

public sealed class ResetPasswordEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("auth/reset-password", async (ResetujHaslo command, IDispatcher dispatcher, IdentityRateLimiter limiter, CancellationToken ct) =>
                !limiter.TryAcquire("reset", command.Email ?? string.Empty)
                    ? AuthSupport.TooManyRequests()
                    : (await dispatcher.Send(command, ct)).ToHttpResult())
            .AllowAnonymous()
            .RequireRateLimiting(IdentityApiExtensions.AuthStrictPolicy);
}
