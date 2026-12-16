using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Kpir;

public readonly record struct SpisZNaturyId(Guid Value) : IStronglyTypedId;

[EventContract("kpir.inventory_created", 1)]
public sealed record SpisZNaturyUtworzony(Guid TenantId, Guid SpisId) : IDomainEvent;

[EventContract("kpir.inventory_approved", 1)]
public sealed record SpisZNaturyZatwierdzony(Guid TenantId, Guid SpisId, int Rok, string Przyczyna) : IDomainEvent;

[EventContract("kpir.inventory_posted", 1)]
public sealed record SpisZNaturyWpisanyDoKsiegi(Guid TenantId, Guid SpisId, Guid WpisId) : IDomainEvent;

public enum StatusSpisuZNatury
{
    /// <summary>Spis w trakcie sporządzania — pozycje, wycenę i pomniejszenia można zmieniać; spis można usunąć.</summary>
    Roboczy = 1,

    /// <summary>Spis zakończony i wyceniony (§ 22 ust. 7) — niezmienialny; wpływa na dochód roczny.</summary>
    Zatwierdzony = 2,
}

/// <summary>
/// Metoda wyceny pozycji spisu z natury (reguła <c>kpir.metody_wyceny_spisu</c>, § 22 rozporządzenia KPiR): jednostka to redakcyjne źródło w akcie,
/// flagi sterują wymaganymi polami pozycji. Nowa metoda = nowy rekord danych, nie zmiana kodu.
/// </summary>
public sealed record MetodaWycenySpisu(
    string Kod,
    string Jednostka,
    bool WymagaCenyZakupu = false,
    bool WymagaKosztuMaterialow = false,
    bool StosujWskaznikKosztowUbocznych = false) : IPozycjaSlownikaKpir;

/// <summary>Wejście pozycji spisu (§ 21 ust. 2–3): towar własny (z metodą wyceny) albo obcy (tylko ilościowo, z właścicielem).</summary>
public sealed record DanePozycjiSpisu(
    string? Opis,
    string? JednostkaMiary,
    decimal Ilosc,
    decimal? Cena,
    bool Obcy = false,
    string? Wlasciciel = null,
    bool PozaZakladem = false,
    string? MetodaWyceny = null,
    decimal? CenaZakupu = null,
    decimal? KosztMaterialow = null);

/// <summary>Pozycja spisu po walidacji i wycenie: <see cref="Wartosc"/> = ilość × cena wyceny, zaokrąglona do groszy (0 dla towarów obcych).</summary>
public sealed record PozycjaSpisu(
    int Lp,
    string Opis,
    string JednostkaMiary,
    decimal Ilosc,
    decimal? Cena,
    decimal? CenaWyceny,
    decimal Wartosc,
    bool Obcy,
    string? Wlasciciel,
    bool PozaZakladem,
    string? MetodaWyceny,
    decimal? CenaZakupu,
    decimal? KosztMaterialow);

/// <summary>Dane nagłówka i pozycji spisu z natury podawane przy tworzeniu i zmianie.</summary>
public sealed record DaneSpisuZNatury(
    string? Przyczyna,
    DateOnly DataSpisu,
    string? Wlasciciel,
    IReadOnlyList<DanePozycjiSpisu>? Pozycje,
    decimal? WskaznikKosztowUbocznychProc = null,
    decimal PomniejszenieArt22p = 0m,
    decimal PomniejszenieNieuregulowane = 0m,
    string? Uwagi = null);

/// <summary>
/// Spis z natury (§ 20–22 rozporządzenia KPiR, ADR-066): przyczyna ze słownika danych, pozycje własne i obce, metody wyceny z danych, wartość spisu
/// pomniejszona wg § 22 ust. 5 (art. 22p oraz nieuregulowane koszty z art. 22 ust. 4a/4b). Zatwierdzenie wymaga zakończenia spisu i wyceny w terminie
/// z reguły (14 dni, § 22 ust. 7) i czyni spis niezmienialnym; wartość zatwierdzonego spisu jest remanentem w dochodzie rocznym (objaśnienie 22).
/// </summary>
public sealed class SpisZNatury : AggregateRoot<SpisZNaturyId>, ITenantOwned
{
    public const int MaksymalnaLiczbaPozycji = 5000;
    public const int MaksymalnaDlugoscOpisu = 200;
    public const int MaksymalnaDlugoscJednostki = 16;
    public const int MaksymalnaDlugoscWlasciciela = 200;
    public const int MaksymalnaDlugoscUwag = 1000;
    public const decimal MaksymalnaIlosc = 999_999_999.999m;

    private List<PozycjaSpisu> _pozycje = [];

    private SpisZNatury()
        : base(new SpisZNaturyId(Guid.AllBitsSet))
    {
    }

    private SpisZNatury(SpisZNaturyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Przyczyna { get; private set; } = string.Empty;

    public DateOnly DataSpisu { get; private set; }

    public int Rok { get; private set; }

    /// <summary>Imię i nazwisko właściciela zakładu (nazwa firmy) — § 21 ust. 2.</summary>
    public string Wlasciciel { get; private set; } = string.Empty;

    public StatusSpisuZNatury Status { get; private set; }

    public IReadOnlyList<PozycjaSpisu> Pozycje => _pozycje;

    /// <summary>Wskaźnik kosztów ubocznych zakupu (obj. 21), o który podwyższono ceny metod z flagą <see cref="MetodaWycenySpisu.StosujWskaznikKosztowUbocznych"/>.</summary>
    public decimal? WskaznikKosztowUbocznychProc { get; private set; }

    public decimal WartoscPozycji { get; private set; }

    /// <summary>Pomniejszenie z § 22 ust. 5 pkt 1 (zmniejszenie kosztów/zwiększenie przychodów z art. 22p dotyczące składników spisu).</summary>
    public decimal PomniejszenieArt22p { get; private set; }

    /// <summary>Pomniejszenie z § 22 ust. 5 pkt 2 (nieuregulowane zobowiązania, koszty niepotrącone — art. 22 ust. 4a/4b).</summary>
    public decimal PomniejszenieNieuregulowane { get; private set; }

    /// <summary>Wartość spisu do księgi i rozliczenia rocznego: wartość pozycji − pomniejszenia.</summary>
    public decimal WartoscSpisu { get; private set; }

    public string? Uwagi { get; private set; }

    public DateOnly? DataZakonczenia { get; private set; }

    public DateOnly? DataWyceny { get; private set; }

    /// <summary>Zapis księgi (bufor/zaksięgowany) z wartością spisu — § 22 ust. 6; <c>null</c> przed wpisaniem do księgi.</summary>
    public Guid? WpisKpirId { get; private set; }

    public DateTimeOffset UtworzonoO { get; private set; }

    public DateTimeOffset? ZatwierdzonoO { get; private set; }

    /// <summary>Liczba pozycji do klauzuli „Spis zakończono na pozycji …” (§ 21 ust. 2).</summary>
    public int OstatniaPozycja => _pozycje.Count;

    public static Result<SpisZNatury> Utworz(
        SpisZNaturyId id,
        TenantId tenantId,
        DaneSpisuZNatury dane,
        IReadOnlyList<PrzyczynaSpisuZNatury> przyczyny,
        IReadOnlyList<MetodaWycenySpisu> metody,
        DateTimeOffset teraz)
    {
        var spis = new SpisZNatury(id) { TenantId = tenantId, Status = StatusSpisuZNatury.Roboczy, UtworzonoO = teraz };
        var wynik = spis.Ustaw(dane, przyczyny, metody);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        spis.Raise(new SpisZNaturyUtworzony(tenantId.Value, id.Value));
        return spis;
    }

    public Result Zmien(DaneSpisuZNatury dane, IReadOnlyList<PrzyczynaSpisuZNatury> przyczyny, IReadOnlyList<MetodaWycenySpisu> metody)
    {
        var blad = SprawdzRoboczy();
        return blad is not null ? blad : Ustaw(dane, przyczyny, metody);
    }

    public Result MoznaUsunac() => SprawdzRoboczy() is { } blad ? blad : Result.Success();

    /// <summary>
    /// Zatwierdzenie: spis zakończony (<paramref name="dataZakonczenia"/> nie wcześniej niż data spisu i nie w przyszłości) i wyceniony najpóźniej
    /// w <paramref name="terminWycenyDni"/> dniach od zakończenia (§ 22 ust. 7; termin z reguły <c>kpir.spis_termin_wyceny_dni</c>).
    /// </summary>
    public Result Zatwierdz(DateOnly dataZakonczenia, DateOnly dataWyceny, int terminWycenyDni, DateOnly dzis, DateTimeOffset teraz)
    {
        var blad = SprawdzRoboczy();
        if (blad is not null)
        {
            return blad;
        }

        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        if (dataZakonczenia < DataSpisu)
        {
            bledy["dataZakonczenia"] = ["Data zakończenia spisu nie może być wcześniejsza niż data spisu."];
        }
        else if (dataZakonczenia > dzis)
        {
            bledy["dataZakonczenia"] = ["Data zakończenia spisu nie może być w przyszłości."];
        }

        if (dataWyceny < dataZakonczenia && !bledy.ContainsKey("dataZakonczenia"))
        {
            bledy["dataWyceny"] = ["Data wyceny nie może być wcześniejsza niż data zakończenia spisu."];
        }
        else if (dataWyceny > dzis)
        {
            bledy["dataWyceny"] = ["Data wyceny nie może być w przyszłości."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("kpir.spis_daty", "Daty zakończenia i wyceny spisu są niepoprawne.", bledy);
        }

        if (dataWyceny > dataZakonczenia.AddDays(terminWycenyDni))
        {
            return Error.BusinessRule(
                "kpir.spis_termin_wyceny", $"Wycena spisu jest po terminie {terminWycenyDni} dni od zakończenia spisu (§ 22 ust. 7 rozporządzenia).")
                .WithArgs(("dni", terminWycenyDni));
        }

        Status = StatusSpisuZNatury.Zatwierdzony;
        DataZakonczenia = dataZakonczenia;
        DataWyceny = dataWyceny;
        ZatwierdzonoO = teraz;
        Raise(new SpisZNaturyZatwierdzony(TenantId.Value, Id.Value, Rok, Przyczyna));
        return Result.Success();
    }

    /// <summary>Cofnięcie zatwierdzenia (poprawka spisu) — tylko dopóki wartość nie została wpisana do księgi.</summary>
    public Result Otworz()
    {
        if (Status != StatusSpisuZNatury.Zatwierdzony)
        {
            return Error.BusinessRule("kpir.spis_roboczy", "Spis jest w trakcie sporządzania.");
        }

        if (WpisKpirId is not null)
        {
            return Error.BusinessRule("kpir.spis_wpisany", "Wartość spisu jest już wpisana do księgi — usuń zapis z bufora albo użyj storna.");
        }

        Status = StatusSpisuZNatury.Roboczy;
        DataZakonczenia = null;
        DataWyceny = null;
        ZatwierdzonoO = null;
        return Result.Success();
    }

    /// <summary>Powiązanie spisu z zapisem księgi (wartość spisu wpisana do księgi wg § 22 ust. 6).</summary>
    public Result PowiazZWpisem(Guid wpisId)
    {
        if (Status != StatusSpisuZNatury.Zatwierdzony)
        {
            return Error.BusinessRule("kpir.spis_niezatwierdzony", "Do księgi wpisuje się tylko zatwierdzony spis.");
        }

        WpisKpirId = wpisId;
        Raise(new SpisZNaturyWpisanyDoKsiegi(TenantId.Value, Id.Value, wpisId));
        return Result.Success();
    }

    /// <summary>Uwolnienie powiązania, gdy zapis księgi z bufora został usunięty (spis można wpisać ponownie).</summary>
    public void ZwolnijWpis() => WpisKpirId = null;

    private Error? SprawdzRoboczy() => Status == StatusSpisuZNatury.Roboczy
        ? null
        : Error.BusinessRule("kpir.spis_zatwierdzony", "Zatwierdzony spis jest niezmienialny — otwórz go (jeśli nie wpisano go do księgi) albo sporządź nowy.");

    private static decimal Zaokragl(decimal wartosc) => Math.Round(wartosc, 2, MidpointRounding.AwayFromZero);

    private static bool Skala(decimal wartosc, int cyfry) => decimal.Round(wartosc, cyfry) == wartosc;

    private Result Ustaw(DaneSpisuZNatury d, IReadOnlyList<PrzyczynaSpisuZNatury> przyczyny, IReadOnlyList<MetodaWycenySpisu> metody)
    {
        ArgumentNullException.ThrowIfNull(d);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Blad(string pole, string komunikat) => bledy[pole] = bledy.TryGetValue(pole, out var b) ? [.. b, komunikat] : [komunikat];

        var przyczyna = d.Przyczyna?.Trim();
        if (string.IsNullOrEmpty(przyczyna) || przyczyny.All(p => p.Kod != przyczyna))
        {
            Blad("przyczyna", "Przyczyna spisu spoza słownika (§ 20 rozporządzenia).");
        }

        if (d.DataSpisu.Year is < 2000 or > 2200)
        {
            Blad("dataSpisu", "Data spisu: rok 2000–2200.");
        }

        var wlasciciel = d.Wlasciciel?.Trim();
        if (string.IsNullOrEmpty(wlasciciel) || wlasciciel.Length > MaksymalnaDlugoscWlasciciela)
        {
            Blad("wlasciciel", $"Podaj właściciela zakładu (najwyżej {MaksymalnaDlugoscWlasciciela} znaków).");
        }

        var uwagi = d.Uwagi?.Trim();
        if (uwagi is { Length: > MaksymalnaDlugoscUwag })
        {
            Blad("uwagi", $"Uwagi mogą mieć najwyżej {MaksymalnaDlugoscUwag} znaków.");
        }

        var wskaznik = d.WskaznikKosztowUbocznychProc;
        if (wskaznik is { } w && (w < 0 || w > 100 || !Skala(w, 2)))
        {
            Blad("wskaznikKosztowUbocznychProc", "Wskaźnik kosztów ubocznych: 0–100 z dokładnością do dwóch miejsc.");
        }

        var wejscie = d.Pozycje ?? [];
        if (wejscie.Count > MaksymalnaLiczbaPozycji)
        {
            Blad("pozycje", $"Spis może mieć najwyżej {MaksymalnaLiczbaPozycji} pozycji.");
            wejscie = [];
        }

        var pozycje = new List<PozycjaSpisu>(wejscie.Count);
        for (var i = 0; i < wejscie.Count; i++)
        {
            var pozycja = Pozycja(i + 1, wejscie[i], metody, wskaznik, (pole, tekst) => Blad($"pozycje[{i}].{pole}", tekst));
            if (pozycja is not null)
            {
                pozycje.Add(pozycja);
            }
        }

        var suma = pozycje.Sum(p => p.Wartosc);
        if (suma > 999_999_999_999.99m)
        {
            Blad("pozycje", "Łączna wartość spisu przekracza dopuszczalny zakres.");
        }

        foreach (var (pole, kwota) in new[] { ("pomniejszenieArt22p", d.PomniejszenieArt22p), ("pomniejszenieNieuregulowane", d.PomniejszenieNieuregulowane) })
        {
            if (kwota < 0 || !Skala(kwota, 2) || kwota > MaksymalnaKwota)
            {
                Blad(pole, "Pomniejszenie: kwota nieujemna z dokładnością do groszy.");
            }
        }

        if (d.PomniejszenieArt22p >= 0 && d.PomniejszenieNieuregulowane >= 0 && d.PomniejszenieArt22p + d.PomniejszenieNieuregulowane > suma)
        {
            Blad("pomniejszenieArt22p", "Pomniejszenia (§ 22 ust. 5) nie mogą przekraczać wartości pozycji spisu.");
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("kpir.spis_niepoprawny", "Spis z natury jest niezgodny z § 20–22 rozporządzenia.", bledy);
        }

        Przyczyna = przyczyna!;
        DataSpisu = d.DataSpisu;
        Rok = d.DataSpisu.Year;
        Wlasciciel = wlasciciel!;
        Uwagi = string.IsNullOrEmpty(uwagi) ? null : uwagi;
        WskaznikKosztowUbocznychProc = wskaznik;
        _pozycje = pozycje;
        WartoscPozycji = suma;
        PomniejszenieArt22p = d.PomniejszenieArt22p;
        PomniejszenieNieuregulowane = d.PomniejszenieNieuregulowane;
        WartoscSpisu = suma - d.PomniejszenieArt22p - d.PomniejszenieNieuregulowane;
        return Result.Success();
    }

    private const decimal MaksymalnaKwota = 999_999_999_999.99m;

    private static PozycjaSpisu? Pozycja(int lp, DanePozycjiSpisu p, IReadOnlyList<MetodaWycenySpisu> metody, decimal? wskaznik, Action<string, string> blad)
    {
        var poczatek = 0;
        void Zglos(string pole, string tekst)
        {
            poczatek++;
            blad(pole, tekst);
        }

        var opis = p.Opis?.Trim();
        if (string.IsNullOrEmpty(opis) || opis.Length > MaksymalnaDlugoscOpisu || opis.Any(char.IsControl))
        {
            Zglos("opis", $"Opis składnika: 1–{MaksymalnaDlugoscOpisu} znaków.");
        }

        var jm = p.JednostkaMiary?.Trim();
        if (string.IsNullOrEmpty(jm) || jm.Length > MaksymalnaDlugoscJednostki || jm.Any(char.IsControl))
        {
            Zglos("jednostkaMiary", $"Jednostka miary: 1–{MaksymalnaDlugoscJednostki} znaków.");
        }

        if (p.Ilosc <= 0 || p.Ilosc > MaksymalnaIlosc || !Skala(p.Ilosc, 3))
        {
            Zglos("ilosc", "Ilość: dodatnia, najwyżej trzy miejsca po przecinku.");
        }

        if (p.Obcy)
        {
            if (p.Cena is not null || p.MetodaWyceny is not null || p.CenaZakupu is not null || p.KosztMaterialow is not null)
            {
                Zglos("obcy", "Towar obcy nie podlega wycenie (§ 21 ust. 3) — bez ceny i metody wyceny.");
            }

            var wlasciciel = p.Wlasciciel?.Trim();
            if (string.IsNullOrEmpty(wlasciciel) || wlasciciel.Length > MaksymalnaDlugoscWlasciciela)
            {
                Zglos("wlasciciel", "Towar obcy: podaj, czyją stanowi własność.");
            }

            return poczatek > 0
                ? null
                : new PozycjaSpisu(lp, opis!, jm!, p.Ilosc, null, null, 0m, true, wlasciciel, p.PozaZakladem, null, null, null);
        }

        if (!string.IsNullOrWhiteSpace(p.Wlasciciel))
        {
            Zglos("wlasciciel", "Właściciela podaje się tylko dla towarów obcych.");
        }

        var metoda = metody.FirstOrDefault(m => m.Kod == p.MetodaWyceny?.Trim());
        if (metoda is null)
        {
            Zglos("metodaWyceny", "Metoda wyceny spoza słownika (§ 22 rozporządzenia).");
        }

        if (p.Cena is not { } cena || cena < 0 || cena > MaksymalnaKwota || !Skala(cena, 2))
        {
            Zglos("cena", "Cena jednostkowa w złotych i groszach (nieujemna).");
        }

        if (p.CenaZakupu is { } zakup && (zakup < 0 || zakup > MaksymalnaKwota || !Skala(zakup, 2)))
        {
            Zglos("cenaZakupu", "Cena zakupu w złotych i groszach (nieujemna).");
        }

        if (p.KosztMaterialow is { } materialy && (materialy < 0 || materialy > MaksymalnaKwota || !Skala(materialy, 2)))
        {
            Zglos("kosztMaterialow", "Koszt materiałów w złotych i groszach (nieujemny).");
        }

        if (poczatek > 0 || metoda is null)
        {
            return null;
        }

        var cenaWyceny = metoda.StosujWskaznikKosztowUbocznych && wskaznik is > 0 ? Zaokragl(p.Cena!.Value * (1 + wskaznik.Value / 100m)) : p.Cena!.Value;
        var wartosc = Zaokragl(p.Ilosc * cenaWyceny);

        if (metoda.WymagaCenyZakupu)
        {
            if (p.CenaZakupu is not { } zakupWymagany)
            {
                Zglos("cenaZakupu", "Wycena niższa od ceny zakupu: uwidocznij jednostkową cenę zakupu (§ 22 ust. 8).");
            }
            else if (cenaWyceny >= zakupWymagany)
            {
                Zglos("cena", "Cena rynkowa musi być niższa od ceny zakupu (§ 22 ust. 1) — w przeciwnym razie wyceń wg ceny zakupu.");
            }
        }

        if (metoda.WymagaKosztuMaterialow)
        {
            if (p.KosztMaterialow is not { } koszt)
            {
                Zglos("kosztMaterialow", "Produkcja niezakończona: podaj koszt materiałów bezpośrednich (§ 22 ust. 3).");
            }
            else if (wartosc < koszt)
            {
                Zglos("cena", "Wartość produkcji niezakończonej nie może być mniejsza od kosztów materiałów bezpośrednich (§ 22 ust. 3).");
            }
        }

        return poczatek > 0
            ? null
            : new PozycjaSpisu(lp, opis!, jm!, p.Ilosc, p.Cena, cenaWyceny, wartosc, false, null, p.PozaZakladem, metoda.Kod, p.CenaZakupu, p.KosztMaterialow);
    }
}
