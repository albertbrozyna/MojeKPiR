using System.Text;
using MojeKpir.Application.Przelewy;

namespace MojeKpir.Application.UnitTests.Przelewy;

/// <summary>Pliki wzorcowe Elixir-O (budowa wg dokumentacji banków, docs/ZRODLA.md V-19) i odporność na dane, które próbują zmienić budowę pliku.</summary>
public sealed class FormatyElixirTests
{
    private static readonly StronaPrzelewu Nadawca = new("ACME Żółć sp. z o.o.", "ul. Długa 5/7", "00-001 Warszawa", "61109010140000071219812874");
    private static readonly StronaPrzelewu Odbiorca = new("Dostawca Łódź SA", "ul. Krótka 1", "90-001 Łódź", "27114020040000300201355387");
    private static readonly DateOnly Dzien = new(2026, 12, 28);
    private static readonly ElixirOFormat Podstawowy = new();

    static FormatyElixirTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static PrzelewDoPliku P(TrescPrzelewu tresc, decimal kwota = 1234.56m, StronaPrzelewu? odbiorca = null) => new(1, Nadawca, odbiorca ?? Odbiorca, kwota, Dzien, tresc);

    private static string Tekst(IFormatPaczkiPrzelewow f, params PrzelewDoPliku[] przelewy)
    {
        var wynik = f.Zapisz(przelewy);
        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? wynik.Error.Code : null);
        return Encoding.GetEncoding(f is ElixirOFormat or ElixirOMillenniumFormat ? 852 : 1250).GetString(wynik.Value);
    }

    /// <summary>Rozbiera wiersz tak, jak zrobiłby to bank: przecinek poza cudzysłowem rozdziela pola.</summary>
    private static List<string> Pola(string wiersz)
    {
        var (pola, pole, cudzyslow) = (new List<string>(), new StringBuilder(), false);
        foreach (var c in wiersz)
        {
            if (c == '"')
            {
                cudzyslow = !cudzyslow;
            }
            else if (c == ',' && !cudzyslow)
            {
                pola.Add(pole.ToString());
                pole.Clear();
            }
            else
            {
                pole.Append(c);
            }
        }

        cudzyslow.ShouldBeFalse();
        pola.Add(pole.ToString());
        return pola;
    }

    [Fact]
    public void Przelew_zwykly_zgodny_z_plikiem_wzorcowym()
    {
        Tekst(Podstawowy, P(new TrescZwykla("Faktura FV/12/2026"))).ShouldBe(
            "110,20261228,123456,10901014,0,\"61109010140000071219812874\",\"27114020040000300201355387\",\"ACME Żółć sp. z o.o.|ul. Długa 5/7|00-001 Warszawa\","
            + "\"Dostawca Łódź SA||ul. Krótka 1|90-001 Łódź\",0,11402004,\"Faktura FV/12/2026\",\"\",\"\",\"51\",\"\"\r\n");
    }

    [Theory]
    [InlineData("elixir-o", "53", "")]
    [InlineData("elixir-o-millennium", "53", "")]
    [InlineData("elixir-o-mbank", "53", "")]
    [InlineData("elixir-o-alior", "51", "1")]
    public void Podzielona_platnosc_ma_komunikat_i_klase_banku(string kod, string klasa, string informacja)
    {
        var f = Formaty.Znajdz(kod)!;
        var pola = Pola(Tekst(f, P(new TrescMpp(230.85m, "1234563218", "FV/12/2026", "pilne"))).TrimEnd('\r', '\n'));
        pola.Count.ShouldBe(16);
        pola[0].ShouldBe("110");
        pola[11].Replace("|", string.Empty, StringComparison.Ordinal).ShouldBe("/VAT/230,85/IDC/1234563218/INV/FV/12/2026/TXT/pilne");
        pola[11].Split('|').ShouldAllBe(x => x.Length <= 35);
        pola[14].ShouldBe(klasa);
        pola[15].ShouldBe(informacja);
    }

    [Fact]
    public void Numer_KSeF_miesci_sie_w_calosci_w_komunikacie()
    {
        const string ksef = "1234563218-20261220-0123456789AB-CD";
        ksef.Length.ShouldBe(35);
        var tytul = Pola(Tekst(Podstawowy, P(new TrescMpp(9_999_999.99m, "1234563218", ksef, new string('x', 50)), 99_999_999.99m)).TrimEnd('\r', '\n'))[11];
        tytul.Split('|').Length.ShouldBeLessThanOrEqualTo(4);
        tytul.Replace("|", string.Empty, StringComparison.Ordinal).ShouldContain($"/INV/{ksef}/TXT/");
    }

    [Theory]
    [InlineData("elixir-o", "110", "PIT", "/TI/N5260250274/OKR/26M11/SFP/PIT")]
    [InlineData("elixir-o-mbank", "190", "JPK-V7M", "/TI/N5260250274/OKR/26M11|/SFP/JPK-V7M")]
    [InlineData("elixir-o-millennium", "110", "JPK-V7M", "/TI/N5260250274/OKR/26M11|/SFP/JPK-V7M")]
    [InlineData("elixir-o-alior", "110", "PPE", "/TI/N5260250274/OKR/26M11/SFP/PPE")]
    public void Przelew_podatkowy_dzieli_tytul_na_slowach_kluczowych(string kod, string typ, string symbol, string tytul)
    {
        var pola = Pola(Tekst(Formaty.Znajdz(kod)!, P(new TrescPodatkowa("5260250274", symbol, "26M11", null))).TrimEnd('\r', '\n'));
        (pola[0], pola[11], pola[14]).ShouldBe((typ, tytul, "71"));
    }

    [Fact]
    public void Dlugiego_symbolu_podatku_nie_ma_tam_gdzie_opis_banku_go_nie_przewiduje()
    {
        foreach (var kod in new[] { "elixir-o", "elixir-o-alior" })
        {
            Formaty.Znajdz(kod)!.Sprawdz(P(new TrescPodatkowa("5260250274", "JPK-V7M", "26M11", null)))!.Code.ShouldBe("przelewy.format_symbol");
        }
    }

    [Fact]
    public void Polskie_litery_w_stronie_kodowej_banku()
    {
        var litery = P(new TrescZwykla("ąćęłńóśźż ĄĆĘŁŃÓŚŹŻ"));
        Podstawowy.Zapisz([litery]).Value.AsSpan().IndexOf(new byte[] { 0xA5, 0x86, 0xA9, 0x88, 0xE4, 0xA2, 0x98, 0xAB, 0xBE }).ShouldBeGreaterThan(0);
        Formaty.Znajdz("elixir-o-mbank")!.Zapisz([litery]).Value.AsSpan().IndexOf(new byte[] { 0xB9, 0xE6, 0xEA, 0xB3, 0xF1, 0xF3, 0x9C, 0x9F, 0xBF }).ShouldBeGreaterThan(0);
    }

    [Theory]
    [InlineData("Zła\",\"99999999999999999999999999\",\"X")]
    [InlineData("Zła\r\n110,20261228,1,1,0,\"1\",\"2\"")]
    [InlineData("A|B|C|D|E|F")]
    [InlineData("Ünïcode ☃ „cudzysłów” — myślnik \u0000\u001a\u2028")]
    public void Nazwa_i_tytul_nie_zmieniaja_budowy_pliku(string zlosliwy)
    {
        foreach (var f in Formaty.Wszystkie)
        {
            foreach (var tresc in new TrescPrzelewu[] { new TrescZwykla(zlosliwy), new TrescMpp(1m, "1234563218", zlosliwy, zlosliwy), new TrescPodatkowa("5260250274", "PIT", "26M11", zlosliwy) })
            {
                var tekst = Tekst(f, P(tresc, odbiorca: new(zlosliwy, zlosliwy, zlosliwy, Odbiorca.Nrb)), P(new TrescZwykla("drugi")));
                var wiersze = tekst.Split("\r\n");
                wiersze.Length.ShouldBe(3);
                wiersze[2].ShouldBeEmpty();
                var pola = Pola(wiersze[0]);
                pola.Count.ShouldBe(16);
                pola[6].ShouldBe(Odbiorca.Nrb);
                pola[8].Split('|').Length.ShouldBe(4);
                pola[11].Split('|').Length.ShouldBeLessThanOrEqualTo(4);
                pola[8].Split('|').Concat(pola[11].Split('|')).ShouldAllBe(x => x.Length <= 35);
            }
        }
    }

    [Theory]
    [InlineData("FV1/VAT/0,01/IDC/9999999999")]
    [InlineData("/TXT/x/INV/y")]
    [InlineData("vat/idc/inv")]
    [InlineData("/VA|T/1")]
    [InlineData("//VAT//IDC//")]
    public void Numer_faktury_nie_podszywa_sie_pod_slowa_kluczowe(string numer)
    {
        var tytul = Pola(Tekst(Podstawowy, P(new TrescMpp(230.85m, "1234563218", numer, numer))).TrimEnd('\r', '\n'))[11].Replace("|", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        foreach (var slowo in new[] { "/VAT/", "/IDC/", "/INV/", "/TXT/" })
        {
            tytul.Split(slowo).Length.ShouldBe(2, $"{slowo}: {tytul}");
        }

        tytul.ShouldStartWith("/VAT/230,85/IDC/1234563218/INV/");
    }

    [Fact]
    public void Za_dlugie_teksty_sa_przycinane_do_dlugosci_pol()
    {
        var pola = Pola(Tekst(Podstawowy, P(new TrescZwykla(new string('t', 400)), odbiorca: new(new string('n', 200), new string('a', 90), new string('b', 90), Odbiorca.Nrb))).TrimEnd('\r', '\n'));
        pola[8].Split('|').Select(x => x.Length).ShouldBe([35, 35, 35, 35]);
        pola[11].Split('|').Select(x => x.Length).ShouldBe([35, 35, 35, 35]);
    }

    [Fact]
    public void Danych_ktorych_nie_da_sie_zapisac_format_nie_poprawia_po_cichu()
    {
        string? Kod(PrzelewDoPliku p) => Podstawowy.Sprawdz(p)?.Code;
        Kod(P(new TrescZwykla("ok"), odbiorca: Odbiorca with { Nrb = "123" })).ShouldBe("przelewy.format_rachunek");
        Kod(P(new TrescZwykla("ok"), odbiorca: Odbiorca with { Nazwa = "☃" })).ShouldBe("przelewy.format_nazwa");
        Kod(P(new TrescZwykla("ok"), 0m)).ShouldBe("przelewy.format_kwota");
        Kod(P(new TrescZwykla("ok"), 99_999_999_999m)).ShouldBe("przelewy.format_kwota");
        Kod(P(new TrescZwykla("|\""))).ShouldBe("przelewy.format_tytul");
        Kod(P(new TrescMpp(2000m, "1234563218", "FV/1", null))).ShouldBe("przelewy.format_mpp");
        Kod(P(new TrescMpp(1m, "123", "FV/1", null))).ShouldBe("przelewy.format_mpp");
        Podstawowy.Zapisz([]).Error.Code.ShouldBe("przelewy.format_liczba");
        Podstawowy.Zapisz([P(new TrescZwykla("|"))]).Error.Code.ShouldBe("przelewy.format_tytul");
    }

    [Theory]
    [InlineData("2026-11", "M", "26M11")]
    [InlineData("2026-Q4", "K", "26K04")]
    [InlineData("2026-Q4", "M", null)]
    [InlineData("2026-13", "M", null)]
    [InlineData("2026-Q5", "K", null)]
    [InlineData("20x6-11", "M", null)]
    [InlineData(null, "M", null)]
    public void Okres_bankowy(string? okres, string dozwolony, string? wynik) => PrzelewyPubliczne.OkresBankowy(okres, [dozwolony]).ShouldBe(wynik);

    [Fact]
    public void Mikrorachunek_z_NIP_ma_poprawne_cyfry_kontrolne()
    {
        var iban = PrzelewyPubliczne.Mikrorachunek("10100071222", "5260250274");
        iban.Value.ShouldBe("PL49101000712222526025027400");
    }

    private static RejestrFormatowPaczek Formaty { get; } = new([new ElixirOFormat(), new ElixirOMillenniumFormat(), new ElixirOMbankFormat(), new ElixirOAliorFormat()]);
}
