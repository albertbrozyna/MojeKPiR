using System.Text.Json;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Ryczalt.Jpk;
using MojeKpir.Application.UnitTests.Kpir.Jpk;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Application.UnitTests.Ryczalt;

/// <summary>Etap 16b: JPK_EWP (4) z ewidencji przychodów na prawdziwych regułach; golden file (<c>UPDATE_SNAPSHOTS=1</c>) i walidacja XSD schematem MF.</summary>
public sealed class JpkEwpTests
{
    private const string NumerKsef = "5260001246-20261005-ABCDEF-123456-7B";
    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web);
    private static readonly DateTimeOffset Teraz = new(2027, 2, 15, 10, 30, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzis = new(2026, 12, 20);
    private static readonly TenantId Tenant = new(Guid.Parse("018f0000-0000-7000-8000-000000000001"));
    private static readonly Dictionary<Guid, string> BezNumerow = [];
    private static readonly NaglowekEwp Naglowek = new(
        "5261040828", "jan@example.com", "+48123456789", new PodatnikJpk("Jan", "Kowalski", new DateOnly(1980, 5, 10), "1471", true), CelZlozeniaJpk.Zlozenie,
        new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), Teraz);

    private static readonly RegulaJpkEwp Regula = Wartosc<RegulaJpkEwp>("ryczalt.jpk");
    private static readonly IReadOnlyList<StawkaRyczaltu> Stawki = Wartosc<RyczaltPit>("pit.ryczalt").Stawki;

    private static T Wartosc<T>(string klucz) => RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly])
        .SelectMany(p => JsonDocument.Parse(p.Json).RootElement.EnumerateArray())
        .First(r => r.GetProperty("klucz").GetString() == klucz && r.GetProperty("obowiazujeOd").GetString() == "2026-01-01")
        .GetProperty("wartosc").Deserialize<T>(Opcje)!;

    private static WpisEwidencji Zapis(int lp, DaneWpisuEwidencji dane, decimal dotychczas = 0m)
    {
        var wpis = WpisEwidencji.Utworz(new(Guid.CreateVersion7()), Tenant, dane, Stawki, Teraz);
        wpis.IsSuccess.ShouldBeTrue(wpis.IsFailure ? string.Join("; ", wpis.Error.Details?.SelectMany(d => d.Value) ?? [wpis.Error.Message]) : null);
        wpis.Value.Zaksieguj(lp, Dzis, dane.Kwoty!.Keys.ToDictionary(k => k, _ => dotychczas), Stawki, Teraz).IsSuccess.ShouldBeTrue();
        return wpis.Value;
    }

    private static Dictionary<string, decimal> K(params (string Kod, decimal Kwota)[] kwoty) => kwoty.ToDictionary(k => k.Kod, k => k.Kwota);

    private static string? Pole(XElement wiersz, string nazwa) => wiersz.Element(XName.Get(nazwa, JpkEwpBudowniczy.PrzestrzenSchematu))?.Value;

    [Fact]
    public void Rok_ze_stawkami_progiem_i_stornem_zgodny_z_golden_i_XSD()
    {
        var faktura = Zapis(1, new(new DateOnly(2026, 10, 5), "FV 1/10/2026", K(("12", 10_000m), ("8_5", 500.50m)), NumerKsef: NumerKsef, KodKraju: "PL", IdentyfikatorKontrahenta: "5260250274"));
        var storno = WpisEwidencji.Storno(new(Guid.CreateVersion7()), faktura, new DateOnly(2026, 10, 31), "Pomyłka w stawce", Teraz).Value;
        storno.Zaksieguj(4, Dzis, K(("12", 10_000m), ("8_5", 500.50m)), Stawki, Teraz).IsSuccess.ShouldBeTrue();
        var zProgiem = Stawki.First(s => s.Prog is not null);
        var (wiersze, ostrzezenia) = WierszeEwp.Zbuduj(
            [
                storno, faktura,
                Zapis(2, new(new DateOnly(2026, 10, 7), "RD 7/2026", K(("3", 1234.56m)), Zbiorczy: true, Uwagi: "Raport dobowy")),
                Zapis(3, new(new DateOnly(2026, 10, 9), "FV 2/10/2026", K((zProgiem.Kod, 1000m)), KodKraju: "EL", IdentyfikatorKontrahenta: "123456789"), zProgiem.Prog!.Value - 400m),
            ],
            Regula, BezNumerow).Value;

        ostrzezenia.ShouldBeEmpty();
        var wynik = JpkEwpBudowniczy.Zbuduj(Regula, Naglowek, wiersze);
        var w = XDocument.Parse(wynik.Tresc).Descendants(XName.Get("EWPWiersz", JpkEwpBudowniczy.PrzestrzenSchematu)).ToList();
        // Zapis z dwiema stawkami i zapis przekraczający próg dają po dwa wiersze z tą samą liczbą porządkową.
        w.Select(x => (Pole(x, "K_1"), Pole(x, "K_8"), Pole(x, "K_9"))).ShouldBe(
            [("1", "10000.00", "12"), ("1", "500.50", "8.5"), ("2", "1234.56", "3"), ("3", "600.00", "12.5"), ("3", "400.00", "8.5"), ("4", "-10000.00", "12"), ("4", "-500.50", "8.5")]);
        (Pole(w[0], "K_2"), Pole(w[0], "K_3"), Pole(w[0], "K_4"), Pole(w[0], "K_5"), Pole(w[0], "K_6"), Pole(w[0], "K_7")).ShouldBe(
            ("2026-12-20", "2026-10-05", "FV 1/10/2026", NumerKsef, "PL", "5260250274"));
        (Pole(w[2], "K_5"), Pole(w[2], "K_6"), Pole(w[2], "K_7"), Pole(w[2], "K_10")).ShouldBe((null, null, null, "Raport dobowy"));
        Pole(w[3], "K_6").ShouldBe("GR");
        (wynik.LiczbaWierszy, wynik.SumaPrzychodow).ShouldBe((7, 2234.56m));

        var sciezka = Path.Combine(Korzen(), "tests", "MojeKpir.Application.UnitTests", "Ryczalt", "Golden", "ewp-rok.xml");
        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1")
        {
            File.WriteAllText(sciezka, wynik.Tresc);
        }

        wynik.Tresc.ShouldBe(File.ReadAllText(sciezka).ReplaceLineEndings("\n"));
        new XsdJpkSchemaValidatorDostep().Waliduj("EWP/4", wynik.Tresc).ShouldBeEmpty();
    }

    [Fact]
    public void Numer_KSeF_nadany_po_zaksiegowaniu_i_niepoprawne_dane_opisowe()
    {
        var pozniejszy = Zapis(1, new(new DateOnly(2026, 10, 5), "FV 1", K(("12", 1m))));
        var zly = Zapis(2, new(new DateOnly(2026, 10, 6), "FV 2", K(("12", 1m)), NumerKsef: "brak", Uwagi: new string('u', 300)));
        var (wiersze, ostrzezenia) = WierszeEwp.Zbuduj([pozniejszy, zly], Regula, new Dictionary<Guid, string> { [pozniejszy.Id.Value] = NumerKsef }).Value;

        wiersze.Select(w => w.NumerKsef).ShouldBe([NumerKsef, null]);
        wiersze[1].Uwagi!.Length.ShouldBe(256);
        ostrzezenia.Select(o => (o.Kod, o.Argumenty!["pozycje"])).ShouldBe([("jpk.ostrzezenie.ewp_numer_ksef", "2"), ("jpk.ostrzezenie.ewp_uwagi", "2")]);
        new XsdJpkSchemaValidatorDostep().Waliduj("EWP/4", JpkEwpBudowniczy.Zbuduj(Regula, Naglowek with { Email = null, Telefon = null }, wiersze).Tresc).ShouldBeEmpty();
    }

    [Fact]
    public void Szkice_nie_trafiaja_do_pliku_a_stawka_spoza_schematu_jest_bledem()
    {
        var szkic = WpisEwidencji.Utworz(new(Guid.CreateVersion7()), Tenant, new(new DateOnly(2026, 10, 5), "FV 1", K(("12", 1m))), Stawki, Teraz).Value;
        WierszeEwp.Zbuduj([szkic], Regula, BezNumerow).Value.Wiersze.ShouldBeEmpty();

        var bezStawek = Regula with { Stawki = new Dictionary<string, string>() };
        WierszeEwp.Zbuduj([Zapis(5, new(new DateOnly(2026, 10, 5), "FV 1", K(("8_5", 1m))))], bezStawek, BezNumerow).Error.Code.ShouldBe("ryczalt.jpk_stawka");
    }

    [Fact]
    public void Kazda_stawka_z_regul_i_kolumna_wzoru_ma_kod_w_schemacie()
    {
        var stopy = Stawki.SelectMany(s => new[] { s.Stopa, s.StopaPowyzej }).OfType<decimal>().Concat(Wartosc<WzorEwidencji>("ryczalt.ewidencja").Kolumny.Select(k => k.Stopa));
        stopy.Select(StopyRyczaltu.Klucz).Except(Regula.Stawki.Keys).ShouldBeEmpty();
    }

    private static string Korzen()
    {
        var katalog = new DirectoryInfo(AppContext.BaseDirectory);
        while (katalog is not null && !File.Exists(Path.Combine(katalog.FullName, "MojeKpir.slnx")))
        {
            katalog = katalog.Parent;
        }

        return katalog!.FullName;
    }
}
