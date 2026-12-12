using MojeKpir.Domain.KursyWalut;

namespace MojeKpir.Domain.UnitTests.KursyWalut;

public sealed class SeriaKursowTests
{
    private static KursWaluty K(string waluta, TabelaKursow tabela, string data, decimal kurs) =>
        new(waluta, tabela, DateOnly.Parse(data, System.Globalization.CultureInfo.InvariantCulture), $"n/{data}", kurs);

    private static readonly KursWaluty[] Seria =
    [
        K("EUR", TabelaKursow.A, "2026-12-03", 4.44m),
        K("EUR", TabelaKursow.A, "2026-12-04", 4.45m),
        K("EUR", TabelaKursow.A, "2026-12-07", 4.43m),
        K("USD", TabelaKursow.A, "2026-12-07", 3.80m),
        K("EUR", TabelaKursow.B, "2026-12-07", 9.99m),
    ];

    private static DateOnly D(string s) => DateOnly.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Zwraca_kurs_z_dnia_roboczego_poprzedzajacego_dzien()
    {
        SeriaKursow.OstatniPrzedDniem(Seria, "EUR", TabelaKursow.A, D("2026-12-04"))!.Kurs.ShouldBe(4.44m);
        SeriaKursow.OstatniPrzedDniem(Seria, "EUR", TabelaKursow.A, D("2026-12-05"))!.Kurs.ShouldBe(4.45m);
    }

    [Theory]
    [InlineData("2026-12-06")]
    [InlineData("2026-12-07")]
    public void Weekend_i_poniedzialek_wskazuja_piatek_a_dzien_kursu_nie_liczy_sie_jako_przed(string dzien) =>
        SeriaKursow.OstatniPrzedDniem(Seria, "EUR", TabelaKursow.A, D(dzien))!.DataObowiazywania.ShouldBe(D("2026-12-04"));

    [Fact]
    public void Dzien_po_ostatniej_publikacji_zwraca_ostatnia() =>
        SeriaKursow.OstatniPrzedDniem(Seria, "eur", TabelaKursow.A, D("2027-01-01"))!.DataObowiazywania.ShouldBe(D("2026-12-07"));

    [Fact]
    public void Brak_publikacji_przed_dniem_zwraca_null() =>
        SeriaKursow.OstatniPrzedDniem(Seria, "EUR", TabelaKursow.A, D("2026-12-03")).ShouldBeNull();

    [Fact]
    public void Rozroznia_waluty_i_tabele()
    {
        SeriaKursow.OstatniPrzedDniem(Seria, "USD", TabelaKursow.A, D("2026-12-10"))!.Kurs.ShouldBe(3.80m);
        SeriaKursow.OstatniPrzedDniem(Seria, "EUR", TabelaKursow.B, D("2026-12-10"))!.Kurs.ShouldBe(9.99m);
        SeriaKursow.OstatniPrzedDniem(Seria, "CHF", TabelaKursow.A, D("2026-12-10")).ShouldBeNull();
    }

    [Fact]
    public void Kolejnosc_serii_nie_ma_znaczenia() =>
        SeriaKursow.OstatniPrzedDniem(Seria.Reverse(), "EUR", TabelaKursow.A, D("2026-12-10"))!.Kurs.ShouldBe(4.43m);

    [Fact]
    public void Pusta_seria_zwraca_null() => SeriaKursow.OstatniPrzedDniem([], "EUR", TabelaKursow.A, D("2026-12-10")).ShouldBeNull();

    [Theory]
    [InlineData("EU", "kursy.waluta_niepoprawna")]
    [InlineData("E1R", "kursy.waluta_niepoprawna")]
    [InlineData(null, "kursy.waluta_niepoprawna")]
    [InlineData("PLN", "kursy.waluta_pln")]
    public void Utworz_odrzuca_niepoprawna_walute(string? waluta, string kod)
    {
        var wynik = KursWaluty.Utworz(waluta, TabelaKursow.A, D("2026-12-04"), "1/A/NBP/2026", 4.4m);
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe(kod);
    }

    [Theory]
    [InlineData(0, "n", "kursy.kurs_niepoprawny")]
    [InlineData(-1, "n", "kursy.kurs_niepoprawny")]
    [InlineData(1, " ", "kursy.numer_tabeli")]
    public void Utworz_odrzuca_niepoprawny_kurs_i_numer(int kurs, string numer, string kod) =>
        KursWaluty.Utworz("EUR", TabelaKursow.A, D("2026-12-04"), numer, kurs).Error.Code.ShouldBe(kod);

    [Fact]
    public void Utworz_normalizuje_kod_waluty() =>
        KursWaluty.Utworz(" eur ", TabelaKursow.A, D("2026-12-04"), "1/A/NBP/2026", 4.4521m).Value.Waluta.ShouldBe("EUR");
}
