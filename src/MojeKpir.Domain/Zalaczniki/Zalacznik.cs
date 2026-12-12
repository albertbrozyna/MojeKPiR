using System.Globalization;
using System.Text;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Zalaczniki;

public readonly record struct ZalacznikId(Guid Value) : IStronglyTypedId;

public readonly record struct WersjaZalacznikaId(Guid Value) : IStronglyTypedId;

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

    /// <summary>Podmiana szyfrogramu klucza pliku po rotacji DEK tenanta (ta sama treść klucza, nowa wersja DEK).</summary>
    public void PodmienKluczPliku(string zaszyfrowany) => KluczPlikuZaszyfrowany = zaszyfrowany;
}

/// <summary>
/// Załącznik przypięty do dowolnej encji właściciela (typ + identyfikator) w obrębie tenanta. Treść ma wersje; usunięcie jest miękkie
/// (dane potrzebne do retencji i audytu), a okres retencji (<see cref="RetencjaDo"/>) blokuje usunięcie.
/// </summary>
public sealed class Zalacznik : AggregateRoot<ZalacznikId>, ITenantOwned
{
    public const int MaksymalnaLiczbaWersji = 100;
    public const int MaksymalnaDlugoscTypuWlasciciela = 40;

    private readonly List<WersjaZalacznika> _wersje = [];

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
