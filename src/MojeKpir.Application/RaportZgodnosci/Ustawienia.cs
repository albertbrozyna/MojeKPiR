namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>Ustawienia raportu zgodności (sekcja <c>RaportZgodnosci</c>); wszystkie progi można zmienić konfiguracją.</summary>
public sealed class RaportZgodnosciOptions
{
    public const string Section = "RaportZgodnosci";

    /// <summary>Najdłuższy okres raportu w latach (ochrona przed pakietem „całej historii”).</summary>
    public int MaksLatOkresu { get; set; } = 5;

    /// <summary>Maksymalny rozmiar nieskompresowanej zawartości pakietu (bajty); przekroczenie kończy zadanie błędem.</summary>
    public long MaksRozmiarBajtow { get; set; } = 128L * 1024 * 1024;

    /// <summary>Maksymalna liczba aktywnych (oczekujących i w toku) zleceń jednej firmy.</summary>
    public int MaksAktywnychZlecen { get; set; } = 2;

    /// <summary>Po tylu godzinach gotowy pakiet wygasa i jest usuwany z bazy.</summary>
    public int WaznoscGodzin { get; set; } = 72;

    /// <summary>Ile zleceń kolejka przetwarza w jednym przebiegu na firmę.</summary>
    public int ZlecenNaPrzebieg { get; set; } = 1;

    /// <summary>Maksymalna liczba wierszy pojedynczego raportu w pakiecie (jak limit raportów).</summary>
    public int MaksWierszyRaportu { get; set; } = 100_000;

    /// <summary>Maksymalna liczba wpisów audytu w pakiecie (nadmiar jest odcinany i oznaczany ostrzeżeniem).</summary>
    public int MaksWpisowAudytu { get; set; } = 200_000;

    /// <summary>Wyrażenie cron joba kolejki (Quartz).</summary>
    public string KolejkaCron { get; set; } = "0/30 * * * * ?";
}
