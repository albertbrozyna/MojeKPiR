using System.Globalization;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Wydruki;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Dokumenty.Wydruki;

/// <summary>Dane faktury przyjętej w KSeF; <paramref name="Testowe"/> — nazwa środowiska innego niż produkcja (numer bez skutków prawnych).</summary>
public sealed record KsefNaWydruku(
    string? Numer, DateOnly? DataNadania, string AdresWeryfikacji, byte[] KodQr, string? Testowe, string? AdresCertyfikatu = null, byte[]? KodCertyfikatu = null);

/// <summary>Wszystko, z czego sekcje budują wydruk; teksty przez <see cref="T"/> w języku dokumentu, a nie użytkownika.</summary>
public sealed record KontekstWydrukuFaktury(FakturaDto Faktura, ITranslator T, WygladWydruku Wyglad)
{
    public string NazwaTypu { get; init; } = string.Empty;

    /// <summary>Dzień wystawienia duplikatu; <c>null</c> — zwykły wydruk.</summary>
    public DateOnly? Duplikat { get; init; }

    public byte[]? Logo { get; init; }

    public RachunekFirmyDto? Rachunek { get; init; }

    /// <summary>Firma rozlicza VAT metodą kasową w dniu wystawienia (art. 106e ust. 1 pkt 16).</summary>
    public bool MetodaKasowa { get; init; }

    /// <summary>Transakcja wymaga numeru VAT-UE — numer sprzedawcy poprzedza kod PL (art. 106e ust. 1 pkt 24 lit. a).</summary>
    public bool NumerSprzedawcyUe { get; init; }

    public KsefNaWydruku? Ksef { get; init; }

    public IReadOnlyList<PoleWydruku> PolaWlasne { get; init; } = [];

    public IReadOnlyList<IKolumnaPozycjiFaktury> Kolumny { get; init; } = [];

    public bool OdBrutto => Faktura.MetodaLiczenia == nameof(MetodaLiczeniaFaktury.OdBrutto);

    /// <summary>Data w zapisie ISO — jednoznaczna w każdym języku.</summary>
    public static string Data(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public string Kwota(decimal kwota) => kwota.ToString("N2", T.Culture);

    public string KwotaZWaluta(decimal kwota, string? waluta = null) => $"{Kwota(kwota)} {waluta ?? Faktura.Waluta}";

    public string Liczba(decimal liczba) => liczba.ToString("#,##0.######", T.Culture);

    public string Cena(decimal cena) => cena.ToString("#,##0.00######", T.Culture);

    public string Stawka(string kod) => T.T($"wydruk.stawka.{kod}") is { } s && s != $"wydruk.stawka.{kod}" ? s : T.T($"faktura.stawka.{kod}");
}

/// <summary>Sekcja wydruku faktury. Nowa sekcja = nowa klasa (także w pluginie); kolejność i widoczność ustawia firma.</summary>
public interface ISekcjaWydrukuFaktury
{
    string Kod { get; }

    int Kolejnosc { get; }

    /// <summary>Treść wymagana przepisami — nie da się jej wyłączyć w ustawieniach.</summary>
    bool Wymagana { get; }

    /// <summary>Bloki sekcji; pusta lista, gdy dokument nie ma tych danych.</summary>
    IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k);
}

/// <summary>Kolumna tabeli pozycji. Nowa kolumna = nowa klasa.</summary>
public interface IKolumnaPozycjiFaktury
{
    string Kod { get; }

    int Kolejnosc { get; }

    bool Wymagana { get; }

    float Waga { get; }

    bool DoPrawej { get; }

    string Naglowek(KontekstWydrukuFaktury k);

    string Wartosc(PozycjaFakturyDto p, KontekstWydrukuFaktury k);
}

/// <summary>Prosta kolumna z funkcji — wspólna podstawa kolumn wbudowanych.</summary>
internal abstract class KolumnaPozycji(string kod, int kolejnosc, bool wymagana, float waga, bool doPrawej, Func<PozycjaFakturyDto, KontekstWydrukuFaktury, string> wartosc)
    : IKolumnaPozycjiFaktury
{
    public string Kod => kod;

    public int Kolejnosc => kolejnosc;

    public bool Wymagana => wymagana;

    public float Waga => waga;

    public bool DoPrawej => doPrawej;

    public virtual string Naglowek(KontekstWydrukuFaktury k) => k.T.T($"wydruk.kolumna.{kod}");

    public string Wartosc(PozycjaFakturyDto p, KontekstWydrukuFaktury k) => wartosc(p, k);
}

// Nazwa, miara i ilość, cena, wartość i stawka są wymagane (art. 106e ust. 1 pkt 7-12, przy liczeniu od brutto także ust. 7-9).
internal sealed class KolumnaLp() : KolumnaPozycji("lp", 10, false, 0.65f, false, (p, _) => p.Lp.ToString(CultureInfo.InvariantCulture));

internal sealed class KolumnaNazwa() : KolumnaPozycji("nazwa", 20, true, 4f, false, (p, _) => p.Nazwa);

internal sealed class KolumnaPkwiu() : KolumnaPozycji("pkwiu", 30, false, 1.3f, false, (p, _) => p.Pkwiu ?? string.Empty);

internal sealed class KolumnaCn() : KolumnaPozycji("cn", 35, false, 1.3f, false, (p, _) => p.Cn ?? string.Empty);

internal sealed class KolumnaIlosc() : KolumnaPozycji("ilosc", 40, true, 1f, true, (p, k) => k.Liczba(p.Ilosc));

internal sealed class KolumnaJednostka() : KolumnaPozycji("jednostka", 50, true, 0.8f, false, (p, _) => p.Jednostka ?? string.Empty);

internal sealed class KolumnaCena() : KolumnaPozycji("cena", 60, true, 1.4f, true, (p, k) => k.Cena(p.CenaJednostkowa))
{
    public override string Naglowek(KontekstWydrukuFaktury k) => k.T.T(k.OdBrutto ? "wydruk.kolumna.cena_brutto" : "wydruk.kolumna.cena_netto");
}

internal sealed class KolumnaStawka() : KolumnaPozycji("stawka", 70, true, 1.3f, true, (p, k) => k.Stawka(p.StawkaVat));

internal sealed class KolumnaWartosc() : KolumnaPozycji("wartosc", 80, true, 1.5f, true, (p, k) => k.Kwota(p.Wartosc))
{
    public override string Naglowek(KontekstWydrukuFaktury k) => k.T.T(k.OdBrutto ? "wydruk.kolumna.wartosc_brutto" : "wydruk.kolumna.wartosc_netto");
}

internal sealed class KolumnaVat() : KolumnaPozycji("vat", 90, false, 1.3f, true, (p, k) => p.KwotaVat is { } v ? k.Kwota(v) : string.Empty);

internal sealed class SekcjaNaglowek : ISekcjaWydrukuFaktury
{
    public string Kod => "naglowek";

    public int Kolejnosc => 10;

    public bool Wymagana => true;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var f = k.Faktura;
        var dopisek = f.Szkic ? k.T.T("wydruk.szkic")
            : k.Duplikat is { } d ? k.T.T("wydruk.duplikat", KontekstWydrukuFaktury.Data(d))
            : f.Rodzaj == nameof(RodzajFaktury.Proforma) ? k.T.T("wydruk.proforma")
            : null;
        yield return new BlokNaglowka($"{k.NazwaTypu} {f.Numer}".Trim(), dopisek, k.Logo);
        List<PoleWydruku> pola = [new(k.T.T("faktura.pole.data_wystawienia"), KontekstWydrukuFaktury.Data(f.DataWystawienia))];
        if (f.DataSprzedazy is { } s)
        {
            pola.Add(new(k.T.T(f.Rodzaj == nameof(RodzajFaktury.Zaliczkowa) ? "wydruk.data_zaplaty" : "faktura.pole.data_sprzedazy"), KontekstWydrukuFaktury.Data(s)));
        }

        yield return new BlokPol(pola);
    }
}

internal sealed class SekcjaStrony : ISekcjaWydrukuFaktury
{
    public string Kod => "strony";

    public int Kolejnosc => 20;

    public bool Wymagana => true;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        List<KolumnaTekstu> strony = [];
        var sprzedawca = k.Faktura.Sprzedawca;
        Dodaj("wydruk.sprzedawca", k.NumerSprzedawcyUe && sprzedawca?.Nip is { Length: > 0 } nip && char.IsAsciiDigit(nip[0]) ? sprzedawca with { Nip = $"PL{nip}" } : sprzedawca);
        Dodaj("faktura.pole.nabywca", k.Faktura.Nabywca);
        if (k.Faktura.Korekta?.NabywcaPrzed is { } przed && przed != k.Faktura.Nabywca)
        {
            Dodaj("wydruk.nabywca_przed", przed);
        }

        return [new BlokKolumn(strony)];

        void Dodaj(string etykieta, StronaFakturyDto? s)
        {
            string?[] linie = s is null ? ["—"] : [s.Nazwa, s.AdresL1, s.AdresL2, s.KodKraju == "PL" ? null : s.KodKraju, s.Nip is null ? null : $"{k.T.T("wydruk.nip")} {s.Nip}"];
            strony.Add(new(k.T.T(etykieta), [.. linie.OfType<string>().Where(l => l.Length > 0)]));
        }
    }
}

internal sealed class SekcjaKorekta : ISekcjaWydrukuFaktury
{
    public string Kod => "korekta";

    public int Kolejnosc => 30;

    public bool Wymagana => true;

    /// <summary>Elementy faktury korygującej: art. 106j ust. 2 i 2a.</summary>
    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        if (k.Faktura.Korekta is not { } o)
        {
            yield break;
        }

        List<PoleWydruku> pola =
        [
            new(k.T.T("wydruk.korygowana"), o.KorygowanyNumer),
            new(k.T.T("wydruk.korygowana_z_dnia"), KontekstWydrukuFaktury.Data(o.KorygowanaDataWystawienia)),
        ];
        if (o.KorygowanaDataSprzedazy is { } s)
        {
            pola.Add(new(k.T.T("wydruk.korygowana_sprzedaz"), KontekstWydrukuFaktury.Data(s)));
        }

        if (o.KorygowanyNumerKsef is { } ksef)
        {
            pola.Add(new(k.T.T("wydruk.korygowana_ksef"), ksef));
        }

        if (o.PrzyczynaKod is { } kod)
        {
            pola.Add(new(k.T.T("faktura.pole.przyczyna_korekty"), k.T.T($"faktura.przyczyna_korekty.{kod}") + (o.PrzyczynaOpis is { } opis ? $" — {opis}" : string.Empty)));
        }

        yield return new BlokPol(pola);
        yield return SekcjaPozycje.Tabela(k, k.T.T("wydruk.przed_korekta"), o.PozycjePrzed);
        yield return SekcjaPodsumowanie.Tabela(k, k.T.T("wydruk.podsumowanie_przed"), o.PodsumowaniePrzed, k.Faktura.Waluta);
    }
}

internal sealed class SekcjaPozycje : ISekcjaWydrukuFaktury
{
    public string Kod => "pozycje";

    public int Kolejnosc => 40;

    public bool Wymagana => true;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var tytul = k.Faktura.Korekta is not null ? "wydruk.po_korekcie" : k.Faktura.Zamowienie is not null ? "wydruk.zamowienie" : null;
        yield return Tabela(k, tytul is null ? null : k.T.T(tytul), k.Faktura.Pozycje);
    }

    /// <summary>Kolumna opcjonalna bez żadnej wartości (np. PKWiU, którego nikt nie wpisał) nie zajmuje miejsca na wydruku.</summary>
    internal static BlokTabeli Tabela(KontekstWydrukuFaktury k, string? tytul, IReadOnlyList<PozycjaFakturyDto> pozycje)
    {
        var kolumny = k.Kolumny
            .Select(c => (Kolumna: c, Wartosci: pozycje.Select(p => c.Wartosc(p, k)).ToList()))
            .Where(c => c.Kolumna.Wymagana || c.Wartosci.Exists(w => w.Length > 0))
            .ToList();
        return new(
            tytul,
            [.. kolumny.Select(c => new KolumnaWydruku(c.Kolumna.Naglowek(k), c.Kolumna.Waga, c.Kolumna.DoPrawej))],
            [.. pozycje.Select((_, i) => (IReadOnlyList<string>)[.. kolumny.Select(c => c.Wartosci[i])])]);
    }
}

internal sealed class SekcjaZaliczki : ISekcjaWydrukuFaktury
{
    public string Kod => "zaliczki";

    public int Kolejnosc => 50;

    public bool Wymagana => true;

    /// <summary>Wartość zamówienia i numery wcześniejszych faktur zaliczkowych (art. 106f ust. 1 pkt 4, ust. 3–4).</summary>
    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        if (k.Faktura.Zamowienie is not { } z)
        {
            yield break;
        }

        yield return new BlokPol([new(k.T.T("wydruk.wartosc_zamowienia"), k.KwotaZWaluta(z.WartoscBrutto))]);
        if (z.Zaliczki.Count > 0)
        {
            yield return new BlokTabeli(
                k.T.T("wydruk.wczesniejsze_zaliczki"),
                [
                    new(k.T.T("faktura.pole.numer"), 2.5f), new(k.T.T("faktura.pole.data_wystawienia"), 1.5f), new(k.T.T("faktura.pole.netto"), 1.3f, true),
                    new(k.T.T("faktura.pole.vat"), 1.3f, true), new(k.T.T("faktura.pole.brutto"), 1.3f, true),
                ],
                [.. z.Zaliczki.Select(p => (IReadOnlyList<string>)
                    [p.NumerKsef is null ? p.Numer : $"{p.Numer} (KSeF {p.NumerKsef})", KontekstWydrukuFaktury.Data(p.DataWystawienia), k.Kwota(p.Netto), k.Kwota(p.Vat), k.Kwota(p.Brutto)])]);
        }
    }
}

internal sealed class SekcjaPodsumowanie : ISekcjaWydrukuFaktury
{
    public string Kod => "podsumowanie";

    public int Kolejnosc => 60;

    public bool Wymagana => true;

    /// <summary>Sumy per stawka i należność ogółem (art. 106e ust. 1 pkt 13–15); kwoty podatku faktury walutowej także w złotych (ust. 11).</summary>
    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var f = k.Faktura;
        var tytul = f.Korekta is not null ? "wydruk.kwota_korekty" : f.Zamowienie is not null && f.Rodzaj == nameof(RodzajFaktury.Zaliczkowa) ? "wydruk.otrzymana_zaplata" : "wydruk.podsumowanie";
        yield return Tabela(k, k.T.T(tytul), f.Podsumowanie, f.Waluta);
        if (f.PodsumowaniePln is { } pln && f.Waluta != Faktura.WalutaKrajowa)
        {
            yield return Tabela(k, k.T.T("wydruk.podsumowanie_pln"), pln, Faktura.WalutaKrajowa);
            if (f.Kurs is { } kurs)
            {
                var opis = $"1 {f.Waluta} = {kurs.Kurs.ToString("0.0000##", k.T.Culture)} PLN";
                yield return new BlokTekstu(null, kurs.NumerTabeli is { } nr && kurs.DataTabeli is { } dzien ? $"{opis} ({k.T.T("wydruk.tabela_nbp", nr, KontekstWydrukuFaktury.Data(dzien))})" : opis);
            }
        }
    }

    internal static BlokTabeli Tabela(KontekstWydrukuFaktury k, string tytul, IReadOnlyList<SumaStawkiDto> sumy, string waluta) => new(
        $"{tytul} ({waluta})",
        [
            new(k.T.T("wydruk.kolumna.stawka"), 2f), new(k.T.T("faktura.pole.netto"), 1.5f, true), new(k.T.T("faktura.pole.vat"), 1.5f, true),
            new(k.T.T("faktura.pole.brutto"), 1.5f, true),
        ],
        [.. sumy.Select(s => (IReadOnlyList<string>)[k.Stawka(s.StawkaVat), k.Kwota(s.Netto), k.Kwota(s.Vat), k.Kwota(s.Brutto)])],
        [k.T.T("wydruk.razem"), k.Kwota(sumy.Sum(s => s.Netto)), k.Kwota(sumy.Sum(s => s.Vat)), k.Kwota(sumy.Sum(s => s.Brutto))]);
}

internal sealed class SekcjaAdnotacje : ISekcjaWydrukuFaktury
{
    // Wyrazy przytoczone z ustawy (art. 106e ust. 1 pkt 16 i 18a) — drukowane po polsku niezależnie od języka dokumentu.
    private const string MetodaKasowa = "metoda kasowa";
    private const string PodzielonaPlatnosc = "mechanizm podzielonej płatności";

    public string Kod => "adnotacje";

    public int Kolejnosc => 70;

    public bool Wymagana => true;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var f = k.Faktura;
        List<string> wyrazy = [.. f.Adnotacje];
        if (k.MetodaKasowa && f.Rodzaj != nameof(RodzajFaktury.Proforma))
        {
            wyrazy.Add(MetodaKasowa);
        }

        if (f.MechanizmPodzielonejPlatnosci)
        {
            wyrazy.Add(PodzielonaPlatnosc);
        }

        if (wyrazy.Count > 0)
        {
            yield return new BlokTekstu(null, string.Join(", ", wyrazy), Wyrozniony: true);
        }

        if (f.PodstawaZwolnienia is { } podstawa)
        {
            yield return new BlokTekstu(null, $"{k.T.T("faktura.pole.podstawa_zwolnienia")}: {podstawa}");
        }
    }
}

internal sealed class SekcjaPlatnosc : ISekcjaWydrukuFaktury
{
    public string Kod => "platnosc";

    public int Kolejnosc => 80;

    public bool Wymagana => false;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var f = k.Faktura;
        var zaplacona = f.Rodzaj == nameof(RodzajFaktury.Zaliczkowa) && f.Korekta is null;
        List<PoleWydruku> pola =
        [
            new(k.T.T(zaplacona ? "wydruk.zaplacono" : f.BruttoRazem < 0m ? "wydruk.do_zwrotu" : "wydruk.do_zaplaty"), k.KwotaZWaluta(Math.Abs(f.BruttoRazem)), true),
        ];
        if (!zaplacona && f.BruttoRazem > 0m)
        {
            if (f.TerminPlatnosci is { } termin)
            {
                pola.Add(new(k.T.T("faktura.pole.termin_platnosci"), KontekstWydrukuFaktury.Data(termin)));
            }

            if (k.Rachunek is { } r)
            {
                pola.Add(new(k.T.T("wydruk.rachunek"), string.Join(' ', r.Iban.Chunk(4).Select(c => new string(c)))));
                if (r.NazwaBanku is { Length: > 0 } bank)
                {
                    pola.Add(new(k.T.T("wydruk.bank"), bank));
                }
            }
        }

        yield return new BlokPol(pola);
    }
}

internal sealed class SekcjaUwagi : ISekcjaWydrukuFaktury
{
    public string Kod => "uwagi";

    public int Kolejnosc => 90;

    public bool Wymagana => false;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        return k.Faktura.Uwagi is { Length: > 0 } u ? [new BlokTekstu(k.T.T("faktura.pole.uwagi"), u)] : [];
    }
}

internal sealed class SekcjaPolaWlasne : ISekcjaWydrukuFaktury
{
    public string Kod => "pola-wlasne";

    public int Kolejnosc => 100;

    public bool Wymagana => false;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        return k.PolaWlasne.Count > 0 ? [new BlokPol(k.PolaWlasne)] : [];
    }
}

/// <summary>Numer KSeF i kod QR do weryfikacji faktury — obowiązkowe na fakturze wydawanej poza KSeF (art. 106gb ust. 5 ustawy o VAT, V-26).</summary>
internal sealed class SekcjaKsef : ISekcjaWydrukuFaktury
{
    public string Kod => "ksef";

    public int Kolejnosc => 95;

    public bool Wymagana => true;

    public IEnumerable<BlokWydruku> Buduj(KontekstWydrukuFaktury k)
    {
        ArgumentNullException.ThrowIfNull(k);
        if (k.Ksef is not { } n)
        {
            yield break;
        }

        var testowe = n.Testowe is { } s ? k.T.T("wydruk.ksef.testowe", s) : null;
        if (n is { Numer: { } numer, DataNadania: { } nadano })
        {
            yield return new BlokKoduQr(
                k.T.T("wydruk.ksef.tytul"), n.KodQr, numer,
                [new(k.T.T("wydruk.ksef.numer"), numer), new(k.T.T("wydruk.ksef.data"), KontekstWydrukuFaktury.Data(nadano)), new(k.T.T("wydruk.ksef.adres"), n.AdresWeryfikacji)],
                testowe);
            yield break;
        }

        // Napisy pod kodami określa dokumentacja KSeF — nie tłumaczymy ich.
        yield return new BlokKoduQr(
            k.T.T("wydruk.ksef.tytul_offline"), n.KodQr, Ksef.KodCertyfikatu.PodpisPodKodemFaktury, [new(k.T.T("wydruk.ksef.adres"), n.AdresWeryfikacji)], testowe);
        if (n is { AdresCertyfikatu: { } certyfikat, KodCertyfikatu: { } kod })
        {
            yield return new BlokKoduQr(
                k.T.T("wydruk.ksef.tytul_certyfikat"), kod, Ksef.KodCertyfikatu.PodpisPodKodemCertyfikatu, [new(k.T.T("wydruk.ksef.adres"), certyfikat)]);
        }
    }
}

/// <summary>Zarejestrowane sekcje i kolumny oraz ich wybór wg ustawień firmy.</summary>
public sealed class RejestrWydrukuFaktury(IEnumerable<ISekcjaWydrukuFaktury> sekcje, IEnumerable<IKolumnaPozycjiFaktury> kolumny)
{
    public IReadOnlyList<ISekcjaWydrukuFaktury> Sekcje { get; } = [.. sekcje.OrderBy(s => s.Kolejnosc)];

    public IReadOnlyList<IKolumnaPozycjiFaktury> Kolumny { get; } = [.. kolumny.OrderBy(k => k.Kolejnosc)];

    /// <summary>
    /// Elementy w kolejności z ustawień. Nieznane kody (np. po odinstalowaniu pluginu) są pomijane, a brakujący element wymagany wraca na swoje miejsce domyślne —
    /// zapisane ustawienia nigdy nie wytną treści, której wymagają przepisy.
    /// </summary>
    internal static IReadOnlyList<T> Wybierz<T>(IReadOnlyList<T> wszystkie, IReadOnlyList<string>? kody, Func<T, string> kod, Func<T, bool> wymagany)
    {
        if (kody is null)
        {
            return wszystkie;
        }

        List<T> wynik = [.. kody.Distinct(StringComparer.Ordinal).Select(x => wszystkie.FirstOrDefault(e => kod(e) == x)).OfType<T>()];
        for (var i = 0; i < wszystkie.Count; i++)
        {
            if (wymagany(wszystkie[i]) && !wynik.Contains(wszystkie[i]))
            {
                wynik.Insert(Math.Min(i, wynik.Count), wszystkie[i]);
            }
        }

        return wynik;
    }

    public Wydruk Zbuduj(KontekstWydrukuFaktury k, DateTimeOffset data)
    {
        ArgumentNullException.ThrowIfNull(k);
        k = k with { Kolumny = Wybierz(Kolumny, k.Wyglad.Kolumny, c => c.Kod, c => c.Wymagana) };
        return new Wydruk(
            $"{k.NazwaTypu} {k.Faktura.Numer}".Trim(), k.T.Language, k.Wyglad.Kolor ?? Wydruk.KolorDomyslny, data,
            [.. Wybierz(Sekcje, k.Wyglad.Sekcje, s => s.Kod, s => s.Wymagana).SelectMany(s => s.Buduj(k))],
            k.T.Label(k.Wyglad.Stopka), k.T.T("wydruk.strona"));
    }
}
