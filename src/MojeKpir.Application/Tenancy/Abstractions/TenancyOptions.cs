namespace MojeKpir.Application.Tenancy.Abstractions;

public sealed class TenancyOptions
{
    public const string Section = "Tenancy";

    /// <summary>Limit liczby firm na konto.</summary>
    public int MaxFirmsPerUser { get; set; } = 10;

    public TimeSpan InvitationLifetime { get; set; } = TimeSpan.FromDays(7);
}
