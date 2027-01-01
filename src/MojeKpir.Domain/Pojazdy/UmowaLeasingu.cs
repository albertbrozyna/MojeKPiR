using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Pojazdy;

/// <summary>
/// Warunki z umowy leasingu operacyjnego; kwoty netto. <paramref name="Rata"/> to równa rata miesięczna: część kapitałowa razem z odsetkową. <paramref name="StawkaVatProc"/> — VAT
/// doliczany do każdej opłaty.
/// </summary>
public sealed record UmowaLeasingu(
    string Numer, string Finansujacy, DateOnly DataOdbioru, decimal WartoscNetto, decimal OplataWstepna, decimal Rata, int LiczbaRat, DateOnly PierwszaRata, decimal Wykup, decimal StawkaVatProc)
{
    public const int MaksymalnaDlugoscNumeru = 60;
    public const int MaksymalnaDlugoscFinansujacego = 200;
    public const int MaksymalnaLiczbaRat = 240;

    /// <summary>Oprocentowanie, powyżej którego warunki uznajemy za pomyłkę (100% rocznie).</summary>
    private const decimal MaksymalnaStopaMiesieczna = 1m / 12m;

    private const int KrokiStopy = 60;

    public decimal SumaOplat => OplataWstepna + (Rata * LiczbaRat) + Wykup;

    public decimal Odsetki => SumaOplat - WartoscNetto;

    public DateOnly OstatniaRata => PierwszaRata.AddMonths(LiczbaRat - 1);

    /// <summary>Oprocentowanie roczne wynikające z rat i wykupu, w procentach.</summary>
    public decimal OprocentowanieProc => decimal.Round(Stopa() * 1200m, 2, MidpointRounding.AwayFromZero);

    private decimal Kapital => WartoscNetto - OplataWstepna;

    public Result Sprawdz()
    {
        var bledy = new Dictionary<string, string[]>();
        Tekst(Numer, MaksymalnaDlugoscNumeru, "numer", "Podaj numer umowy", bledy);
        Tekst(Finansujacy, MaksymalnaDlugoscFinansujacego, "finansujacy", "Podaj nazwę firmy leasingowej", bledy);
        foreach (var (pole, kwota, minimum) in new[] { ("wartoscNetto", WartoscNetto, 0.01m), ("oplataWstepna", OplataWstepna, 0m), ("rata", Rata, 0.01m), ("wykup", Wykup, 0m) })
        {
            if (kwota < minimum || kwota > Pojazd.MaksymalnaKwota || decimal.Round(kwota, 2) != kwota)
            {
                bledy[pole] = [$"Kwota od {minimum} do {Pojazd.MaksymalnaKwota}, z dokładnością do grosza."];
            }
        }

        if (LiczbaRat is < 1 or > MaksymalnaLiczbaRat)
        {
            bledy["liczbaRat"] = [$"Liczba rat: od 1 do {MaksymalnaLiczbaRat}."];
        }

        if (StawkaVatProc is < 0m or > 100m)
        {
            bledy["stawkaVatProc"] = ["Stawka VAT: od 0 do 100%."];
        }

        if (PierwszaRata < DataOdbioru)
        {
            bledy["pierwszaRata"] = ["Pierwsza rata nie może poprzedzać odbioru samochodu."];
        }

        if (bledy.Count == 0 && OplataWstepna + Wykup >= WartoscNetto)
        {
            bledy["oplataWstepna"] = ["Opłata wstępna razem z wykupem musi być niższa niż wartość samochodu."];
        }

        if (bledy.Count == 0 && Odsetki < 0m)
        {
            bledy["rata"] = ["Opłaty razem z wykupem są niższe niż wartość samochodu, a wtedy raty nie są kosztem na zasadach leasingu (art. 23b ust. 1 pkt 3 ustawy o PIT)."];
        }

        if (bledy.Count == 0 && WartoscObecna(MaksymalnaStopaMiesieczna) > Kapital)
        {
            bledy["rata"] = ["Z podanych kwot wychodzi oprocentowanie ponad 100% rocznie. Sprawdź wartość, ratę i liczbę rat."];
        }

        return bledy.Count > 0 ? Error.Validation("pojazd.leasing_niepoprawny", "Warunki umowy leasingu są niepoprawne.", bledy) : Result.Success();
    }

    /// <summary>
    /// Opłaty w kolejności terminów. Rata jest stała, a podział na kapitał i odsetki wynika z oprocentowania zaszytego w umowie; suma części kapitałowych, opłaty wstępnej
    /// i wykupu to dokładnie wartość samochodu.
    /// </summary>
    public IReadOnlyList<OplataLeasingu> Harmonogram()
    {
        var wynik = new List<OplataLeasingu>(LiczbaRat + 2);
        if (OplataWstepna > 0m)
        {
            wynik.Add(new OplataLeasingu(RodzajOplatyLeasingu.Wstepna, 0, DataOdbioru, OplataWstepna, 0m));
        }

        var stopa = Stopa();
        var (saldo, splacono) = (Kapital, 0m);
        for (var i = 1; i <= LiczbaRat; i++)
        {
            saldo -= Rata - (saldo * stopa);
            var razem = i == LiczbaRat ? Kapital - Wykup : Math.Min(decimal.Round(Kapital - saldo, 2, MidpointRounding.AwayFromZero), splacono + Rata);
            wynik.Add(new OplataLeasingu(RodzajOplatyLeasingu.Rata, i, PierwszaRata.AddMonths(i - 1), razem - splacono, Rata - (razem - splacono)));
            splacono = razem;
        }

        if (Wykup > 0m)
        {
            wynik.Add(new OplataLeasingu(RodzajOplatyLeasingu.Wykup, 0, OstatniaRata, Wykup, 0m));
        }

        return wynik;
    }

    /// <summary>Stopa miesięczna, przy której dzisiejsza wartość rat i wykupu równa się finansowanej kwocie (bisekcja).</summary>
    private decimal Stopa()
    {
        var (dol, gora) = (0m, MaksymalnaStopaMiesieczna);
        if (Odsetki <= 0m)
        {
            return 0m;
        }

        for (var i = 0; i < KrokiStopy; i++)
        {
            var srodek = (dol + gora) / 2m;
            (dol, gora) = WartoscObecna(srodek) > Kapital ? (srodek, gora) : (dol, srodek);
        }

        return dol;
    }

    private decimal WartoscObecna(decimal stopa)
    {
        var (suma, dyskonto) = (0m, 1m);
        for (var i = 0; i < LiczbaRat; i++)
        {
            dyskonto /= 1m + stopa;
            suma += Rata * dyskonto;
        }

        return suma + (Wykup * dyskonto);
    }

    private static void Tekst(string? wartosc, int maks, string pole, string komunikat, Dictionary<string, string[]> bledy)
    {
        if (string.IsNullOrWhiteSpace(wartosc) || wartosc.Length > maks)
        {
            bledy[pole] = [$"{komunikat} (do {maks} znaków)."];
        }
    }
}

public enum RodzajOplatyLeasingu
{
    Wstepna = 1,
    Rata = 2,
    Wykup = 3,
}

/// <summary>Opłata netto; <paramref name="Kapital"/> to część spłacająca wartość samochodu (art. 23 ust. 5c ustawy o PIT).</summary>
public sealed record OplataLeasingu(RodzajOplatyLeasingu Rodzaj, int Nr, DateOnly Termin, decimal Kapital, decimal Odsetki)
{
    public decimal Netto => Kapital + Odsetki;
}
