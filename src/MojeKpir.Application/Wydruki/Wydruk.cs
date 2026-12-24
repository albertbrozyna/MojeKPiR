namespace MojeKpir.Application.Wydruki;

/// <summary>
/// Neutralny opis wydruku (ADR-028): treść i układ bez śladu biblioteki PDF. Wszystkie teksty są już przetłumaczone i sformatowane;
/// podmiana biblioteki = nowy <see cref="IPdfRenderer"/>, nowy wydruk = nowa kompozycja bloków.
/// Data w metadanych pliku pochodzi z dokumentu, nie z zegara (ten sam dokument — ten sam plik); paginacja to szablon z <c>{0}</c> (strona) i <c>{1}</c> (liczba stron).
/// </summary>
public sealed record Wydruk(
    string Tytul, string Jezyk, string Kolor, DateTimeOffset Data, IReadOnlyList<BlokWydruku> Bloki, string? Stopka, string Paginacja, bool Poziomo = false)
{
    public const string KolorDomyslny = "#1F3A5F";
}

/// <summary>Element wydruku; renderowany z góry na dół w kolejności listy.</summary>
public abstract record BlokWydruku;

/// <summary>Nagłówek dokumentu: tytuł, dopisek (np. „DUPLIKAT”) i opcjonalne logo (JPEG albo PNG).</summary>
public sealed record BlokNaglowka(string Tytul, string? Dopisek, byte[]? Logo) : BlokWydruku;

/// <summary>Kolumny tekstu obok siebie (np. sprzedawca i nabywca).</summary>
public sealed record BlokKolumn(IReadOnlyList<KolumnaTekstu> Kolumny) : BlokWydruku;

public sealed record KolumnaTekstu(string Tytul, IReadOnlyList<string> Linie);

/// <summary>Pary etykieta — wartość.</summary>
public sealed record BlokPol(IReadOnlyList<PoleWydruku> Pola) : BlokWydruku;

public sealed record PoleWydruku(string Etykieta, string Wartosc, bool Wyroznione = false);

public sealed record BlokTekstu(string? Tytul, string Tekst, bool Wyrozniony = false) : BlokWydruku;

/// <summary>Tabela z nagłówkiem powtarzanym na kolejnych stronach; <see cref="Suma"/> — wyróżniony ostatni wiersz.</summary>
public sealed record BlokTabeli(
    string? Tytul, IReadOnlyList<KolumnaWydruku> Kolumny, IReadOnlyList<IReadOnlyList<string>> Wiersze, IReadOnlyList<string>? Suma = null) : BlokWydruku;

/// <summary>Kod QR (obraz PNG) z podpisem pod kodem i objaśnieniami obok.</summary>
public sealed record BlokKoduQr(string Tytul, byte[] Png, string Podpis, IReadOnlyList<PoleWydruku> Pola, string? Uwaga = null) : BlokWydruku;

/// <summary>Kolumna tabeli; <see cref="Waga"/> — względna szerokość.</summary>
public sealed record KolumnaWydruku(string Naglowek, float Waga = 1f, bool DoPrawej = false);

/// <summary>Port renderowania PDF. Adapter leży w Infrastructure i jako jedyny zna bibliotekę (test architektury).</summary>
public interface IPdfRenderer
{
    void Renderuj(Wydruk wydruk, Stream cel);

    /// <summary>Czy plik graficzny da się osadzić w wydruku (sprawdzane przy wyborze logo, a nie dopiero przy fakturze).</summary>
    bool ObrazPoprawny(byte[] obraz);
}

public static class PdfRendererExtensions
{
    public static byte[] Renderuj(this IPdfRenderer renderer, Wydruk wydruk)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        using var bufor = new MemoryStream();
        renderer.Renderuj(wydruk, bufor);
        return bufor.ToArray();
    }
}
