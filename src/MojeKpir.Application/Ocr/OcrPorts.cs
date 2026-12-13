using MojeKpir.Domain.Ocr;

namespace MojeKpir.Application.Ocr;

/// <summary>
/// Silnik tekstu: obraz albo PDF → tekst z pozycjami. Adaptery: <c>pdf-tekst</c> (warstwa tekstowa PDF), <c>tesseract</c> (CLI, opcjonalny) i adaptery z pluginów
/// (klasa implementująca ten interfejs w assembly pluginu jest odkrywana skanowaniem). Treść wejściowa jest niezaufana; silnik nie może używać sieci.
/// </summary>
public interface IOcrEngine
{
    /// <summary>Stabilny kod (<c>pdf-tekst</c>, <c>tesseract</c>…), unikalny w rejestrze.</summary>
    string Kod { get; }

    /// <summary>Mniejsza wartość = wcześniej (najpierw tanie i dokładne: warstwa tekstowa PDF).</summary>
    int Priorytet { get; }

    /// <summary>Czy silnik jest skonfigurowany i gotowy (np. istnieje binarka); niedostępny jest pomijany.</summary>
    bool Dostepny { get; }

    bool Obsluguje(string typTresci);

    /// <summary>Rozpoznaje tekst; błąd pliku to <see cref="OcrException"/> z kodem <c>ocr.*</c> (np. brak warstwy tekstowej, za dużo stron, uszkodzony plik).</summary>
    /// <exception cref="OcrException">Błąd rozpoznawania wynikający z pliku.</exception>
    Task<TekstDokumentu> RozpoznajAsync(WejscieOcr wejscie, CancellationToken cancellationToken);
}

/// <summary>
/// Ekstraktor danych: tekst → pola szkicu z pewnością i źródłem. Wiele ekstraktorów działa razem (dla każdego pola wygrywa najwyższa pewność).
/// Wbudowany: reguły dla języka polskiego (<c>reguly-pl</c>); nowy ekstraktor (także oparty o model językowy) to nowa klasa.
/// </summary>
public interface IDocumentExtractor
{
    string Kod { get; }

    /// <summary>Remis pewności rozstrzyga mniejsza wartość.</summary>
    int Priorytet { get; }

    Task<IReadOnlyDictionary<string, PoleSzkicu>> WyodrebnijAsync(TekstDokumentu tekst, CancellationToken cancellationToken);
}

/// <summary>Rejestr silników (wszystkie <see cref="IOcrEngine"/> z rdzenia i pluginów; kody unikalne).</summary>
public sealed class RejestrSilnikowOcr
{
    private readonly IReadOnlyList<IOcrEngine> _silniki;

    public RejestrSilnikowOcr(IEnumerable<IOcrEngine> silniki)
    {
        ArgumentNullException.ThrowIfNull(silniki);
        _silniki = [.. silniki.OrderBy(s => s.Priorytet).ThenBy(s => s.Kod, StringComparer.Ordinal)];
        var duplikat = _silniki.GroupBy(s => s.Kod, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplikat is not null)
        {
            throw new InvalidOperationException($"Silnik OCR '{duplikat.Key}' jest zarejestrowany więcej niż raz.");
        }
    }

    public IReadOnlyList<IOcrEngine> Wszystkie => _silniki;

    /// <summary>Dostępne silniki obsługujące typ, w kolejności prób.</summary>
    public IReadOnlyList<IOcrEngine> Kandydaci(string typTresci) => [.. _silniki.Where(s => s.Dostepny && s.Obsluguje(typTresci))];
}

public sealed class RejestrEkstraktorowOcr
{
    public RejestrEkstraktorowOcr(IEnumerable<IDocumentExtractor> ekstraktory)
    {
        ArgumentNullException.ThrowIfNull(ekstraktory);
        Wszystkie = [.. ekstraktory.OrderBy(e => e.Priorytet).ThenBy(e => e.Kod, StringComparer.Ordinal)];
        var duplikat = Wszystkie.GroupBy(e => e.Kod, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1);
        if (duplikat is not null)
        {
            throw new InvalidOperationException($"Ekstraktor '{duplikat.Key}' jest zarejestrowany więcej niż raz.");
        }
    }

    public IReadOnlyList<IDocumentExtractor> Wszystkie { get; }
}

public interface IZadanieOcrRepository
{
    void Add(ZadanieOcr zadanie);

    /// <summary><c>null</c> także dla zadania obcego tenanta (filtr EF + RLS).</summary>
    Task<ZadanieOcr?> GetAsync(ZadanieOcrId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ZadanieOcr>> ListAsync(Guid? zalacznikId, StatusZadaniaOcr? status, int pominiecie, int limit, CancellationToken cancellationToken);

    /// <summary>Zadanie w toku, gotowe albo zaakceptowane dla tej wersji załącznika (zlecenie jest wtedy idempotentne).</summary>
    Task<ZadanieOcr?> FindActiveAsync(Guid zalacznikId, int numerWersji, CancellationToken cancellationToken);

    Task<int> CountOpenAsync(CancellationToken cancellationToken);

    /// <summary>Zadania po terminie retencji (do wyczyszczenia wyniku).</summary>
    Task<IReadOnlyList<ZadanieOcr>> ListExpiredAsync(DateTimeOffset teraz, int limit, CancellationToken cancellationToken);
}

/// <summary>Ustawienia modułu (sekcja <c>Ocr</c>). Wszystko przetwarza się lokalnie — brak ruchu wychodzącego.</summary>
public sealed class OcrOptions
{
    public const string Section = "Ocr";

    /// <summary>Wyłącznik modułu: <c>false</c> = nowe zlecenia są odrzucane (<c>ocr.wylaczony</c>).</summary>
    public bool Wlaczony { get; set; } = true;

    /// <summary>Maksymalny rozmiar pliku do odczytu (dodatkowo ogranicza go limit załączników).</summary>
    public long MaksRozmiarBajtow { get; set; } = 10L * 1024 * 1024;

    public int MaksStron { get; set; } = 20;

    /// <summary>Maksymalna liczba linii przekazywana ekstraktorom (reszta jest ucinana, szkic dostaje ostrzeżenie).</summary>
    public int MaksLinii { get; set; } = 5000;

    public int TimeoutSekundy { get; set; } = 60;

    /// <summary>Po ilu dniach usuwany jest wynik niezaakceptowanego zadania (zaakceptowany szkic zostaje).</summary>
    public int RetencjaDni { get; set; } = 30;

    public int MaksOtwartychZadan { get; set; } = 20;

    /// <summary>Język rozpoznawania (kod Tesseract, np. <c>pol</c>, <c>pol+eng</c>).</summary>
    public string Jezyk { get; set; } = "pol";

    /// <summary>Cron joba retencji (Quartz, UTC); domyślnie codziennie 03:20.</summary>
    public string RetencjaCron { get; set; } = "0 20 3 * * ?";

    public TesseractOptions Tesseract { get; set; } = new();
}

public sealed class TesseractOptions
{
    /// <summary>Ścieżka bezwzględna do binarki <c>tesseract</c>; pusta = silnik wyłączony.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>Katalog roboczy na pliki tymczasowe (tworzone w nim podkatalogi 0700, usuwane po użyciu); pusty = katalog systemowy.</summary>
    public string KatalogTymczasowy { get; set; } = string.Empty;

    public int TimeoutSekundy { get; set; } = 60;
}
