namespace MojeKpir.Infrastructure.Messaging.Outbox;

public sealed class OutboxOptions
{
    public const string Section = "Outbox";

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);

    public int BatchSize { get; set; } = 50;

    public int MaxAttempts { get; set; } = 8;

    public TimeSpan BackoffBase { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan BackoffMax { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>Ile dni trzymać przetworzone zdarzenia (0 = nie usuwać).</summary>
    public int RetencjaDni { get; set; } = 30;

    /// <summary>Kiedy usuwać stare zdarzenia (cron Quartz).</summary>
    public string RetencjaCron { get; set; } = "0 40 2 * * ?";

    /// <summary>Ile zdarzeń usuwa jedna instrukcja.</summary>
    public int RetencjaPorcja { get; set; } = 5000;

    /// <summary>Co ile mierzyć długość i wiek kolejki.</summary>
    public TimeSpan PomiarKolejki { get; set; } = TimeSpan.FromSeconds(30);
}
