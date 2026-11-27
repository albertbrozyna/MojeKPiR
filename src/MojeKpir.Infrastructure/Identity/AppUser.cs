using Microsoft.AspNetCore.Identity;

namespace MojeKpir.Infrastructure.Identity;

/// <summary>Konto użytkownika (model ASP.NET Identity; dane globalne, bez tenanta).</summary>
public sealed class AppUser : IdentityUser<Guid>
{
    /// <summary>Administrator instancji (bootstrap przez <c>Identity:BootstrapAdminEmail</c>).</summary>
    public bool IsInstanceAdmin { get; set; }
}
