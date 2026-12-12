namespace MojeKpir.Application.KursyWalut;

/// <summary>Ustawienia kursów walut (sekcja <c>KursyWalut</c>). NBP Web API jest publiczne — bez klucza API.</summary>
public sealed class KursyWalutOptions
{
    public const string Section = "KursyWalut";

    /// <summary>Adres bazowy API kursów NBP (z końcowym ukośnikiem).</summary>
    public string BaseUrl { get; set; } = "https://api.nbp.pl/api/exchangerates/";

    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>Liczba ponowień (poza pierwszą próbą) przy błędzie sieci, timeoucie, 5xx, 408 i 429.</summary>
    public int MaksPonowien { get; set; } = 2;

    public int OpoznieniePonowieniaMs { get; set; } = 300;

    /// <summary>Kolejne nieudane żądania (po wyczerpaniu ponowień), po których bezpiecznik otwiera obwód.</summary>
    public int BezpiecznikProgBledow { get; set; } = 5;

    public int BezpiecznikPrzerwaSekundy { get; set; } = 60;

    /// <summary>Szerokość okna (dni wstecz od dnia zapytania) przeszukiwanego pod kątem ostatniej publikacji; musi pokrywać najdłuższą przerwę (święta; tabela B jest tygodniowa).</summary>
    public int OknoWsteczDni { get; set; } = 14;

    /// <summary>Najstarsza data obsługiwana przez NBP Web API (początek archiwum kursów).</summary>
    public DateOnly NajwczesniejszaData { get; set; } = new(2002, 1, 2);

    /// <summary>Waluty tabeli A pobierane z wyprzedzeniem przez job (puste = brak prefetchu).</summary>
    public List<string> PrefetchWalutyA { get; set; } = ["EUR", "USD", "GBP", "CHF", "CZK"];

    public List<string> PrefetchWalutyB { get; set; } = [];

    public int PrefetchDniWstecz { get; set; } = 14;

    /// <summary>Cron joba prefetchu (Quartz, czas serwera/UTC): dni robocze po publikacji tabeli A (ok. 12:00 czasu polskiego).</summary>
    public string PrefetchCron { get; set; } = "0 30 12 ? * MON-FRI";
}
