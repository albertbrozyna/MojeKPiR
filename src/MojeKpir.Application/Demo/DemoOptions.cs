namespace MojeKpir.Application.Demo;

/// <summary>Konfiguracja trybu demo (sekcja <c>Demo</c>, ADR-054). Domyślnie wyłączony; produkcja wymaga jawnego <see cref="AllowInProduction"/>.</summary>
public sealed class DemoOptions
{
    public const string Section = "Demo";

    /// <summary>Tworzy dane demo przy starcie aplikacji (komenda <c>seed-demo</c> działa niezależnie od tej flagi).</summary>
    public bool Enabled { get; set; }

    /// <summary>Zezwala na dane demo w środowisku Production (domyślnie nie).</summary>
    public bool AllowInProduction { get; set; }

    /// <summary>Konto właściciela demo (adres fikcyjny, domena zarezerwowana).</summary>
    public string OwnerEmail { get; set; } = "wlasciciel@demo.mojekpir.example";

    /// <summary>Hasło konta demo; puste = losowe (drukowane jednorazowo przy tworzeniu). To jest hasło jednorazowe, nie sekret produkcyjny.</summary>
    public string? OwnerPassword { get; set; }

    public string TenantName { get; set; } = "[DEMO] Przykładowa Firma (dane fikcyjne)";

    /// <summary>Ziarno generatora (deterministyczne dane).</summary>
    public int Seed { get; set; } = 2026;
}

/// <summary>Środowisko uruchomienia (adapter nad <c>IHostEnvironment</c> w Api; Application nie zna hostingu).</summary>
public interface IDemoEnvironment
{
    bool IsProduction { get; }
}

/// <summary>Stan bazy istotny dla trybu demo (zapytania bez filtra tenanta — konta użytkowników są globalne).</summary>
public sealed record DemoInspection(int ForeignUsers, bool DemoUserExists, bool DemoMarked);

/// <summary>Port stanu demo: wykrycie danych rzeczywistych i znacznik „demo wgrane” (idempotencja).</summary>
public interface IDemoStateStore
{
    Task<DemoInspection> InspectAsync(string ownerEmail, CancellationToken cancellationToken);

    Task MarkSeededAsync(string ownerEmail, CancellationToken cancellationToken);
}
