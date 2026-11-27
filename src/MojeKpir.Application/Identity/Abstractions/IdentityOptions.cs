using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Konfiguracja tożsamości (sekcja <c>Identity</c>); wartości domyślne uzasadnia ADR-013.</summary>
public sealed class IdentityOptions
{
    public const string Section = "Identity";

    public TimeSpan AccessTokenLifetime { get; set; } = TimeSpan.FromMinutes(10);

    /// <summary>Czas życia pojedynczego refresh tokenu (przesuwany rotacją, ograniczony <see cref="SessionLifetime"/>).</summary>
    public TimeSpan RefreshTokenLifetime { get; set; } = TimeSpan.FromDays(14);

    /// <summary>Absolutny limit życia sesji (rodziny tokenów).</summary>
    public TimeSpan SessionLifetime { get; set; } = TimeSpan.FromDays(90);

    /// <summary>Limit bezczynności sesji cookie (BFF); absolutny limit to <see cref="SessionLifetime"/>.</summary>
    public TimeSpan CookieIdleTimeout { get; set; } = TimeSpan.FromMinutes(30);

    public int MinPasswordLength { get; set; } = PolitykaHasla.DomyslnaMinimalnaDlugosc;

    /// <summary>Podstawowy adres aplikacji internetowej używany w linkach z e-maili.</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:5173";
}
