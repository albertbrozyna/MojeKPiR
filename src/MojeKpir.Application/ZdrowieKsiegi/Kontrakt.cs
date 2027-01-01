using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Ryczalt;

namespace MojeKpir.Application.ZdrowieKsiegi;

public enum PoziomUstalenia
{
    /// <summary>Coś trzeba poprawić przed rozliczeniem okresu.</summary>
    Blad = 1,

    /// <summary>Warto sprawdzić — może być w porządku.</summary>
    Ostrzezenie = 2,
}

/// <summary>
/// Jedna znaleziona sprawa. <paramref name="Klucz"/> jest stały dla tej samej sprawy (rozpoznaje ją powiadomienie), <paramref name="Tekst"/> jest w języku użytkownika,
/// a <paramref name="Link"/> prowadzi do ekranu, na którym można ją załatwić.
/// </summary>
public sealed record Ustalenie(string Klucz, PoziomUstalenia Poziom, string Tekst, DateOnly? Data = null, string? Link = null);

/// <summary>Wynik kontroli. <paramref name="Uwaga"/> mówi, czego kontrola nie objęła; <paramref name="Sprawdzona"/> = <c>false</c> — nie dało się jej wykonać (np. brak danych reguł).</summary>
public sealed record WynikKontroli(IReadOnlyList<Ustalenie> Ustalenia, string? Uwaga = null, bool Sprawdzona = true)
{
    public static readonly WynikKontroli BezUwag = new([]);

    public static WynikKontroli Niesprawdzona(string powod) => new([], powod, false);
}

/// <summary>
/// Okres i osoba, dla której liczymy. <paramref name="UzytkownikId"/> — czyje prywatne terminy wolno pokazać (<c>null</c> — niczyje),
/// <paramref name="MaUprawnienie"/> — uprawnienia tej osoby.
/// </summary>
public sealed record KontekstKontroli(DateOnly Od, DateOnly Do, DateOnly Dzis, Guid? UzytkownikId, Func<string, bool> MaUprawnienie);

/// <summary>
/// Kontrola spójności ksiąg. Rejestr: nowa kontrola to nowa klasa (rdzeń albo plugin, wykrywana skanem) i teksty <c>zdrowie.kontrola.{kod}</c> oraz
/// <c>zdrowie.kontrola.{kod}.opis</c>. Kontrola tylko czyta — niczego nie zmienia i nie łączy się z siecią.
/// </summary>
public interface IKontrolaSpojnosci
{
    /// <summary>Stały kod: <c>[a-z0-9_]</c>.</summary>
    string Kod { get; }

    int Kolejnosc { get; }

    /// <summary>Uprawnienie do danych, które kontrola pokazuje. Bez niego kontrola jest pomijana i oznaczana jako niedostępna.</summary>
    string WymaganeUprawnienie { get; }

    Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken);
}

/// <summary>Kontrole w stałej kolejności; powtórzony albo niepoprawny kod to błąd konfiguracji.</summary>
public sealed class RejestrKontroli
{
    public RejestrKontroli(IEnumerable<IKontrolaSpojnosci> kontrole)
    {
        ArgumentNullException.ThrowIfNull(kontrole);
        Kontrole = [.. kontrole.OrderBy(k => k.Kolejnosc).ThenBy(k => k.Kod, StringComparer.Ordinal)];
        if (Kontrole.FirstOrDefault(k => k.Kod.Length is 0 or > 40 || !k.Kod.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_')) is { } zla)
        {
            throw new InvalidOperationException($"Niepoprawny kod kontroli spójności '{zla.Kod}'.");
        }

        if (Kontrole.GroupBy(k => k.Kod, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } dubel)
        {
            throw new InvalidOperationException($"Zduplikowany kod kontroli spójności '{dubel.Key}'.");
        }
    }

    public IReadOnlyList<IKontrolaSpojnosci> Kontrole { get; }
}

/// <summary>
/// Dokument zaksięgowany w KPiR automatycznie i jego zapis. <paramref name="Wpis"/> = <c>null</c> — zapis usunięto; <paramref name="Wystornowany"/> — odwraca go inny zapis.
/// </summary>
public sealed record KsiegowanieZDokumentu(Guid DokumentId, string Regula, DateOnly Data, WpisKpir? Wpis, bool Wystornowany);

/// <summary>To samo dla ewidencji przychodów ryczałtu. Zapis usunięty, zanim trafił do którejkolwiek z ksiąg, ma <paramref name="Wpis"/> = <c>null</c>.</summary>
public sealed record KsiegowanieWEwidencji(Guid DokumentId, string Regula, DateOnly Data, WpisEwidencji? Wpis, bool Wystornowany);

/// <summary>Odczyty potrzebne kontrolom, których nie dają repozytoria modułów.</summary>
public interface IZdrowieKsiegiOdczyt
{
    /// <summary>Numery dokumentów podanych typów z przedziału dat: faktur, dowodów wewnętrznych i pism (<paramref name="rodzajePism"/>); także anulowanych, bo numer zostaje zajęty.</summary>
    Task<IReadOnlyList<string>> NumeryAsync(
        IReadOnlyCollection<string> typyDokumentow, IReadOnlyCollection<string> rodzajePism, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken);

    /// <summary>Wystawione faktury i zatwierdzone zakupy z przedziału, których auto-księgowanie w ogóle nie rozpatrzyło, od najstarszych.</summary>
    Task<IReadOnlyList<Guid>> BezKsiegowaniaAsync(DateOnly od, DateOnly doDnia, CancellationToken cancellationToken);

    /// <summary>Automatyczne księgowania do KPiR z dniem zdarzenia w przedziale, od najstarszych (bez zapisów w ewidencji przychodów).</summary>
    Task<IReadOnlyList<KsiegowanieZDokumentu>> KsiegowaniaKpirAsync(DateOnly od, DateOnly doDnia, int limit, CancellationToken cancellationToken);

    /// <summary>Zapisy KPiR wpisane ręcznie z dniem zdarzenia w przedziale, bez storn i zapisów wystornowanych.</summary>
    Task<IReadOnlyList<WpisKpir>> ReczneWpisyKpirAsync(DateOnly od, DateOnly doDnia, CancellationToken cancellationToken);

    /// <summary>Automatyczne księgowania do ewidencji przychodów z dniem przychodu w przedziale, od najstarszych (bez zapisów w KPiR).</summary>
    Task<IReadOnlyList<KsiegowanieWEwidencji>> KsiegowaniaEwidencjiAsync(DateOnly od, DateOnly doDnia, int limit, CancellationToken cancellationToken);

    /// <summary>Zapisy ewidencji przychodów wpisane ręcznie z dniem przychodu w przedziale, bez storn i zapisów wystornowanych.</summary>
    Task<IReadOnlyList<WpisEwidencji>> ReczneWpisyEwidencjiAsync(DateOnly od, DateOnly doDnia, CancellationToken cancellationToken);
}
