using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Jpk;

/// <summary>Ostrzeżenie generatora: kod tłumaczenia (<c>jpk.ostrzezenie.*</c>) i argumenty — plik jest poprawny, ale wymaga uwagi użytkownika.</summary>
public sealed record OstrzezenieJpk(string Kod, IReadOnlyDictionary<string, object?>? Argumenty = null);

/// <summary>Dane podatnika wymagane w nagłówku JPK, których nie ma w profilu firmy (osoba fizyczna prowadząca działalność).</summary>
public sealed record PodatnikJpk(string ImiePierwsze, string Nazwisko, DateOnly DataUrodzenia, string KodUrzedu, bool KasowyPit);

/// <summary>Zlecenie wygenerowania pliku JPK za okres (w obrębie jednego roku kalendarzowego); <paramref name="Czesc"/> — kod części pliku dla rodzin, które ją rozróżniają (JPK_V7).</summary>
public sealed record ZadanieJpk(DateOnly DataOd, DateOnly DataDo, byte CelZlozenia, PodatnikJpk Podatnik, decimal WynagrodzeniaWNaturze, string? Czesc = null);

/// <summary>Wynik generatora: treść XML przed walidacją schematem, sumy kontrolne i ostrzeżenia.</summary>
public sealed record WynikGeneracjiJpk(
    string KodSystemowy, string Tresc, int LiczbaWierszy, decimal SumaPrzychodow, IReadOnlyList<OstrzezenieJpk> Ostrzezenia);

/// <summary>
/// Generator pliku JPK jednego rodzaju (rejestr: nowa rodzina JPK = nowa klasa, bez edycji istniejących). Pierwszy konsument — JPK_PKPIR.
/// Generator nie zapisuje niczego i nie waliduje schematem — robi to wywołujący (<see cref="IJpkSchemaValidator"/>).
/// </summary>
public interface IJpkGenerator
{
    /// <summary>Rodzina JPK, np. <c>PKPIR</c>.</summary>
    string Rodzaj { get; }

    /// <summary>Kod schematu przekazywany do <see cref="IJpkSchemaValidator"/> (np. <c>PKPIR/3</c>).</summary>
    string KodSchematu { get; }

    Task<Result<WynikGeneracjiJpk>> GenerujAsync(ZadanieJpk zadanie, CancellationToken cancellationToken);
}

/// <summary>Błąd walidacji schematem XSD; <see cref="Wiersz"/> to liczba porządkowa wiersza księgi (K_1), gdy błąd dotyczy zapisu.</summary>
public sealed record BladSchematuJpk(int Linia, int Pozycja, int? Wiersz, string Komunikat);

/// <summary>Walidacja pliku względem oficjalnego schematu XSD (pliki w <c>schemas/jpk/</c>, wbudowane w aplikację).</summary>
public interface IJpkSchemaValidator
{
    bool Obsluguje(string kodSchematu);

    IReadOnlyList<BladSchematuJpk> Waliduj(string kodSchematu, string tresc);
}

/// <summary>
/// Skutek biznesowy zatwierdzenia/wysłania pliku w module źródłowym (dla PKPIR — blokada miesięcy księgi): sprawdzenie przed zatwierdzeniem
/// i wysłaniem oraz zablokowanie okresu po oznaczeniu wysłania, w tej samej transakcji.
/// </summary>
public interface IJpkBlokadaOkresu
{
    string Rodzaj { get; }

    Task<Result> SprawdzAsync(PlikJpk plik, CancellationToken cancellationToken);

    Task<Result> ZablokujAsync(PlikJpk plik, CancellationToken cancellationToken);
}

public interface IPlikJpkRepository
{
    void Add(PlikJpk plik);

    Task<PlikJpk?> GetAsync(PlikJpkId id, CancellationToken cancellationToken);

    /// <summary>Metadane plików rodzaju i roku, najnowsze pierwsze (projekcja bez treści pliku).</summary>
    Task<IReadOnlyList<PlikJpkDto>> ListAsync(string? rodzaj, int? rok, CancellationToken cancellationToken);

    /// <summary>Pliki niewysłane (wygenerowane lub zatwierdzone) tego samego rodzaju, okresu i celu — kandydaci do zastąpienia.</summary>
    Task<IReadOnlyList<PlikJpk>> NiewyslaneAsync(string rodzaj, DateOnly dataOd, DateOnly dataDo, byte cel, CancellationToken cancellationToken);

    /// <summary>Pliki wysłane tego rodzaju w roku (do kontroli złożenia i korekty).</summary>
    Task<IReadOnlyList<PlikJpk>> WyslaneAsync(string rodzaj, int rok, CancellationToken cancellationToken);
}
