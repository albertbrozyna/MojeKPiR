using MojeKpir.Application.Security;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Slowniki;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.Slowniki;

/// <summary>Pozycja słownika w odpowiedzi API: tekst domyślny, tłumaczenia i etykieta w języku żądania.</summary>
public sealed record PozycjaSlownikaDto(
    string Kod, string Etykieta, IReadOnlyDictionary<string, string> EtykietaTlumaczenia, string EtykietaWyswietlana, int Kolejnosc, bool Aktywna, string? Kolor, string? Wartosc);

/// <summary>
/// Słownik w odpowiedzi API. <see cref="Wbudowany"/> = słownik z kodu/pluginu (<see cref="ISlownikZrodlo"/>), tylko do odczytu i bez <see cref="Id"/>.
/// </summary>
public sealed record SlownikDto(
    Guid? Id, string Kod, string Nazwa, IReadOnlyDictionary<string, string> NazwaTlumaczenia, string NazwaWyswietlana, string? Opis, bool Aktywny, bool Wbudowany,
    DateTimeOffset? UtworzonoO, int LiczbaPozycji, IReadOnlyList<PozycjaSlownikaDto> Pozycje) : IAuditSubject
{
    string IAuditSubject.ResourceType => SlownikiSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id?.ToString() ?? Kod;
}

/// <summary>Aktywna (lub każda) pozycja słownika w języku żądania — do list wyboru w SPA i innych modułach.</summary>
public sealed record PozycjaSlownikaWidokDto(string Kod, string Etykieta, int Kolejnosc, bool Aktywna, string? Kolor, string? Wartosc);

public interface ISlownikWlasnyRepository
{
    void Add(SlownikWlasny slownik);

    Task<SlownikWlasny?> GetAsync(SlownikWlasnyId id, CancellationToken cancellationToken);

    Task<SlownikWlasny?> FindByKodAsync(string kod, CancellationToken cancellationToken);

    Task<int> CountAsync(CancellationToken cancellationToken);

    /// <summary>Słowniki bieżącego tenanta (filtr frazy po kodzie i nazwie, opcjonalnie tylko aktywne/nieaktywne), posortowane po kodzie.</summary>
    Task<IReadOnlyList<SlownikWlasny>> ListAsync(string? fraza, bool? aktywne, CancellationToken cancellationToken);
}

/// <summary>Pozycja słownika wbudowanego. <paramref name="Etykieta"/>: klucz tłumaczenia (katalog modułu/pluginu), JSON <c>{"pl":"…","en":"…"}</c> albo zwykły tekst.</summary>
public sealed record PozycjaSlownikaWbudowanego(string Kod, string Etykieta, string? Kolor = null, string? Wartosc = null);

/// <summary>Słownik dostarczany z kodu (moduł rdzenia lub plugin). <paramref name="Nazwa"/> jak etykieta pozycji (klucz/JSON/tekst).</summary>
public sealed record SlownikWbudowany(string Kod, string Nazwa, IReadOnlyList<PozycjaSlownikaWbudowanego> Pozycje, string? Opis = null);

/// <summary>
/// Źródło słowników wbudowanych (punkt rozszerzeń, ADR-068): nowa klasa w module lub pluginie, wykrywana skanem assembly — bez edycji rdzenia.
/// Słowniki wbudowane są tylko do odczytu; ich kody są zarezerwowane (firma nie utworzy słownika o tym samym kodzie).
/// </summary>
public interface ISlownikZrodlo
{
    IEnumerable<SlownikWbudowany> Slowniki { get; }
}

public static class SlownikiSupport
{
    public const string TypZasobu = "slownik";
    public static readonly Error NieIstnieje = Error.NotFound("slownik.nie_istnieje", "Słownik nie istnieje.");
    public static readonly Error KodZajety = Error.Conflict("slownik.kod_zajety", "Słownik o tym kodzie już istnieje (w firmie albo jako słownik wbudowany).");
    public static readonly Error Limit = Error.BusinessRule("slownik.limit", "Osiągnięto limit liczby słowników w firmie.");
    public const int MaksymalnaLiczbaSlownikow = 200;

    public static IReadOnlyDictionary<string, string> Tlumaczenia(LocalizedText text) =>
        text.Values.Where(p => p.Key != LocalizedText.NeutralKey).OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);

    public static string Domyslny(LocalizedText text) => text.Values.TryGetValue(LocalizedText.NeutralKey, out var v) ? v : text.Values.Values.FirstOrDefault() ?? string.Empty;

    public static SlownikDto Z(SlownikWlasny s, ITranslator translator)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(translator);
        var pozycje = s.Pozycje.Select(p => new PozycjaSlownikaDto(
            p.Kod, Domyslny(p.Etykieta), Tlumaczenia(p.Etykieta), translator.Label(p.Etykieta, p.Kod), p.Kolejnosc, p.Aktywna, p.Kolor, p.Wartosc)).ToList();
        return new SlownikDto(
            s.Id.Value, s.Kod, Domyslny(s.Nazwa), Tlumaczenia(s.Nazwa), translator.Label(s.Nazwa, s.Kod), s.Opis, s.Aktywny, false, s.UtworzonoO, pozycje.Count, pozycje);
    }

    public static SlownikDto Z(SlownikWbudowany s, ITranslator translator)
    {
        ArgumentNullException.ThrowIfNull(s);
        ArgumentNullException.ThrowIfNull(translator);
        var pozycje = s.Pozycje.Select((p, i) => new PozycjaSlownikaDto(
            p.Kod, p.Etykieta, new Dictionary<string, string>(), translator.Label(p.Etykieta), (i + 1) * SlownikWlasny.KrokKolejnosci, true, p.Kolor, p.Wartosc)).ToList();
        return new SlownikDto(null, s.Kod, s.Nazwa, new Dictionary<string, string>(), translator.Label(s.Nazwa), s.Opis, true, true, null, pozycje.Count, pozycje);
    }
}

/// <summary>
/// Rejestr słowników: słowniki firmy (dane tenanta, filtr EF + RLS) i wbudowane (<see cref="ISlownikZrodlo"/> z modułów/pluginów).
/// Zduplikowany kod wśród wbudowanych to błąd konfiguracji (konflikt modułów), nie ciche nadpisanie. Używany przez typ pola własnego
/// „słownik” i endpoint pozycji — inne moduły też mogą go wstrzyknąć.
/// </summary>
public sealed class RejestrSlownikow(ISlownikWlasnyRepository slowniki, IEnumerable<ISlownikZrodlo> zrodla, ITranslator translator)
{
    private Dictionary<string, SlownikWbudowany>? _wbudowane;

    public IReadOnlyCollection<SlownikWbudowany> Wbudowane => WbudowaneMapa().Values;

    public bool JestWbudowany(string kod) => WbudowaneMapa().ContainsKey(SlownikWlasny.NormalizujKod(kod));

    /// <summary>Słownik o kodzie (najpierw wbudowany, potem firmy) w postaci DTO w języku żądania; <c>null</c>, gdy nie istnieje.</summary>
    public async Task<SlownikDto?> ZnajdzAsync(string? kod, CancellationToken cancellationToken)
    {
        var k = SlownikWlasny.NormalizujKod(kod);
        if (!SlownikWlasny.PoprawnyKod(k))
        {
            return null;
        }

        if (WbudowaneMapa().TryGetValue(k, out var wbudowany))
        {
            return SlownikiSupport.Z(wbudowany, translator);
        }

        return await slowniki.FindByKodAsync(k, cancellationToken).ConfigureAwait(false) is { } s ? SlownikiSupport.Z(s, translator) : null;
    }

    /// <summary>Czy kod jest aktywną pozycją aktywnego słownika (walidacja wartości w innych modułach).</summary>
    public async Task<bool> CzyAktywnaPozycjaAsync(string? kodSlownika, string? kodPozycji, CancellationToken cancellationToken) =>
        kodPozycji is not null && await ZnajdzAsync(kodSlownika, cancellationToken).ConfigureAwait(false) is { Aktywny: true } s
        && s.Pozycje.Any(p => p.Aktywna && string.Equals(p.Kod, kodPozycji, StringComparison.Ordinal));

    private Dictionary<string, SlownikWbudowany> WbudowaneMapa()
    {
        if (_wbudowane is not null)
        {
            return _wbudowane;
        }

        var mapa = new Dictionary<string, SlownikWbudowany>(StringComparer.Ordinal);
        foreach (var s in zrodla.SelectMany(z => z.Slowniki))
        {
            if (!SlownikWlasny.PoprawnyKod(s.Kod) || s.Pozycje.Any(p => !SlownikWlasny.PoprawnyKod(p.Kod))
                || s.Pozycje.Select(p => p.Kod).Distinct(StringComparer.Ordinal).Count() != s.Pozycje.Count)
            {
                throw new InvalidOperationException($"Słownik wbudowany '{s.Kod}' ma niepoprawny kod słownika lub pozycji (zduplikowane albo spoza formatu).");
            }

            if (!mapa.TryAdd(s.Kod, s))
            {
                throw new InvalidOperationException($"Duplikat słownika wbudowanego '{s.Kod}' (konflikt modułów).");
            }
        }

        return _wbudowane = mapa;
    }
}
