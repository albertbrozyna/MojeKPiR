using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MojeKpir.Api.Bff;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Identity;
using MojeKpir.Infrastructure.Identity;

namespace MojeKpir.Api.Identity;

/// <summary>Uwierzytelnianie JWT (ES256, whitelista algorytmu), sprawdzanie odwołania sesji i limity żądań.</summary>
internal static class IdentityApiExtensions
{
    public const string AuthStrictPolicy = "auth-strict";

    public const string HeavyPolicy = "heavy";
    public const string SmartScheme = "Smart";

    public static IServiceCollection AddIdentityApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<IClientInfo, HttpClientInfo>();

        services.Configure<RateLimitSettings>(configuration.GetSection(RateLimitSettings.Section));
        services.AddSingleton<IdentityRateLimiter>();

        services.AddAuthentication(SmartScheme)
            .AddPolicyScheme(SmartScheme, SmartScheme, options => options.ForwardDefaultSelector = context =>
                ApiKeyAuthenticationHandler.ExtractKey(context.Request) is not null
                    ? ApiKeyDefaults.Scheme
                    : context.Request.Headers.ContainsKey("Authorization") || !context.Request.Cookies.ContainsKey(SessionCookieDefaults.CookieName)
                        ? JwtBearerDefaults.AuthenticationScheme
                        : SessionCookieDefaults.Scheme)
            .AddJwtBearer()
            .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyDefaults.Scheme, null)
            .AddScheme<AuthenticationSchemeOptions, SessionCookieAuthenticationHandler>(SessionCookieDefaults.Scheme, null);
        services.AddAntiforgery(options =>
        {
            options.HeaderName = SessionCookieDefaults.CsrfHeader;
            options.Cookie.Name = SessionCookieDefaults.CsrfCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.Path = "/";
        });
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearer>();
        services.AddAuthorization();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                context.HttpContext.RequestServices.GetRequiredService<IZdarzeniaBezpieczenstwa>()
                    .Zglos(ZdarzenieBezpieczenstwa.LimitZadan, "http.429", context.HttpContext.Request.Method);
                return ValueTask.CompletedTask;
            };
            var settings = configuration.GetSection(RateLimitSettings.Section).Get<RateLimitSettings>() ?? new RateLimitSettings();

            options.AddPolicy(AuthStrictPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                ClientKey(context),
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.AuthPermitPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            // Kosztowne operacje (upload, eksport/uruchomienie raportu, uruchomienie akcji/webhooka): osobny, ostrzejszy limit per użytkownik (lub IP).
            options.AddPolicy(HeavyPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                $"heavy:{UserOrIpKey(context)}",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.HeavyPermitPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

            // Zapisy kluczem API (agent/integracja): osobny, ostrzejszy limit per klucz (ADR-058); odczyty kluczem i sesje — limit domyślny.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => IsApiKeyWrite(context)
                ? RateLimitPartition.GetFixedWindowLimiter(
                    $"apikey-write:{context.User.FindFirst("apikey_id")!.Value}",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.ApiKeyWritePermitPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })
                : RateLimitPartition.GetFixedWindowLimiter(
                    UserOrIpKey(context),
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = settings.DefaultPermitPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
        });

        return services;
    }

    public static WebApplication UseIdentityApi(this WebApplication app)
    {
        app.UseRouting();
        // Uwierzytelnienie przed limiterem: partycja „per użytkownik” wymaga zbudowanego principala (wcześniej zawsze trafiała do kubełka IP).
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseCsrfProtection();
        return app;
    }

    private static bool IsApiKeyWrite(HttpContext context) =>
        context.User.FindFirst("apikey_id") is not null
        && !HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) && !HttpMethods.IsOptions(context.Request.Method);

    private static string UserOrIpKey(HttpContext context) =>
        context.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value is { } sub ? $"user:{sub}" : $"ip:{ClientKey(context)}";

    private static string ClientKey(HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private sealed class ConfigureJwtBearer(JwtKeyProvider keys, IOptions<JwtOptions> jwt, TimeProvider time) : IConfigureNamedOptions<JwtBearerOptions>
    {
        public void Configure(string? name, JwtBearerOptions options)
        {
            if (name != JwtBearerDefaults.AuthenticationScheme)
            {
                return;
            }

            Configure(options);
        }

        public void Configure(JwtBearerOptions options)
        {
            options.MapInboundClaims = false;
            options.RequireHttpsMetadata = true;
            options.SaveToken = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Value.Issuer,
                ValidateAudience = true,
                ValidAudience = jwt.Value.Audience,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                ValidAlgorithms = [SecurityAlgorithms.EcdsaSha256],
                ClockSkew = jwt.Value.ClockSkew,
                LifetimeValidator = (notBefore, expires, _, parameters) =>
                {
                    // Czas z TimeProvider (testowalność); wymagane exp, tolerancja ClockSkew.
                    var now = time.GetUtcNow().UtcDateTime;
                    return expires is not null
                        && now <= expires.Value + parameters.ClockSkew
                        && (notBefore is null || now + parameters.ClockSkew >= notBefore.Value);
                },
                IssuerSigningKeyResolver = (_, _, _, _) => keys.ValidationKeys,
            };
            options.Events = new JwtBearerEvents
            {
                OnAuthenticationFailed = context =>
                {
                    // Wygaśnięcie to codzienność klientów API; pozostałe powody (podpis, wystawca, algorytm) oznaczają obcy lub zmieniony token.
                    if (context.Exception is not (SecurityTokenExpiredException or SecurityTokenInvalidLifetimeException))
                    {
                        context.HttpContext.RequestServices.GetRequiredService<IZdarzeniaBezpieczenstwa>()
                            .Zglos(ZdarzenieBezpieczenstwa.TokenOdrzucony, context.Exception.GetType().Name, context.Request.Method);
                    }

                    return Task.CompletedTask;
                },
                OnTokenValidated = async context =>
                {
                    var sid = context.Principal?.FindFirst("sid")?.Value;
                    if (!Guid.TryParse(sid, out var sessionId))
                    {
                        context.Fail("missing session");
                        return;
                    }

                    var status = context.HttpContext.RequestServices.GetRequiredService<ISessionStatus>();
                    var time = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>();
                    if (!await status.IsActiveAsync(new SesjaId(sessionId), time.GetUtcNow(), context.HttpContext.RequestAborted).ConfigureAwait(false))
                    {
                        context.Fail("session revoked");
                    }
                },
            };
        }
    }
}

public sealed class RateLimitSettings
{
    public const string Section = "RateLimiting";

    /// <summary>Limit żądań na minutę na adres IP dla endpointów <c>auth/*</c>.</summary>
    public int AuthPermitPerMinute { get; set; } = 20;

    /// <summary>Limit na minutę per użytkownik (lub IP dla anonimowych).</summary>
    public int DefaultPermitPerMinute { get; set; } = 600;

    /// <summary>Limit na minutę per użytkownik (lub IP) dla kosztownych endpointów (<see cref="IdentityApiExtensions.HeavyPolicy"/>).</summary>
    public int HeavyPermitPerMinute { get; set; } = 30;

    /// <summary>Limit zapisów (POST/PUT/PATCH/DELETE) uwierzytelnionych kluczem API, per klucz na minutę.</summary>
    public int ApiKeyWritePermitPerMinute { get; set; } = 60;

    /// <summary>Limit prób per konto (skrót e-maila) na minutę dla logowania/rejestracji/resetu.</summary>
    public int IdentityPermitPerMinute { get; set; } = 5;
}

/// <summary>Limit per konto (hash e-maila), niezależny od adresu IP — utrudnia credential stuffing i zalewanie skrzynki.</summary>
internal sealed class IdentityRateLimiter(IOptions<RateLimitSettings> options, IZdarzeniaBezpieczenstwa zdarzenia) : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions { PermitLimit = options.Value.IdentityPermitPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));

    public bool TryAcquire(string scope, string email)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToUpperInvariant())));
        using var lease = _limiter.AttemptAcquire($"{scope}:{hash}");
        if (!lease.IsAcquired)
        {
            zdarzenia.Zglos(ZdarzenieBezpieczenstwa.LimitZadan, "limit_konta", scope);
        }

        return lease.IsAcquired;
    }

    public void Dispose() => _limiter.Dispose();
}
