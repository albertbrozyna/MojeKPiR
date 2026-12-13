using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana;

/// <summary>Typ pola encji w wymianie danych: steruje parsowaniem komórek importu i typem kolumny eksportu.</summary>
public enum ExchangeFieldType
{
    Text = 0,
    Number = 1,
    Bool = 2,
    Date = 3,
    Choice = 4,
}

/// <summary>
/// Pole encji dostępne w wymianie danych (kolumna). <see cref="Aliases"/> to ogólne nazwy nagłówków używane do automatycznej propozycji mapowania
/// (porównanie bez wielkości liter i znaków diakrytycznych) — nie odwołują się do żadnego konkretnego programu.
/// </summary>
public sealed record ExchangeField(
    string Key, string Label, ExchangeFieldType Type, bool Required = false, bool IsIdentity = false, IReadOnlyList<string>? Aliases = null,
    IReadOnlyList<string>? Options = null, bool Custom = false, string? Hint = null);

/// <summary>Dane tabelaryczne odczytane z pliku: nagłówki (puste, gdy brak nagłówka) i wiersze komórek tekstowych (<c>null</c> = pusta komórka).</summary>
public sealed record TabularData(IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string?>> Rows, int ColumnCount)
{
    /// <summary>Plik przekroczył limit wierszy (dane są obcięte) — import takiego pliku jest odrzucany.</summary>
    public bool Truncated { get; init; }

    /// <summary>Kod encji zadeklarowany w pliku (JSON z własnym schematem); <c>null</c>, gdy format go nie niesie.</summary>
    public string? EntityCode { get; init; }
}

/// <summary>Dane do zapisu do pliku: kolumny + wiersze z wartościami typowanymi (<c>string</c>, <c>decimal</c>, <c>int</c>, <c>bool</c>, <see cref="DateOnly"/>, <c>null</c>).</summary>
public sealed record ExchangeExportData(string EntityCode, string Title, IReadOnlyList<ExchangeField> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, DateTimeOffset GeneratedAt, bool Truncated = false);

/// <summary>
/// Format wymiany danych (CSV, JSON, XLSX…). Nowy format = nowa klasa w dowolnym assembly modułu/pluginu (wykrywana skanem — ADR-061); dane wejściowe
/// pochodzą z zewnątrz, więc implementacja musi stosować limity (<see cref="WymianaOptions"/>) i nie ufać treści pliku.
/// </summary>
public interface IDataExchangeFormat
{
    /// <summary>Stabilny kod (<c>^[a-z0-9][a-z0-9._-]{0,39}$</c>), część kontraktu API; unikalny.</summary>
    string Code { get; }

    string Name { get; }

    string ContentType { get; }

    string FileExtension { get; }

    bool CanRead { get; }

    bool CanWrite { get; }

    /// <summary>Format niesie wartości w postaci niezależnej od ustawień regionalnych (ISO daty, kropka dziesiętna) — opcje profilu <c>FormatDaty</c>/<c>SeparatorDziesietny</c> są wtedy ignorowane.</summary>
    bool InvariantValues { get; }

    /// <summary>Czy plik wygląda na ten format (po rozszerzeniu i/lub sygnaturze) — do autodetekcji przy wgraniu.</summary>
    bool Recognizes(string? fileName, ReadOnlySpan<byte> content);

    Result<TabularData> Read(byte[] content, OpcjeFormatu options, WymianaLimits limits);

    Result Write(ExchangeExportData data, Stream destination);
}

/// <summary>Limity przetwarzania pliku z zewnątrz przekazywane formatom (z <see cref="WymianaOptions"/>).</summary>
public sealed record WymianaLimits(int MaxRows, int MaxColumns, int MaxCellLength, long MaxUncompressedBytes, int MaxZipEntries, int MaxCompressionRatio);

public enum ExchangeImportMode
{
    /// <summary>Rekord istniejący (wg tożsamości) jest pomijany.</summary>
    Skip = 0,

    /// <summary>Rekord istniejący jest aktualizowany wartościami niepustych komórek.</summary>
    Update = 1,
}

public enum ExchangeRowAction
{
    Create = 0,
    Update = 1,

    /// <summary>Pominięty: duplikat istniejącego rekordu (tryb <c>pomin</c>) albo duplikat w pliku.</summary>
    Skip = 2,
    Error = 3,
}

public sealed record ExchangeIssue(string? Field, string Code, string Message);

/// <summary>Wynik sprawdzenia wiersza bez zapisu (dry-run): akcja, tożsamość (do wykrywania duplikatów w pliku) i problemy.</summary>
public sealed record ExchangeRowCheck(ExchangeRowAction Action, string? IdentityKey, IReadOnlyList<ExchangeIssue> Issues, string? Note = null)
{
    public static ExchangeRowCheck Invalid(IEnumerable<ExchangeIssue> issues) => new(ExchangeRowAction.Error, null, [.. issues]);
}

/// <summary>Kryteria eksportu: wartości filtrów encji (nazwa → tekst) i klucze kolumn (puste = wszystkie), z limitem wierszy.</summary>
public sealed record ExchangeExportRequest(IReadOnlyDictionary<string, string?> Filters, IReadOnlyList<string>? Columns, int MaxRows);

/// <summary>
/// Encja z obsługą wymiany danych (jeden plik na encję — ADR-061). Zapis idzie wyłącznie przez reguły domeny encji (te same walidacje co API) w bieżącej
/// transakcji (jednostka pracy komendy importu), więc import jest atomowy, audytowany i izolowany per tenant (filtry EF + RLS).
/// </summary>
public interface IExchangeEntity
{
    /// <summary>Stabilny kod (<c>^[a-z0-9][a-z0-9._-]{0,39}$</c>), część kontraktu API; unikalny.</summary>
    string Code { get; }

    string Name { get; }

    /// <summary>Uprawnienie do eksportu (odczytu) encji.</summary>
    string ReadPermission { get; }

    /// <summary>Uprawnienie do importu (zapisu) encji.</summary>
    string WritePermission { get; }

    /// <summary>Pola encji, w tym pola własne tenanta (<c>pw.klucz</c>).</summary>
    Task<IReadOnlyList<ExchangeField>> FieldsAsync(CancellationToken cancellationToken);

    /// <summary>Filtry eksportu (nazwa, etykieta) obsługiwane przez <see cref="ExportAsync"/>.</summary>
    IReadOnlyList<ExchangeFilter> Filters { get; }

    /// <summary>Sprawdza wiersz bez zapisu: parsowanie, reguły domeny, duplikat względem bazy.</summary>
    Task<ExchangeRowCheck> CheckAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken);

    /// <summary>Zapisuje wiersz (tworzy albo aktualizuje wg <see cref="ExchangeRowContext.Mode"/>); wywoływane po pozytywnym <see cref="CheckAsync"/>.</summary>
    Task<Result<ExchangeRowAction>> ApplyAsync(IReadOnlyDictionary<string, string?> values, ExchangeRowContext context, CancellationToken cancellationToken);

    Task<Result<ExchangeExportData>> ExportAsync(ExchangeExportRequest request, CancellationToken cancellationToken);
}

public sealed record ExchangeFilter(string Name, string Label, ExchangeFieldType Type, IReadOnlyList<string>? Options = null);

/// <summary>Kontekst wiersza: tryb importu oraz opcje interpretacji liczb/dat (z profilu).</summary>
public sealed record ExchangeRowContext(ExchangeImportMode Mode, OpcjeFormatu Options);

/// <summary>Opcje wymiany danych (sekcja <c>Wymiana</c>); limity chronią przed DoS (plik pochodzi z zewnątrz).</summary>
public sealed class WymianaOptions
{
    public const string Section = "Wymiana";

    /// <summary>Maksymalny rozmiar wgrywanego pliku w bajtach (domyślnie 10 MiB).</summary>
    public long MaksRozmiarBajtow { get; set; } = 10L * 1024 * 1024;

    public int MaksWierszy { get; set; } = 20_000;

    public int MaksKolumn { get; set; } = 200;

    public int MaksDlugoscKomorki { get; set; } = 10_000;

    /// <summary>XLSX: łączny rozmiar po rozpakowaniu (ochrona przed zip bombą).</summary>
    public long MaksRozmiarPoRozpakowaniuBajtow { get; set; } = 50L * 1024 * 1024;

    public int MaksWpisowZip { get; set; } = 100;

    /// <summary>XLSX: maksymalny stosunek rozmiaru po rozpakowaniu do spakowanego dla pojedynczego wpisu.</summary>
    public int MaksStosunekKompresji { get; set; } = 200;

    public int MaksProfili { get; set; } = 50;

    /// <summary>Liczba błędów w raporcie podglądu (nadmiar jest liczony, ale nie wypisywany).</summary>
    public int MaksBledowWRaporcie { get; set; } = 200;

    public int WierszyPodgladu { get; set; } = 20;

    /// <summary>Eksport synchroniczny (HTTP) do tej liczby wierszy; więcej — zlecenie asynchroniczne.</summary>
    public int MaksWierszyEksportuSynchronicznego { get; set; } = 5_000;

    public int MaksWierszyEksportu { get; set; } = 200_000;

    /// <summary>Maksymalny rozmiar pliku wyniku zadania eksportu (bajty).</summary>
    public long MaksRozmiarEksportuBajtow { get; set; } = 50L * 1024 * 1024;

    public int WaznoscEksportuGodzin { get; set; } = 24;

    public int MaksAktywnychZadan { get; set; } = 5;

    /// <summary>Wyrażenie cron (Quartz) kolejki zadań eksportu; domyślnie co 20 s.</summary>
    public string KolejkaCron { get; set; } = "0/20 * * * * ?";

    public WymianaLimits Limity => new(MaksWierszy, MaksKolumn, MaksDlugoscKomorki, MaksRozmiarPoRozpakowaniuBajtow, MaksWpisowZip, MaksStosunekKompresji);
}
