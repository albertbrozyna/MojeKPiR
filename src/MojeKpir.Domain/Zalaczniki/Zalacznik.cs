using System.Globalization;
using System.Text;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Zalaczniki;

public readonly record struct ZalacznikId(Guid Value) : IStronglyTypedId;

public readonly record struct WersjaZalacznikaId(Guid Value) : IStronglyTypedId;

public readonly record struct TagZalacznikaId(Guid Value) : IStronglyTypedId;

[EventContract("zalaczniki.created", 1)]
public sealed record ZalacznikUtworzony(Guid TenantId, Guid ZalacznikId, string WlascicielTyp, Guid WlascicielId) : IDomainEvent;

[EventContract("zalaczniki.version-added", 1)]
public sealed record WersjaZalacznikaDodana(Guid TenantId, Guid ZalacznikId, int Numer) : IDomainEvent;

[EventContract("zalaczniki.deleted", 1)]
public sealed record ZalacznikUsuniety(Guid TenantId, Guid ZalacznikId) : IDomainEvent;

[EventContract("zalaczniki.restored", 1)]
public sealed record ZalacznikPrzywrocony(Guid TenantId, Guid ZalacznikId) : IDomainEvent;

[EventContract("zalaczniki.retention-set", 1)]
public sealed record RetencjaZalacznikaUstawiona(Guid TenantId, Guid ZalacznikId) : IDomainEvent;

[EventContract("zalaczniki.tags-set", 1)]
public sealed record TagiZalacznikaUstawione(Guid TenantId, Guid ZalacznikId) : IDomainEvent;

[EventContract("zalaczniki.quarantined", 1)]
public sealed record ZalacznikWKwarantannie(Guid TenantId, Guid ZalacznikId, int Numer) : IDomainEvent;

/// <summary>Wynik skanu antywirusowego treści (port <c>IVirusScanner</c>); treść zainfekowana nigdy nie jest zapisywana.</summary>
public enum StatusSkanu
{
    Nieprzeskanowany = 0,
    Czysty = 1,
    Zainfekowany = 2,
}

/// <summary>Dane jednej wersji pliku: klucz obiektu w magazynie, zaszyfrowany klucz pliku (koperta), typ wykryty po sygnaturze, rozmiar i SHA-256 treści jawnej.</summary>
public sealed record DaneWersjiZalacznika(
    string Nazwa, string KluczObiektu, string KluczPlikuZaszyfrowany, string TypTresci, long Rozmiar, string Sha256, StatusSkanu StatusSkanu);

/// <summary>Sanityzacja nazwy pliku (tylko do wyświetlania — nigdy nie służy do budowy ścieżek).</summary>
public static class NazwaPliku
{
    public const int MaksymalnaDlugosc = 200;
    public const string Domyslna = "plik";

    private static readonly HashSet<string> Zarezerwowane = new(StringComparer.Ordinal)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Usuwa kropki i białe znaki z obu końców (także naprzemienne), np. „. . x. .”.</summary>
    private static string TrimKropkiISpacje(string tekst) => tekst.Trim(['.', ' ', '\t', '\u00A0', '\u3000', '\u2000', '\u2001', '\u2002', '\u2003', '\u2004', '\u2005', '\u2006', '\u2007', '\u2008', '\u2009', '\u200A', '\u202F', '\u205F', '\u1680']);

    public static string Sanityzuj(string? nazwa)
    {
        var tekst = nazwa ?? string.Empty;
        // Ostatni segment ścieżki (obie konwencje), bez znaków sterujących i formatujących Unicode (np. RTL override).
        var koniec = tekst.LastIndexOfAny(['/', '\\']);
        if (koniec >= 0)
        {
            tekst = tekst[(koniec + 1)..];
        }

        // Praca na runach Unicode: samotne surogaty (niezapisywalne w UTF-8/PostgreSQL) są odrzucane, a obcięcie nie rozcina par surogatów.
        var sb = new StringBuilder(tekst.Length);
        foreach (var rune in tekst.EnumerateRunes())
        {
            var kategoria = Rune.GetUnicodeCategory(rune);
            if (rune.Value == 0xFFFD || kategoria is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
                || (rune.IsAscii && rune.Value is '<' or '>' or ':' or '"' or '|' or '?' or '*'))
            {
                continue;
            }

            if (sb.Length + rune.Utf16SequenceLength > MaksymalnaDlugosc)
            {
                break;
            }

            sb.Append(rune.ToString());
        }

        var wynik = TrimKropkiISpacje(sb.ToString());
        if (Zarezerwowane.Contains(wynik.Split('.')[0].ToUpperInvariant()))
        {
            wynik = "_" + wynik;
        }

        return wynik.Length == 0 ? Domyslna : wynik;
    }
}

/// <summary>Wersja pliku załącznika (niezmienna po utworzeniu; nowa treść = nowa wersja).</summary>
public sealed class WersjaZalacznika : Entity<WersjaZalacznikaId>, ITenantOwned
{
    private WersjaZalacznika()
        : base(new WersjaZalacznikaId(Guid.AllBitsSet))
    {
    }

    internal WersjaZalacznika(WersjaZalacznikaId id, TenantId tenantId, ZalacznikId zalacznikId, int numer, DaneWersjiZalacznika dane, Guid? dodanyPrzez, DateTimeOffset teraz)
        : base(id)
    {
        TenantId = tenantId;
        ZalacznikId = zalacznikId;
        Numer = numer;
        Nazwa = dane.Nazwa;
        KluczObiektu = dane.KluczObiektu;
        KluczPlikuZaszyfrowany = dane.KluczPlikuZaszyfrowany;
        TypTresci = dane.TypTresci;
        Rozmiar = dane.Rozmiar;
        Sha256 = dane.Sha256;
        StatusSkanu = dane.StatusSkanu;
        DodanyPrzez = dodanyPrzez;
        DodanoO = teraz;
        SkanowanoO = dane.StatusSkanu == StatusSkanu.Nieprzeskanowany ? null : teraz;
    }

    public TenantId TenantId { get; private set; }

    public ZalacznikId ZalacznikId { get; private set; }

    public int Numer { get; private set; }

    public string Nazwa { get; private set; } = string.Empty;

    /// <summary>Klucz obiektu w magazynie plików (adresowanie treścią: SHA-256 treści jawnej w obrębie tenanta).</summary>
    public string KluczObiektu { get; private set; } = string.Empty;

    /// <summary>Klucz szyfrujący plik (AES-256) zaszyfrowany kluczem DEK tenanta (koperta, ADR-018); AAD: tenant, cel i identyfikator wersji.</summary>
    public string KluczPlikuZaszyfrowany { get; private set; } = string.Empty;

    public string TypTresci { get; private set; } = string.Empty;

    public long Rozmiar { get; private set; }

    public string Sha256 { get; private set; } = string.Empty;

    public StatusSkanu StatusSkanu { get; private set; }

    public Guid? DodanyPrzez { get; private set; }

    public DateTimeOffset DodanoO { get; private set; }

    /// <summary>Kiedy treść była ostatnio skanowana (<c>null</c> — nigdy).</summary>
    public DateTimeOffset? SkanowanoO { get; private set; }

    /// <summary>Wersja zainfekowana jest w kwarantannie: treść nigdy nie jest serwowana (zob. <see cref="Zalacznik.CzyMoznaSerwowac"/>).</summary>
    public bool WKwarantannie => StatusSkanu == StatusSkanu.Zainfekowany;

    internal void ZapiszWynikSkanu(StatusSkanu status, DateTimeOffset teraz)
    {
        StatusSkanu = status;
        if (status != StatusSkanu.Nieprzeskanowany)
        {
            SkanowanoO = teraz;
        }
    }

    /// <summary>Podmiana szyfrogramu klucza pliku po rotacji DEK tenanta (ta sama treść klucza, nowa wersja DEK).</summary>
    public void PodmienKluczPliku(string zaszyfrowany) => KluczPlikuZaszyfrowany = zaszyfrowany;
}

/// <summary>Etykieta (tag) załącznika: znormalizowana (małe litery, pojedyncze spacje), unikalna w obrębie załącznika.</summary>
public sealed class TagZalacznika : Entity<TagZalacznikaId>, ITenantOwned
{
    public const int MaksymalnaDlugosc = 40;

    private TagZalacznika()
        : base(new TagZalacznikaId(Guid.AllBitsSet))
    {
    }

    internal TagZalacznika(TagZalacznikaId id, TenantId tenantId, ZalacznikId zalacznikId, string tag)
        : base(id)
    {
        TenantId = tenantId;
        ZalacznikId = zalacznikId;
        Tag = tag;
    }

    public TenantId TenantId { get; private set; }

    public ZalacznikId ZalacznikId { get; private set; }

    public string Tag { get; private set; } = string.Empty;

    /// <summary>Normalizacja: usunięcie znaków sterujących, zwinięcie białych znaków, małe litery. Pusty wynik = niepoprawny tag.</summary>
    public static string Normalizuj(string? tag)
    {
        var sb = new StringBuilder();
        var spacja = false;
        foreach (var rune in (tag ?? string.Empty).EnumerateRunes())
        {
            var kategoria = Rune.GetUnicodeCategory(rune);
            if (Rune.IsWhiteSpace(rune))
            {
                spacja = sb.Length > 0;
                continue;
            }

            if (rune.Value == 0xFFFD || kategoria is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
            {
                continue;
            }

            if (spacja)
            {
                sb.Append(' ');
                spacja = false;
            }

            sb.Append(Rune.ToLowerInvariant(rune).ToString());
        }

        return sb.ToString();
    }
}

/// <summary>Zmiana zestawu tagów: wiersze do dopisania i do usunięcia (repozytorium zapisuje je jako osobne wiersze).</summary>
public sealed record ZmianaTagow(IReadOnlyList<TagZalacznika> Dodane, IReadOnlyList<TagZalacznika> Usuniete);

/// <summary>
/// Załącznik przypięty do dowolnej encji właściciela (typ + identyfikator) w obrębie tenanta. Treść ma wersje; usunięcie jest miękkie
/// (dane potrzebne do retencji i audytu), a okres retencji (<see cref="RetencjaDo"/>) blokuje usunięcie.
/// </summary>
public sealed class Zalacznik : AggregateRoot<ZalacznikId>, ITenantOwned
{
    public const int MaksymalnaLiczbaWersji = 100;
    public const int MaksymalnaDlugoscTypuWlasciciela = 40;

    public const int MaksymalnaLiczbaTagow = 20;
    public const int MaksymalnaDlugoscOpisu = 1000;
    public const int MaksymalnaDlugoscEtykiety = 300;
    public const int MaksymalnaDlugoscTekstuSzukania = 2000;

    private readonly List<WersjaZalacznika> _wersje = [];
    private readonly List<TagZalacznika> _tagi = [];

    private Zalacznik()
        : base(new ZalacznikId(Guid.AllBitsSet))
    {
    }

    private Zalacznik(ZalacznikId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string WlascicielTyp { get; private set; } = string.Empty;

    public Guid WlascicielId { get; private set; }

    /// <summary>Nazwa bieżącej wersji (do wyświetlania i wyszukiwania).</summary>
    public string Nazwa { get; private set; } = string.Empty;

    public int AktualnaWersja { get; private set; }

    public bool Usuniety { get; private set; }

    public DateTimeOffset? UsunietoO { get; private set; }

    public Guid? UsunietyPrzez { get; private set; }

    /// <summary>Do (włącznie) tego dnia załącznika nie wolno usunąć (np. dokument księgowy objęty obowiązkiem przechowywania).</summary>
    public DateOnly? RetencjaDo { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public Guid? UtworzonyPrzez { get; private set; }

    /// <summary>Opis załącznika (wolny tekst, do wyszukiwania).</summary>
    public string? Opis { get; private set; }

    /// <summary>Migawka opisu właściciela (np. nazwa kontrahenta, numer dokumentu) — tylko do wyszukiwania; odświeżana przy zmianach załącznika.</summary>
    public string? EtykietaWlasciciela { get; private set; }

    /// <summary>Tekst do wyszukiwania pełnotekstowego: nazwa, opis, tagi i etykieta właściciela (kolumna FTS w bazie jest z niego wyliczana).</summary>
    public string TekstSzukania { get; private set; } = string.Empty;

    public IReadOnlyList<TagZalacznika> Tagi => _tagi.AsReadOnly();

    public IReadOnlyList<WersjaZalacznika> Wersje => _wersje.AsReadOnly();

    public WersjaZalacznika? Biezaca => _wersje.FirstOrDefault(w => w.Numer == AktualnaWersja);

    public static Result<Zalacznik> Utworz(
        ZalacznikId id, WersjaZalacznikaId wersjaId, TenantId tenantId, string? wlascicielTyp, Guid wlascicielId,
        DaneWersjiZalacznika dane, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        var typ = wlascicielTyp?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(typ) || typ.Length > MaksymalnaDlugoscTypuWlasciciela)
        {
            return Error.Validation("zalaczniki.wlasciciel_typ", "Typ właściciela jest wymagany (do 40 znaków).");
        }

        if (wlascicielId == Guid.Empty)
        {
            return Error.Validation("zalaczniki.wlasciciel_id", "Identyfikator właściciela jest wymagany.");
        }

        var zalacznik = new Zalacznik(id)
        {
            TenantId = tenantId,
            WlascicielTyp = typ,
            WlascicielId = wlascicielId,
            UtworzonoO = teraz,
            UtworzonyPrzez = uzytkownik,
        };
        zalacznik.Dopisz(wersjaId, dane, uzytkownik, teraz);
        zalacznik.PrzeliczTekstSzukania();
        zalacznik.Raise(new ZalacznikUtworzony(tenantId.Value, id.Value, typ, wlascicielId));
        return zalacznik;
    }

    public Result<WersjaZalacznika> DodajWersje(WersjaZalacznikaId wersjaId, DaneWersjiZalacznika dane, Guid? uzytkownik, DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(dane);
        if (Usuniety)
        {
            return Error.BusinessRule("zalaczniki.usuniety", "Załącznik jest usunięty — najpierw go przywróć.");
        }

        if (_wersje.Count >= MaksymalnaLiczbaWersji)
        {
            return Error.BusinessRule("zalaczniki.limit_wersji", $"Załącznik ma już maksymalną liczbę wersji ({MaksymalnaLiczbaWersji}).");
        }

        var wersja = Dopisz(wersjaId, dane, uzytkownik, teraz);
        PrzeliczTekstSzukania();
        Raise(new WersjaZalacznikaDodana(TenantId.Value, Id.Value, wersja.Numer));
        return wersja;
    }

    /// <summary>Miękkie usunięcie; niedozwolone w okresie retencji (<paramref name="dzis"/> ≤ <see cref="RetencjaDo"/>).</summary>
    public Result Usun(DateOnly dzis, Guid? uzytkownik, DateTimeOffset teraz)
    {
        if (Usuniety)
        {
            return Error.Conflict("zalaczniki.usuniety", "Załącznik jest już usunięty.");
        }

        if (RetencjaDo is { } retencja && dzis <= retencja)
        {
            return Error.BusinessRule("zalaczniki.retencja", $"Załącznik jest objęty retencją do {retencja:yyyy-MM-dd} — nie można go usunąć.");
        }

        Usuniety = true;
        UsunietoO = teraz;
        UsunietyPrzez = uzytkownik;
        Raise(new ZalacznikUsuniety(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public Result Przywroc()
    {
        if (!Usuniety)
        {
            return Error.Conflict("zalaczniki.aktywny", "Załącznik nie jest usunięty.");
        }

        Usuniety = false;
        UsunietoO = null;
        UsunietyPrzez = null;
        Raise(new ZalacznikPrzywrocony(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Ustawia koniec okresu retencji; trwającej retencji nie można skrócić ani zdjąć (tylko wydłużyć).</summary>
    public Result UstawRetencje(DateOnly? doDnia, DateOnly dzis)
    {
        if (RetencjaDo is { } obecna && dzis <= obecna && (doDnia is null || doDnia < obecna))
        {
            return Error.BusinessRule("zalaczniki.retencja_skrocenie", "Trwającej retencji nie można skrócić ani zdjąć — tylko wydłużyć.");
        }

        if (doDnia is { } nowa && nowa < dzis)
        {
            return Error.Validation("zalaczniki.retencja_data", "Data końca retencji nie może być z przeszłości.");
        }

        RetencjaDo = doDnia;
        Raise(new RetencjaZalacznikaUstawiona(TenantId.Value, Id.Value));
        return Result.Success();
    }

    /// <summary>Można serwować treść wersji? Nie, gdy wersja jest w kwarantannie (zainfekowana) lub nie istnieje.</summary>
    public bool CzyMoznaSerwowac(int numer) => _wersje.FirstOrDefault(w => w.Numer == numer) is { WKwarantannie: false };

    /// <summary>Wynik (ponownego) skanu wersji; zainfekowana trafia do kwarantanny. Zwraca <c>false</c>, gdy wersja nie istnieje.</summary>
    public Result ZapiszWynikSkanu(int numer, StatusSkanu status, DateTimeOffset teraz)
    {
        if (_wersje.FirstOrDefault(w => w.Numer == numer) is not { } wersja)
        {
            return Error.NotFound("zalaczniki.wersja_nie_istnieje", "Wersja załącznika nie istnieje.");
        }

        var bylaWKwarantannie = wersja.WKwarantannie;
        wersja.ZapiszWynikSkanu(status, teraz);
        if (wersja.WKwarantannie && !bylaWKwarantannie)
        {
            Raise(new ZalacznikWKwarantannie(TenantId.Value, Id.Value, numer));
        }

        return Result.Success();
    }

    /// <summary>Ustawia opis i migawkę etykiety właściciela (do wyszukiwania). <c>null</c>/puste czyści.</summary>
    public Result UstawOpis(string? opis, string? etykietaWlasciciela)
    {
        var tekst = string.IsNullOrWhiteSpace(opis) ? null : opis.Trim();
        if (tekst is { Length: > MaksymalnaDlugoscOpisu })
        {
            return Error.Validation("zalaczniki.opis_dlugosc", $"Opis może mieć do {MaksymalnaDlugoscOpisu} znaków.");
        }

        Opis = tekst;
        OdswiezEtykiete(etykietaWlasciciela);
        PrzeliczTekstSzukania();
        return Result.Success();
    }

    /// <summary>Odświeża migawkę etykiety właściciela i tekst wyszukiwania.</summary>
    public void OdswiezEtykiete(string? etykietaWlasciciela)
    {
        var etykieta = string.IsNullOrWhiteSpace(etykietaWlasciciela) ? null : etykietaWlasciciela.Trim();
        EtykietaWlasciciela = etykieta is { Length: > MaksymalnaDlugoscEtykiety } ? etykieta[..MaksymalnaDlugoscEtykiety] : etykieta;
        PrzeliczTekstSzukania();
    }

    /// <summary>
    /// Zastępuje zestaw tagów. Tagi są normalizowane i deduplikowane; pusty tag, za długi tag lub zbyt wiele tagów → błąd walidacji.
    /// Zwraca wiersze do dopisania i usunięcia (istniejące tagi z nowego zestawu zostają bez zmian).
    /// </summary>
    public Result<ZmianaTagow> UstawTagi(IEnumerable<string?> tagi, Func<TagZalacznikaId> noweId)
    {
        ArgumentNullException.ThrowIfNull(tagi);
        ArgumentNullException.ThrowIfNull(noweId);
        var docelowe = new List<string>();
        foreach (var surowy in tagi)
        {
            var tag = TagZalacznika.Normalizuj(surowy);
            if (tag.Length == 0 || tag.Length > TagZalacznika.MaksymalnaDlugosc)
            {
                return Error.Validation("zalaczniki.tag", $"Tag jest wymagany i może mieć do {TagZalacznika.MaksymalnaDlugosc} znaków.");
            }

            if (!docelowe.Contains(tag, StringComparer.Ordinal))
            {
                docelowe.Add(tag);
            }
        }

        if (docelowe.Count > MaksymalnaLiczbaTagow)
        {
            return Error.Validation("zalaczniki.tagi_limit", $"Załącznik może mieć do {MaksymalnaLiczbaTagow} tagów.");
        }

        var usuniete = _tagi.Where(t => !docelowe.Contains(t.Tag, StringComparer.Ordinal)).ToList();
        var dodane = docelowe.Where(t => _tagi.All(e => !string.Equals(e.Tag, t, StringComparison.Ordinal)))
            .Select(t => new TagZalacznika(noweId(), TenantId, Id, t)).ToList();
        if (usuniete.Count == 0 && dodane.Count == 0)
        {
            return new ZmianaTagow([], []);
        }

        _tagi.RemoveAll(usuniete.Contains);
        _tagi.AddRange(dodane);
        PrzeliczTekstSzukania();
        Raise(new TagiZalacznikaUstawione(TenantId.Value, Id.Value));
        return new ZmianaTagow(dodane, usuniete);
    }

    /// <summary>
    /// Wydłuża okres retencji do <paramref name="doDnia"/> wynikającego z polityki (najdłuższy z powiązanych dokumentów); nigdy go nie skraca.
    /// Zwraca <c>true</c>, gdy wartość się zmieniła.
    /// </summary>
    public bool PodniesRetencje(DateOnly? doDnia)
    {
        if (doDnia is not { } nowa || (RetencjaDo is { } obecna && obecna >= nowa))
        {
            return false;
        }

        RetencjaDo = nowa;
        Raise(new RetencjaZalacznikaUstawiona(TenantId.Value, Id.Value));
        return true;
    }

    private void PrzeliczTekstSzukania()
    {
        var czesci = new List<string> { Nazwa };
        czesci.AddRange(_wersje.Select(w => w.Nazwa).Where(n => !string.Equals(n, Nazwa, StringComparison.Ordinal)).Distinct(StringComparer.Ordinal));
        if (Opis is not null)
        {
            czesci.Add(Opis);
        }

        czesci.AddRange(_tagi.Select(t => t.Tag));
        if (EtykietaWlasciciela is not null)
        {
            czesci.Add(EtykietaWlasciciela);
        }

        var tekst = string.Join(' ', czesci);
        TekstSzukania = tekst.Length > MaksymalnaDlugoscTekstuSzukania ? tekst[..MaksymalnaDlugoscTekstuSzukania] : tekst;
    }

    private WersjaZalacznika Dopisz(WersjaZalacznikaId wersjaId, DaneWersjiZalacznika dane, Guid? uzytkownik, DateTimeOffset teraz)
    {
        var numer = AktualnaWersja + 1;
        var wersja = new WersjaZalacznika(wersjaId, TenantId, Id, numer, dane with { Nazwa = NazwaPliku.Sanityzuj(dane.Nazwa) }, uzytkownik, teraz);
        _wersje.Add(wersja);
        AktualnaWersja = numer;
        Nazwa = wersja.Nazwa;
        return wersja;
    }
}
