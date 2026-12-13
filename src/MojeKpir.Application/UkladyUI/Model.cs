using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.UkladyUI;

/// <summary>Zakładka formularza (ADR-062); <c>Id</c> to stabilny klucz <c>[a-z0-9_-]{1,32}</c>, etykieta to czysty tekst (bez HTML).</summary>
public sealed record UkladZakladka(string Id, string Etykieta, int Kolejnosc = 0);

/// <summary>Sekcja formularza: siatka o <see cref="Kolumny"/> kolumnach (1–12), opcjonalnie w zakładce.</summary>
public sealed record UkladSekcja(string Id, string? Etykieta = null, string? Zakladka = null, int Kolejnosc = 0, int Kolumny = 12, bool Zwinieta = false);

/// <summary>
/// Umiejscowienie i wygląd pola formularza. <c>Wiersz</c>/<c>Kolumna</c> (od 1) i <c>Szerokosc</c> (rozpiętość 1–12 kolumn) opisują miejsce w siatce sekcji;
/// <c>Wyrownanie</c> = left|center|right (wyrównanie wartości), <c>Polozenie</c> = top|left|right|bottom (położenie etykiety względem pola).
/// Układ jest wyłącznie prezentacją: <c>TylkoDoOdczytu=true</c> może tylko zaostrzyć edytowalność, nigdy jej nie nadaje.
/// </summary>
public sealed record UkladPole(
    string Klucz,
    bool Widoczne = true,
    string? Etykieta = null,
    int Kolejnosc = 0,
    string? Sekcja = null,
    int? Wiersz = null,
    int? Kolumna = null,
    int? Szerokosc = null,
    string? Wyrownanie = null,
    string? Polozenie = null,
    bool? TylkoDoOdczytu = null,
    string? Podpowiedz = null);

/// <summary>Kolumna listy: widoczność, kolejność, szerokość w px (40–800) i wyrównanie.</summary>
public sealed record UkladKolumna(string Klucz, bool Widoczna = true, string? Etykieta = null, int Kolejnosc = 0, int? Szerokosc = null, string? Wyrownanie = null);

public sealed record UkladSortowanie(string Klucz, string Kierunek = "asc");

/// <summary>
/// Treść układu (JSON w bazie; parsowanie przez <see cref="IUkladSerializer"/> w Infrastructure/Api — Application nie używa System.Text.Json).
/// Formularz używa <see cref="Zakladki"/>/<see cref="Sekcje"/>/<see cref="Pola"/>, lista — <see cref="Kolumny"/>/<see cref="Sortowanie"/>.
/// </summary>
public sealed record UkladModel
{
    private readonly IReadOnlyList<UkladZakladka>? _zakladki;
    private readonly IReadOnlyList<UkladSekcja>? _sekcje;
    private readonly IReadOnlyList<UkladPole>? _pola;
    private readonly IReadOnlyList<UkladKolumna>? _kolumny;

    public int WersjaSchematu { get; init; } = Domain.UkladyUI.ReguliUkladow.AktualnaWersjaSchematu;

    public IReadOnlyList<UkladZakladka> Zakladki
    {
        get => _zakladki ?? [];
        init => _zakladki = value;
    }

    public IReadOnlyList<UkladSekcja> Sekcje
    {
        get => _sekcje ?? [];
        init => _sekcje = value;
    }

    public IReadOnlyList<UkladPole> Pola
    {
        get => _pola ?? [];
        init => _pola = value;
    }

    public IReadOnlyList<UkladKolumna> Kolumny
    {
        get => _kolumny ?? [];
        init => _kolumny = value;
    }

    public UkladSortowanie? Sortowanie { get; init; }
}

/// <summary>Port serializacji treści układu (implementacja z System.Text.Json w Infrastructure).</summary>
public interface IUkladSerializer
{
    string Serialize(UkladModel model);

    /// <summary>Zwraca <c>null</c> dla niepoprawnego JSON-a (np. uszkodzony zapis); nigdy nie rzuca dla danych użytkownika.</summary>
    UkladModel? Deserialize(string json);
}

/// <summary>Układ w odpowiedzi metadanych/rozwiązania: model oczyszczony względem bieżącego katalogu pól i źródło (użytkownik|firma).</summary>
public sealed record UkladZastosowanyDto(Guid? Id, string Zrodlo, int? Wersja, string? Nazwa, UkladModel Uklad);

/// <summary>Pole/kolumna znana zasobowi (katalog dla edytora i walidacji).</summary>
public sealed record UkladPoleKatalogDto(string Klucz, string Etykieta, string Typ, bool Wymagane, bool MoznaUkryc, bool Sortowalne, bool Wlasne);

public sealed record UkladZasobDto(string Klucz, string Rodzaj, string Nazwa, string WymaganeUprawnienie);

public sealed record UkladRozwiazanyDto(string Zasob, string Rodzaj, UkladZastosowanyDto? Uklad, IReadOnlyList<UkladPoleKatalogDto> Pola);

public sealed record UkladDto(Guid Id, string Zasob, string Zakres, string Nazwa, bool Aktywny, int Wersja, int WersjaSchematu, UkladModel Uklad, DateTimeOffset UtworzonoO, DateTimeOffset ZmienionoO)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "uklad-interfejsu";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed record UkladWersjaDto(int Numer, string Nazwa, Guid? Autor, string Powod, DateTimeOffset UtworzonoO, UkladModel Uklad);

/// <summary>Wynik parsowania zapisanego JSON-a do wspólnych typów odpowiedzi (uszkodzone dane → pusty układ, nigdy wyjątek).</summary>
internal static class UkladJson
{
    public static UkladModel Parse(IUkladSerializer serializer, string json) => serializer.Deserialize(json) ?? new UkladModel();

    public static Result<string> ToJson(IUkladSerializer serializer, UkladModel model)
    {
        var json = serializer.Serialize(model);
        return json.Length > Domain.UkladyUI.ReguliUkladow.MaksRozmiarJson
            ? Error.Validation("uklady.rozmiar", $"Treść układu: do {Domain.UkladyUI.ReguliUkladow.MaksRozmiarJson / 1024} KB.")
            : json;
    }
}
