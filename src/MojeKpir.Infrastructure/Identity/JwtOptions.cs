namespace MojeKpir.Infrastructure.Identity;

/// <summary>Opcje JWT (sekcja <c>Identity:Jwt</c>).</summary>
public sealed class JwtOptions
{
    public const string Section = "Identity:Jwt";

    public string Issuer { get; set; } = "mojekpir";

    public string Audience { get; set; } = "mojekpir-api";

    /// <summary>Co ile nowy klucz podpisu; poprzednie klucze pozostają do weryfikacji przez dwa okresy rotacji.</summary>
    public TimeSpan KeyRotationInterval { get; set; } = TimeSpan.FromDays(30);

    public TimeSpan ClockSkew { get; set; } = TimeSpan.FromSeconds(30);
}
