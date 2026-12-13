using MojeKpir.Application.Wymiana;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.UnitTests.Wymiana;

public sealed class WymianaSupportTests
{
    private static readonly IReadOnlyList<ExchangeField> Pola =
    [
        new("nazwa", "Nazwa", ExchangeFieldType.Text, Required: true, Aliases: ["firma", "company name"]),
        new("identyfikator", "Identyfikator (NIP)", ExchangeFieldType.Text, IsIdentity: true, Aliases: ["nip", "numer nip"]),
        new("adres.miejscowosc", "Miejscowość", ExchangeFieldType.Text, Aliases: ["miasto"]),
        new("kraj", "Kraj (ISO)", ExchangeFieldType.Text),
    ];

    [Theory]
    [InlineData("Miejscowość", "miejscowosc")]
    [InlineData("  Łódź - NIP ", "lodznip")]
    [InlineData("Kod_pocztowy", "kodpocztowy")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void NormalizeHeader_usuwa_diakrytyki_i_znaki_specjalne(string? wejscie, string oczekiwane) =>
        WymianaSupport.NormalizeHeader(wejscie).ShouldBe(oczekiwane);

    [Fact]
    public void Suggest_dopasowuje_klucz_etykiete_i_aliasy_po_jednym_polu_na_kolumne()
    {
        var mapa = WymianaSupport.Suggest(["FIRMA", "NIP", "Miasto", "Kraj", "Nieznana", "nazwa", "Nip"], Pola);

        mapa["FIRMA"].ShouldBe("nazwa");
        mapa["NIP"].ShouldBe("identyfikator");
        mapa["Miasto"].ShouldBe("adres.miejscowosc");
        mapa["Kraj"].ShouldBe("kraj");
        mapa.ContainsKey("Nieznana").ShouldBeFalse();
        mapa.Count.ShouldBe(4); // „nazwa” i „Nip” to kolumny zdublowane (pole/kolumna wykorzystane już raz)
    }

    [Fact]
    public void Odcisk_zalezy_od_pliku_mapowania_trybu_i_opcji_ale_nie_od_wielkosci_liter_kolumn_ani_kolejnosci()
    {
        var opcje = new OpcjeFormatu();
        var bazowy = WymianaSupport.Odcisk("abc", "kontrahenci", "csv", new Dictionary<string, string> { ["Nazwa"] = "nazwa", ["NIP"] = "identyfikator" }, "pomin", opcje);

        WymianaSupport.Odcisk("abc", "kontrahenci", "csv", new Dictionary<string, string> { ["nip"] = "identyfikator", ["nazwa"] = "nazwa" }, "pomin", opcje).ShouldBe(bazowy);
        WymianaSupport.Odcisk("abd", "kontrahenci", "csv", new Dictionary<string, string> { ["Nazwa"] = "nazwa", ["NIP"] = "identyfikator" }, "pomin", opcje).ShouldNotBe(bazowy);
        WymianaSupport.Odcisk("abc", "kontrahenci", "csv", new Dictionary<string, string> { ["Nazwa"] = "nazwa" }, "pomin", opcje).ShouldNotBe(bazowy);
        WymianaSupport.Odcisk("abc", "kontrahenci", "csv", new Dictionary<string, string> { ["Nazwa"] = "nazwa", ["NIP"] = "identyfikator" }, "aktualizuj", opcje).ShouldNotBe(bazowy);
        WymianaSupport.Odcisk("abc", "kontrahenci", "csv", new Dictionary<string, string> { ["Nazwa"] = "nazwa", ["NIP"] = "identyfikator" }, "pomin", opcje with { FormatDaty = "dd.MM.yyyy" }).ShouldNotBe(bazowy);
    }

    [Theory]
    [InlineData("tak", true)]
    [InlineData("TRUE", true)]
    [InlineData("1", true)]
    [InlineData("x", true)]
    [InlineData("nie", false)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    [InlineData("", null)]
    [InlineData("moze", null)]
    public void ParseBool(string tekst, bool? oczekiwane) => ExchangeValues.ParseBool(tekst).ShouldBe(oczekiwane);

    [Fact]
    public void ParseDate_uzywa_formatu_profilu_i_awaryjnie_iso()
    {
        var pl = new OpcjeFormatu { FormatDaty = "dd.MM.yyyy" };

        ExchangeValues.ParseDate("31.01.2026", pl).ShouldBe(new DateOnly(2026, 1, 31));
        ExchangeValues.ParseDate("2026-01-31", pl).ShouldBe(new DateOnly(2026, 1, 31));
        ExchangeValues.ParseDate("31/01/2026", pl).ShouldBeNull();
        ExchangeValues.ParseDate(" ", pl).ShouldBeNull();
    }

    [Theory]
    [InlineData("1 234,50", ",", "1234.50")]
    [InlineData("1.234,50", ",", "1234.50")]
    [InlineData("1,234.50", ".", "1234.50")]
    [InlineData("-12,5", ",", "-12.5")]
    [InlineData("12.5", ".", "12.5")]
    public void ParseDecimal_respektuje_separator_dziesietny_profilu(string tekst, string separator, string oczekiwane) =>
        ExchangeValues.ParseDecimal(tekst, new OpcjeFormatu { SeparatorDziesietny = separator }).ShouldBe(decimal.Parse(oczekiwane, System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData("1,2,3")]
    public void ParseDecimal_odrzuca_nieliczby(string tekst) => ExchangeValues.ParseDecimal(tekst, new OpcjeFormatu { SeparatorDziesietny = "," }).ShouldBeNull();

    [Fact]
    public async Task PlikWymiany_wczytuje_z_limitem_i_liczy_sha256()
    {
        using var ok = new MemoryStream("abc"u8.ToArray());
        var plik = await PlikWymiany.CzytajAsync(ok, "C:\\tajne\\..\\dane.csv", 100, TestContext.Current.CancellationToken);

        plik.IsSuccess.ShouldBeTrue();
        plik.Value.Nazwa.ShouldBe("dane.csv");
        plik.Value.Sha256.ShouldBe("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");

        using var duzy = new MemoryStream(new byte[200]);
        (await PlikWymiany.CzytajAsync(duzy, "x", 100, TestContext.Current.CancellationToken)).Error.Code.ShouldBe("wymiana.za_duzy");
        using var pusty = new MemoryStream();
        (await PlikWymiany.CzytajAsync(pusty, "x", 100, TestContext.Current.CancellationToken)).Error.Code.ShouldBe("wymiana.pusty_plik");
        (await PlikWymiany.CzytajAsync(null, "x", 100, TestContext.Current.CancellationToken)).Error.Code.ShouldBe("wymiana.brak_pliku");
    }
}
