namespace MojeKpir.Application.Tenancy.Abstractions;

public sealed class TenancyOptions
{
    public const string Section = "Tenancy";

    /// <summary>Limit liczby firm na konto.</summary>
    public int MaxFirmsPerUser { get; set; } = 10;

    /// <summary>Maksymalny okres ważności klucza API (klucze zawsze wygasają).</summary>
    public TimeSpan ApiKeyMaxLifetime { get; set; } = TimeSpan.FromDays(365);

    public TimeSpan InvitationLifetime { get; set; } = TimeSpan.FromDays(7);
}
