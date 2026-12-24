using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Przelewy;

public readonly record struct PozycjaPaczkiId(Guid Value) : IStronglyTypedId;

public enum PoziomSprawdzenia
{
    /// <summary>Sprawdzono, wszystko w porządku.</summary>
    Ok = 0,

    /// <summary>Do wiadomości — nie blokuje.</summary>
    Ostrzezenie = 1,

    /// <summary>Blokuje, dopóki osoba uprawniona nie zaakceptuje ryzyka z uzasadnieniem.</summary>
    Blad = 2,

    /// <summary>Blokuje zawsze — trzeba poprawić dane.</summary>
    Blokada = 3,
}

/// <summary>Wynik jednej reguły: kod (tłumaczony), waga i wartości do komunikatu. <see cref="StepUp"/> — plik wymaga ponownego potwierdzenia tożsamości.</summary>
public sealed record WynikSprawdzeniaPrzelewu(string Kod, PoziomSprawdzenia Poziom, IReadOnlyDictionary<string, string>? Argumenty = null, bool StepUp = false);

/// <summary>Kto, kiedy i dlaczego zaakceptował ryzyko oraz które kody widział.</summary>
public sealed record AkceptacjaRyzyka(Guid UzytkownikId, DateTimeOffset O, string Uzasadnienie, IReadOnlyList<string> Kody);

/// <summary>Rodzaje przelewów w paczce.</summary>
public static class RodzajPrzelewu
{
    public const string Rozrachunek = "rozrachunek";
    public const string Podatek = "podatek";
    public const string Zus = "zus";
}

/// <summary>Migawka odbiorcy z chwili zapisu; numer rachunku zaszyfrowany kluczem firmy.</summary>
public sealed record OdbiorcaPrzelewu(
    string Nazwa, string? Adres1, string? Adres2, string? Nip, Guid? KontrahentId, Guid? RachunekKontrahentaId, string RachunekZaszyfrowany, string RachunekMaskowany);

public sealed record DanePozycjiPaczki(
    string Rodzaj, OdbiorcaPrzelewu Odbiorca, decimal Kwota, string? Tytul = null, Guid? RozrachunekId = null, string? NumerDokumentu = null, bool Mpp = false, decimal? KwotaVat = null,
    string? Symbol = null, string? Okres = null);

/// <summary>Jeden przelew paczki.</summary>
public sealed class PozycjaPaczki : Entity<PozycjaPaczkiId>, ITenantOwned
{
    public const int MaksymalnaDlugoscTytulu = 140;
    public const int MaksymalnaDlugoscNumeru = 35;
    public const int MaksymalnaDlugoscNazwy = 200;
    public const int MaksymalnaDlugoscUzasadnienia = 500;
    public const int MinimalnaDlugoscUzasadnienia = 10;
    public const decimal MaksymalnaKwota = 9_999_999_999.99m;

    private List<WynikSprawdzeniaPrzelewu> _wyniki = [];

    private PozycjaPaczki()
        : base(new PozycjaPaczkiId(Guid.AllBitsSet))
    {
    }

    private PozycjaPaczki(PozycjaPaczkiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public PaczkaPrzelewowId PaczkaId { get; private set; }

    public int Lp { get; private set; }

    /// <summary>Wartość z <see cref="RodzajPrzelewu"/>.</summary>
    public string Rodzaj { get; private set; } = string.Empty;

    public Guid? RozrachunekId { get; private set; }

    public Guid? KontrahentId { get; private set; }

    public Guid? RachunekKontrahentaId { get; private set; }

    public string OdbiorcaNazwa { get; private set; } = string.Empty;

    public string? OdbiorcaAdres1 { get; private set; }

    public string? OdbiorcaAdres2 { get; private set; }

    public string? OdbiorcaNip { get; private set; }

    [Wrazliwe]
    public string RachunekZaszyfrowany { get; private set; } = string.Empty;

    public string RachunekMaskowany { get; private set; } = string.Empty;

    public decimal Kwota { get; private set; }

    /// <summary>Tytuł przelewu zwykłego albo dopisek komunikatu MPP i podatkowego.</summary>
    public string? Tytul { get; private set; }

    /// <summary>Numer faktury dostawcy albo numer KSeF.</summary>
    public string? NumerDokumentu { get; private set; }

    /// <summary>Komunikat mechanizmu podzielonej płatności (art. 108a ust. 3 ustawy o VAT).</summary>
    public bool Mpp { get; private set; }

    public decimal? KwotaVat { get; private set; }

    /// <summary>Kod zobowiązania podatkowego z reguły.</summary>
    public string? Symbol { get; private set; }

    /// <summary>Okres zobowiązania: <c>2026-11</c> albo <c>2026-Q4</c>.</summary>
    public string? Okres { get; private set; }

    public IReadOnlyList<WynikSprawdzeniaPrzelewu> Wyniki => _wyniki;

    public AkceptacjaRyzyka? Akceptacja { get; private set; }

    /// <summary>Zapłata w module celu (płatność, wpłata do ZUS, na podatek); <c>null</c> — nie zapisano, bo cel nie prowadzi ewidencji albo zobowiązanie rozliczono inaczej.</summary>
    public Guid? ZapisId { get; private set; }

    /// <summary>Zapis powstał z paczki; <c>false</c> — był już wcześniej, np. z wyciągu.</summary>
    public bool ZapisUtworzony { get; private set; }

    public bool WymagaPotwierdzenia => _wyniki.Exists(w => w.StepUp);

    public static Result<PozycjaPaczki> Utworz(PozycjaPaczkiId id, TenantId tenantId, DanePozycjiPaczki d)
    {
        ArgumentNullException.ThrowIfNull(d);
        var bledy = new Dictionary<string, string[]>();
        if (d.Kwota is <= 0m or > MaksymalnaKwota || decimal.Round(d.Kwota, 2) != d.Kwota)
        {
            bledy["kwota"] = ["Kwota musi być dodatnia i mieć najwyżej 2 miejsca po przecinku."];
        }

        if (string.IsNullOrWhiteSpace(d.Odbiorca.Nazwa))
        {
            bledy["odbiorca"] = ["Odbiorca musi mieć nazwę."];
        }

        if (d.Tytul?.Trim().Length > MaksymalnaDlugoscTytulu)
        {
            bledy["tytul"] = [$"Tytuł ma najwyżej {MaksymalnaDlugoscTytulu} znaków."];
        }

        if (d.NumerDokumentu?.Trim().Length > MaksymalnaDlugoscNumeru)
        {
            bledy["numerDokumentu"] = [$"Numer dokumentu ma najwyżej {MaksymalnaDlugoscNumeru} znaków."];
        }

        if (d.Mpp && (d.KwotaVat is not > 0m || d.KwotaVat > d.Kwota || decimal.Round(d.KwotaVat.Value, 2) != d.KwotaVat))
        {
            bledy["kwotaVat"] = ["Przy podzielonej płatności podaj kwotę VAT: dodatnią, nie większą niż kwota przelewu."];
        }

        if (d.Mpp && string.IsNullOrWhiteSpace(d.NumerDokumentu))
        {
            bledy["numerDokumentu"] = ["Przy podzielonej płatności podaj numer faktury."];
        }

        if (d.Mpp && d.Odbiorca.Nip is null)
        {
            bledy["mpp"] = ["Podzielona płatność wymaga NIP dostawcy."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("przelewy.pozycja_nieprawidlowa", "Dane przelewu są nieprawidłowe.", bledy);
        }

        var nazwa = d.Odbiorca.Nazwa.Trim();
        return new PozycjaPaczki(id)
        {
            TenantId = tenantId, Rodzaj = d.Rodzaj, RozrachunekId = d.RozrachunekId, KontrahentId = d.Odbiorca.KontrahentId, RachunekKontrahentaId = d.Odbiorca.RachunekKontrahentaId,
            OdbiorcaNazwa = nazwa[..Math.Min(nazwa.Length, MaksymalnaDlugoscNazwy)], OdbiorcaAdres1 = d.Odbiorca.Adres1, OdbiorcaAdres2 = d.Odbiorca.Adres2, OdbiorcaNip = d.Odbiorca.Nip,
            RachunekZaszyfrowany = d.Odbiorca.RachunekZaszyfrowany, RachunekMaskowany = d.Odbiorca.RachunekMaskowany, Kwota = d.Kwota, Tytul = Pusty(d.Tytul),
            NumerDokumentu = Pusty(d.NumerDokumentu), Mpp = d.Mpp, KwotaVat = d.Mpp ? d.KwotaVat : null, Symbol = d.Symbol, Okres = d.Okres,
        };
    }

    /// <summary>Ryzyka, których nikt nie zaakceptował, a które da się zaakceptować.</summary>
    public IReadOnlyList<string> RyzykaDoAkceptacji =>
        [.. _wyniki.Where(w => w.Poziom == PoziomSprawdzenia.Blad && Akceptacja?.Kody.Contains(w.Kod) != true).Select(w => w.Kod).Distinct()];

    public bool Zablokowana(bool obowiazkowa) => _wyniki.Exists(w => w.Poziom == PoziomSprawdzenia.Blokada) || (obowiazkowa && RyzykaDoAkceptacji.Count > 0);

    public void PowiazZapis(Guid zapisId, bool utworzony)
    {
        ZapisId = zapisId;
        ZapisUtworzony = utworzony;
    }

    public void PodmienSzyfrogram(string rachunekZaszyfrowany) => RachunekZaszyfrowany = rachunekZaszyfrowany;

    internal void UstawLp(PaczkaPrzelewowId paczka, int lp)
    {
        PaczkaId = paczka;
        Lp = lp;
    }

    internal void UstawWyniki(IReadOnlyList<WynikSprawdzeniaPrzelewu> wyniki)
    {
        _wyniki = [.. wyniki];
        if (RyzykaDoAkceptacji.Count > 0)
        {
            Akceptacja = null;
        }
    }

    internal Result Akceptuj(string? uzasadnienie, Guid uzytkownik, DateTimeOffset teraz)
    {
        var tresc = uzasadnienie?.Trim() ?? string.Empty;
        if (tresc.Length is < MinimalnaDlugoscUzasadnienia or > MaksymalnaDlugoscUzasadnienia)
        {
            return Error.Validation(
                "przelewy.uzasadnienie", "Podaj uzasadnienie.",
                new Dictionary<string, string[]> { ["uzasadnienie"] = [$"Uzasadnienie: od {MinimalnaDlugoscUzasadnienia} do {MaksymalnaDlugoscUzasadnienia} znaków."] });
        }

        if (RyzykaDoAkceptacji is not { Count: > 0 } kody)
        {
            return BledyPaczki.NicDoAkceptacji;
        }

        Akceptacja = new AkceptacjaRyzyka(uzytkownik, teraz, tresc, kody);
        return Result.Success();
    }

    private static string? Pusty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
