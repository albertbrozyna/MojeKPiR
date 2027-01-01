using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Pulpit;

public static class RodzajeKart
{
    /// <summary>Lista pozycji podana w treści karty.</summary>
    public const string Lista = "lista";

    /// <summary>Skróty do modułów: ekran rysuje je z menu użytkownika, więc karta nie ma własnej treści.</summary>
    public const string Moduly = "moduly";
}

public sealed record KontekstPulpitu(DateOnly Dzis, Guid? UzytkownikId, Func<string, bool> MaUprawnienie);

/// <summary>Wiersz karty. <paramref name="Pilne"/> — termin minął; <paramref name="Link"/> — ścieżka ekranu w programie.</summary>
public sealed record PozycjaKarty(string Tekst, DateOnly? Data = null, decimal? Kwota = null, string Waluta = Faktura.WalutaKrajowa, string? Link = null, bool Pilne = false);

/// <summary><paramref name="Podsumowanie"/> — jedno zdanie nad listą; <paramref name="Link"/> — pełna lista.</summary>
public sealed record TrescKarty(IReadOnlyList<PozycjaKarty> Pozycje, string? Podsumowanie = null, string? Link = null);

/// <summary>
/// Karta pulpitu (ADR-119). Jedna klasa = jedna karta, wykrywana skanem rdzenia i pluginów; teksty: <c>pulpit.karta.{kod}</c>, <c>.pusto</c> i <c>.link</c>.
/// Tylko odczyt i tylko to, co szybko się liczy: karty powstają przy każdym wejściu na pulpit.
/// </summary>
public interface IKartaPulpitu
{
    /// <summary>Stabilny kod: małe litery, cyfry i <c>_</c>. Zapisują go układy pulpitu.</summary>
    string Kod { get; }

    /// <summary>Miejsce na domyślnym pulpicie.</summary>
    int Kolejnosc { get; }

    /// <summary>Uprawnienie do danych karty; <c>null</c> — karta dla każdego. Bez uprawnienia karty nie ma ani na pulpicie, ani w edytorze układu.</summary>
    string? WymaganeUprawnienie { get; }

    string Rodzaj => RodzajeKart.Lista;

    /// <summary><c>null</c> — karta nie dotyczy tej firmy (np. księga przy ryczałcie).</summary>
    Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken);
}

/// <summary>Karty w domyślnej kolejności; zły albo powtórzony kod to błąd konfiguracji.</summary>
public sealed class RejestrKartPulpitu
{
    public RejestrKartPulpitu(IEnumerable<IKartaPulpitu> karty)
    {
        ArgumentNullException.ThrowIfNull(karty);
        Karty = [.. karty.OrderBy(k => k.Kolejnosc).ThenBy(k => k.Kod, StringComparer.Ordinal)];
        if (Karty.FirstOrDefault(k => k.Kod.Length is 0 or > 40 || !k.Kod.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_')) is { } zla)
        {
            throw new InvalidOperationException($"Niepoprawny kod karty pulpitu '{zla.Kod}'.");
        }

        if (Karty.GroupBy(k => k.Kod, StringComparer.Ordinal).FirstOrDefault(g => g.Count() > 1) is { } dubel)
        {
            throw new InvalidOperationException($"Zduplikowany kod karty pulpitu '{dubel.Key}'.");
        }
    }

    public IReadOnlyList<IKartaPulpitu> Karty { get; }

    public IEnumerable<IKartaPulpitu> Dla(Func<string, bool> maUprawnienie) => Karty.Where(k => k.WymaganeUprawnienie is null || maUprawnienie(k.WymaganeUprawnienie));
}
