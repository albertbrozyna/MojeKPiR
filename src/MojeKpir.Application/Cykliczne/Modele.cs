using MojeKpir.Application.Security;
using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Cykliczne;

public sealed record ZmianaCenyDane(DateOnly Od, decimal Cena);

/// <summary>Pozycja wzorca. <see cref="CenaJednostkowa"/> jest zbędna, gdy <see cref="ZrodloCeny"/> to <c>Katalog</c>.</summary>
public sealed record PozycjaHarmonogramuDane(
    string? Nazwa, string? Jednostka, decimal Ilosc, decimal? CenaJednostkowa, string? StawkaVat, string? Pkwiu = null, string? StawkaRyczaltu = null, string? Cn = null,
    Guid? PozycjaKataloguId = null, string? ZrodloCeny = null, IReadOnlyList<ZmianaCenyDane>? ZmianyCeny = null);

/// <summary>Dane harmonogramu w formularzu i API; pominięte pola dostają wartości domyślne z ADR-104.</summary>
public sealed record HarmonogramDane(
    string? Nazwa, Guid? KontrahentId, string? Czestotliwosc, int? Co, DateOnly? DataPoczatku, DateOnly? DataKonca, int? LiczbaWystawien, int? DzienMiesiaca, int? DzienTygodnia,
    string? Przesuniecie, string? Okres, string? DataSprzedazy, string? Waluta, string? Jezyk, string? MetodaLiczenia, int? DniPlatnosci, bool MechanizmPodzielonejPlatnosci,
    string? PodstawaZwolnieniaKod, string? PodstawaZwolnieniaPrzepis, string? Uwagi, IReadOnlyList<PozycjaHarmonogramuDane>? Pozycje)
{
    internal static HarmonogramDane Z(HarmonogramFaktur h) => new(
        h.Nazwa, h.KontrahentId, h.Rytm.Czestotliwosc.ToString(), h.Rytm.Co, h.Rytm.Poczatek, h.Rytm.Koniec, h.LiczbaWystawien, h.Rytm.DzienMiesiaca, h.Rytm.DzienTygodnia,
        h.Rytm.Przesuniecie.ToString(), h.Rytm.Okres.ToString(), h.Tresc.DataSprzedazy.ToString(), h.Tresc.Waluta, h.Tresc.Jezyk, h.Tresc.MetodaLiczenia.ToString(), h.Tresc.DniPlatnosci,
        h.Tresc.MechanizmPodzielonejPlatnosci, h.Tresc.PodstawaZwolnieniaKod, h.Tresc.PodstawaZwolnieniaPrzepis, h.Tresc.Uwagi,
        [.. h.Tresc.Pozycje.Select(p => new PozycjaHarmonogramuDane(
            p.Nazwa, p.Jednostka, p.Ilosc, p.ZrodloCeny == Domain.Cykliczne.ZrodloCeny.Katalog ? null : p.CenaJednostkowa, p.StawkaVat, p.Pkwiu, p.StawkaRyczaltu, p.Cn, p.PozycjaKataloguId,
            p.ZrodloCeny.ToString(), [.. p.ZmianyCeny.Select(z => new ZmianaCenyDane(z.Od, z.Cena))]))]);
}

/// <summary>Powód wstrzymania albo ostatniego niepowodzenia, w języku użytkownika.</summary>
public sealed record PowodDto(string Kod, string Komunikat, DateTimeOffset O);

public sealed record PotwierdzenieDto(Guid UzytkownikId, DateTimeOffset O);

public sealed record HarmonogramDto(
    Guid Id, string Nazwa, Guid KontrahentId, string? KontrahentNazwa, string Status, string Tryb, bool WymagaPotwierdzenia, string Czestotliwosc, int Co, DateOnly? NastepnyTermin,
    DateOnly? NastepnaData, int Wystawiono, int? LiczbaWystawien, DateOnly? DataKonca, string Waluta, PowodDto? Powod, PotwierdzenieDto? Potwierdzenie, DateTimeOffset UtworzonoO,
    DateTimeOffset ZmienionoO) : IAuditSubject
{
    /// <summary>Tylko w szczegółach.</summary>
    public HarmonogramDane? Dane { get; init; }

    public IReadOnlyList<DateOnly> Pominiete { get; init; } = [];

    /// <summary>Skrót tego, co zobaczył użytkownik (treść, kontrahent, ceny z katalogu); odsyła się go przy włączaniu automatu, więc nie da się potwierdzić danych, które zmieniły się w tle.</summary>
    public string? Odcisk { get; init; }

    string IAuditSubject.ResourceType => CykliczneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed record PozycjaTerminuDto(string Nazwa, decimal Ilosc, string? Jednostka, decimal CenaJednostkowa, string StawkaVat, decimal Wartosc);

/// <summary>Faktura, która powstanie w danym terminie. <see cref="Blad"/> — dlaczego dziś nie dałoby się jej utworzyć.</summary>
public sealed record TerminHarmonogramuDto(
    DateOnly Termin, DateOnly DataWystawienia, DateOnly OkresOd, DateOnly OkresDo, bool Pominiety, bool Zalegly, DateOnly? DataSprzedazy, DateOnly? TerminPlatnosci, string Waluta,
    decimal? Netto, decimal? Vat, decimal? Brutto, string? Uwagi, IReadOnlyList<PozycjaTerminuDto> Pozycje, IReadOnlyList<string> Ostrzezenia, string? Blad);

public sealed record WystawienieDto(
    Guid Id, DateOnly Termin, DateOnly DataWystawienia, DateOnly OkresOd, DateOnly OkresDo, string Wynik, Guid? FakturaId, string? FakturaNumer, string? FakturaStatus, decimal? Brutto,
    string? Waluta, string? Uwaga, bool Automat, DateTimeOffset UtworzonoO);

public sealed record ZmiennaDto(string Kod, string Opis, string Przyklad);

public sealed record KryteriaHarmonogramow(string? Fraza, StatusHarmonogramu? Status, Guid? KontrahentId, string Sortowanie, bool Malejaco, int Pominiecie, int Limit);

/// <summary>Faktura z historii harmonogramu; <c>null</c> w odczycie oznacza usunięty szkic.</summary>
public sealed record FakturaWystawienia(string? Numer, string Status);

public interface IHarmonogramFakturRepository
{
    void Add(HarmonogramFaktur harmonogram);

    void Add(WystawienieCykliczne wystawienie);

    void Remove(HarmonogramFaktur harmonogram);

    Task<HarmonogramFaktur?> GetAsync(HarmonogramFakturId id, CancellationToken cancellationToken);

    /// <summary>Z blokadą wiersza do końca transakcji — równoległe zmiany czekają.</summary>
    Task<HarmonogramFaktur?> DoZmianyAsync(HarmonogramFakturId id, CancellationToken cancellationToken);

    /// <summary>Jak <see cref="DoZmianyAsync"/>, ale harmonogram zajęty przez inny proces jest pomijany (<c>null</c>).</summary>
    Task<HarmonogramFaktur?> WolnyDoZmianyAsync(HarmonogramFakturId id, CancellationToken cancellationToken);

    /// <summary>Aktywne harmonogramy z terminem do podanego dnia, od najstarszego.</summary>
    Task<IReadOnlyList<Guid>> DoWystawieniaAsync(DateOnly dzien, CancellationToken cancellationToken);

    /// <summary>Aktywne harmonogramy z terminem do podanego dnia (kalendarz).</summary>
    Task<IReadOnlyList<HarmonogramFaktur>> AktywneAsync(DateOnly dzien, CancellationToken cancellationToken);

    /// <summary>Strona wyników (limit + 1 wierszy).</summary>
    Task<IReadOnlyList<HarmonogramFaktur>> SzukajAsync(KryteriaHarmonogramow kryteria, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, string>> NazwyKontrahentowAsync(IReadOnlyCollection<Guid> kontrahenci, CancellationToken cancellationToken);

    /// <summary>Historia od najnowszego terminu, strona (limit + 1 wierszy).</summary>
    Task<IReadOnlyList<WystawienieCykliczne>> HistoriaAsync(HarmonogramFakturId id, int pominiecie, int limit, CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, FakturaWystawienia>> FakturyAsync(IReadOnlyCollection<Guid> faktury, CancellationToken cancellationToken);
}

public static class CykliczneSupport
{
    public const string TypZasobu = "harmonogram-faktur";
    public const string Odczyt = "faktury-cykliczne.odczyt";
    public const string Edycja = "faktury-cykliczne.edycja";
    public const string Automat = "faktury-cykliczne.automat";

    public static readonly Error NieIstnieje = Error.NotFound("cykliczne.nie_istnieje", "Harmonogram nie istnieje.");
    public static readonly Error BrakPrawaWystawiania = Error.Forbidden("cykliczne.brak_prawa_wystawiania", "Automat może robić tylko to, co wolno Tobie — nie masz w tej firmie uprawnienia do wystawiania albo wysyłania faktur.");
    public static readonly Error TylkoRoboczy = Error.Forbidden("cykliczne.klucz_tylko_roboczy", "Klucz API może zmieniać tylko harmonogram roboczy.");
    public static readonly Error MaHistorie = Error.BusinessRule("cykliczne.ma_historie", "Usunąć można tylko harmonogram roboczy — pozostałe wstrzymaj albo ustaw im datę końca.");
    public static readonly Error OdciskNieaktualny = Error.Conflict("cykliczne.odcisk_nieaktualny", "Dane harmonogramu, kontrahenta albo cennika zmieniły się — sprawdź je jeszcze raz i potwierdź.");
    public static readonly Error FakturaNieDoPowtarzania = Error.BusinessRule("cykliczne.faktura_nie_do_powtarzania", "Powtarzać można tylko zwykłą fakturę, a nie korektę, proformę ani fakturę zaliczkową.");

    /// <summary>Dane z formularza na domenę; pola opisane tekstem spoza listy wracają jako błędy przy polach.</summary>
    internal static Result<DaneHarmonogramu> Dane(HarmonogramDane d, DateOnly dzis, string jezykDomyslny, Func<string, bool> jezykObslugiwany, RejestrZmiennych zmienne)
    {
        var bledy = new Dictionary<string, string[]>();
        var jezyk = Pusty(d.Jezyk) ?? jezykDomyslny;
        if (!jezykObslugiwany(jezyk))
        {
            bledy["jezyk"] = ["Nieznany język."];
        }

        SprawdzZmienne("uwagi", d.Uwagi);
        var pozycje = d.Pozycje ?? [];
        for (var i = 0; i < pozycje.Count; i++)
        {
            SprawdzZmienne($"pozycje[{i}].nazwa", pozycje[i].Nazwa);
            if (Pusty(pozycje[i].StawkaVat) is null)
            {
                bledy[$"pozycje[{i}].stawkaVat"] = ["Wybierz stawkę VAT."];
            }
        }

        var rytm = new RytmHarmonogramu(
            Wybor("czestotliwosc", d.Czestotliwosc, CzestotliwoscFaktur.Miesiac), d.Co ?? 1, d.DataPoczatku ?? dzis, d.DataKonca, d.DzienMiesiaca, d.DzienTygodnia,
            Wybor("przesuniecie", d.Przesuniecie, PrzesuniecieNaDzienRoboczy.Brak), Wybor("okres", d.Okres, OkresFaktury.Biezacy));

        // Dzień z innej częstotliwości nic by nie znaczył, a zostałby w danych.
        rytm = rytm.Czestotliwosc == CzestotliwoscFaktur.Tydzien ? rytm with { DzienMiesiaca = null } : rytm with { DzienTygodnia = null };
        var tresc = new TrescFakturyCyklicznej(
            Pusty(d.Waluta)?.ToUpperInvariant() ?? Faktura.WalutaKrajowa, jezyk, Wybor("metodaLiczenia", d.MetodaLiczenia, MetodaLiczeniaFaktury.OdNetto),
            Wybor("dataSprzedazy", d.DataSprzedazy, DataSprzedazyCyklu.DzienWystawienia), d.DniPlatnosci, d.MechanizmPodzielonejPlatnosci, Pusty(d.PodstawaZwolnieniaKod),
            Pusty(d.PodstawaZwolnieniaPrzepis), Pusty(d.Uwagi),
            [.. pozycje.Select((p, i) =>
            {
                var zrodlo = Wybor($"pozycje[{i}].zrodloCeny", p.ZrodloCeny, Domain.Cykliczne.ZrodloCeny.Stala);
                if (zrodlo == Domain.Cykliczne.ZrodloCeny.Stala && p.CenaJednostkowa is null)
                {
                    bledy[$"pozycje[{i}].cenaJednostkowa"] = ["Podaj cenę albo wybierz cenę z katalogu."];
                }

                return new PozycjaCykliczna(
                    p.Nazwa?.Trim() ?? string.Empty, Pusty(p.Jednostka), p.Ilosc, zrodlo == Domain.Cykliczne.ZrodloCeny.Stala ? p.CenaJednostkowa ?? 0m : 0m, Pusty(p.StawkaVat) ?? string.Empty,
                    Pusty(p.Pkwiu), Pusty(p.StawkaRyczaltu), Pusty(p.Cn), p.PozycjaKataloguId, zrodlo, [.. (p.ZmianyCeny ?? []).OrderBy(z => z.Od).Select(z => new ZmianaCeny(z.Od, z.Cena))]);
            })]);
        return bledy.Count > 0
            ? Error.Validation("cykliczne.niepoprawny", "Dane harmonogramu są niepoprawne.", bledy)
            : new DaneHarmonogramu(d.Nazwa, d.KontrahentId ?? Guid.Empty, rytm, d.LiczbaWystawien, tresc);

        T Wybor<T>(string pole, string? wartosc, T domyslna)
            where T : struct, Enum
        {
            if (Pusty(wartosc) is not { } w)
            {
                return domyslna;
            }

            if (Enum.GetNames<T>().Contains(w, StringComparer.Ordinal))
            {
                return Enum.Parse<T>(w);
            }

            bledy[pole] = [$"Dozwolone wartości: {string.Join(", ", Enum.GetNames<T>())}."];
            return domyslna;
        }

        void SprawdzZmienne(string pole, string? tekst)
        {
            if (zmienne.Nieznane(tekst) is { Count: > 0 } nieznane)
            {
                bledy[pole] = [$"Nieznane zmienne: {string.Join(", ", nieznane.Select(z => $"{{{z}}}"))}. Dostępne: {string.Join(", ", zmienne.Kody.Select(z => $"{{{z}}}"))}."];
            }
        }
    }

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
