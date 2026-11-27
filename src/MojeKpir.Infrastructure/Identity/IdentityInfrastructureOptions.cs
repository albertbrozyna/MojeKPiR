namespace MojeKpir.Infrastructure.Identity;

/// <summary>Opcje infrastruktury tożsamości (sekcja <c>Identity</c>, wspólna z opcjami Application).</summary>
public sealed class IdentityInfrastructureOptions
{
    /// <summary>OWASP Password Storage Cheat Sheet: PBKDF2-HMAC-SHA512 — 210 000 iteracji (ADR-014).</summary>
    public int PasswordHashIterations { get; set; } = 210_000;

    public int MaxFailedAccessAttempts { get; set; } = 5;

    public TimeSpan LockoutDuration { get; set; } = TimeSpan.FromMinutes(15);

    public TimeSpan EmailTokenLifetime { get; set; } = TimeSpan.FromDays(1);

    public TimeSpan PasswordResetTokenLifetime { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Krótki cache statusu sesji; 0 = bez cache (odwołanie natychmiast).</summary>
    public int SessionStatusCacheSeconds { get; set; } = 5;

    public string? BootstrapAdminEmail { get; set; }

    public int MinPasswordLength { get; set; } = 12;
}
