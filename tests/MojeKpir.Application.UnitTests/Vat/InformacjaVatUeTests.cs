using System.Text.Json;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Vat.Ue;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Vat;
using MojeKpir.Infrastructure.Reguly;

namespace MojeKpir.Application.UnitTests.Vat;

/// <summary>Informacja podsumowująca na regule <c>vat.informacja_ue</c> z plików danych: podział na części, numery kontrahentów, korekta „było/jest” i XML (ADR-087).</summary>
public sealed class InformacjaVatUeTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Listopad = new(2026, 11, 1);
    private static readonly TenantId Firma = new(Guid.CreateVersion7());
    private static readonly PodatnikJpk Podatnik = new("Jan", "Kowalski", new DateOnly(1980, 5, 10), "1471", false);
    private static readonly JsonSerializerOptions Opcje = new(JsonSerializerDefaults.Web);
    private static readonly string[] PolaKorekty = ["P_DBa", "P_DBb", "P_DBc", "P_DBd", "P_DJa", "P_DJb", "P_DJc", "P_DJd"];
    private static readonly string[] PolaUslug = ["P_UJa", "P_UJb", "P_UJc"];

    private static readonly ZasadyInformacjiUe Zasady = RuleDataSeeder.EmbeddedFiles([typeof(RuleDataSeeder).Assembly])
        .SelectMany(f => JsonDocument.Parse(f.Json).RootElement.EnumerateArray()).Single(r => r.GetProperty("klucz").GetString() == "vat.informacja_ue")
        .GetProperty("wartosc").Deserialize<ZasadyInformacjiUe>(Opcje)!;

    private static ZapisVat Zapis(string numer, string? nip, string stawka, decimal netto, RejestrVat rejestr = RejestrVat.Sprzedaz, string? powod = null) => ZapisVat.Utworz(
        new ZapisVatId(Guid.CreateVersion7()), Firma,
        new DaneZapisuVat(rejestr, Guid.CreateVersion7(), "FV", numer, null, Listopad, new StronaFaktury("K", nip, "DE", "Weg 1", null), [new StawkaZapisuVat(stawka, netto, 0m, 0m)]),
        "test", Listopad, null, powod, Teraz);

    [Fact]
    public void Kwoty_sumuja_sie_per_kontrahent_i_czesc_a_zaokraglenie_jest_na_koncu()
    {
        var z = ZestawienieVatUe.Oblicz(
            [
                Zapis("1", "DE123456789", "wdt", 100.30m), Zapis("2", "DE 123456789", "wdt", 0.20m), Zapis("3", "FR12345678901", "wdt", 50m), Zapis("4", "FR12345678901", "wdt", -50m),
                Zapis("5", "XI123456789", "wnt", 10m), Zapis("5", "XI123456789", "wnt", 10m, RejestrVat.Zakup), Zapis("6", "DE123456789", "np-ue", 7m), Zapis("7", "DE123456789", "23", 999m),
                Zapis("8", "DE123456789", "wdt", 999m, powod: "dowody_wdt"),
            ],
            Zasady);
        z.Pozycje.ShouldBe([new("Dostawy", "DE", "123456789", 101m), new("Nabycia", "XI", "123456789", 10m), new("Uslugi", "DE", "123456789", 7m)]); // 100,50 → 101
        z.BezNumeru.ShouldBeEmpty();
    }

    [Fact]
    public void Dokument_bez_wlasciwego_numeru_blokuje_a_odwrocony_nie()
    {
        var bez = Zapis("2", null, "wdt", 20m);
        bez.Rozlicz(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        List<ZapisVat> zapisy = [Zapis("1", "PL5260250274", "wdt", 10m), bez, bez.Storno(new ZapisVatId(Guid.CreateVersion7()), Teraz).Value, Zapis("3", "XI123456789", "np-ue", 10m)];
        var z = ZestawienieVatUe.Oblicz(zapisy, Zasady);
        z.BezNumeru.ShouldBe(["1", "3"]);
        Zatwierdz(null, z).Error.Code.ShouldBe("vat.ue_brak_numeru");
    }

    [Fact]
    public void Wersje_wymagaja_transakcji_albo_zmiany()
    {
        Zatwierdz(null, new ZestawienieVatUe([], [])).Error.Code.ShouldBe("vat.ue_brak_transakcji");
        var pierwsza = Zatwierdz(null, new ZestawienieVatUe([new("Uslugi", "DE", "1", 5m)], [])).Value;
        Zatwierdz(pierwsza, new ZestawienieVatUe([new("Uslugi", "DE", "1", 5m)], [])).Error.Code.ShouldBe("vat.ue_bez_zmian");
        Zatwierdz(pierwsza, new ZestawienieVatUe([], [])).Value.Wersja.ShouldBe(2);
    }

    [Fact]
    public void Termin_to_25_dzien_nastepnego_miesiaca() => Zasady.Termin(new DateOnly(2026, 12, 1)).ShouldBe(new DateOnly(2027, 1, 25));

    [Fact]
    public void Xml_pierwszej_informacji_i_korekty()
    {
        List<PozycjaVatUe> bylo = [new("Dostawy", "DE", "123456789", 101m), new("Nabycia", "FR", "12345678901", 40m), new("Dostawy", "CZ", "12345678", 9m)];
        List<PozycjaVatUe> jest = [new("Dostawy", "DE", "123456789", 90m), new("Dostawy", "CZ", "12345678", 9m), new("Uslugi", "EL", "123456789", 7m)];

        var ue = XDocument.Parse(VatUeBudowniczy.Zbuduj(new WejscieVatUe(Zasady, Listopad, "5260250274", Podatnik, bylo, null))).Root!;
        XNamespace ns = "http://crd.gov.pl/wzor/2021/01/12/10293/";
        ue.Name.ShouldBe(ns + "Deklaracja");
        ue.Descendants(ns + "KodFormularza").Single().Attribute("kodSystemowy")!.Value.ShouldBe("VAT-UE (5)");
        ue.Element(ns + "PozycjeSzczegolowe")!.Elements().Select(g => (g.Name.LocalName, string.Join('|', g.Elements().Select(p => p.Value)))).ShouldBe(
            [("Grupa1", "DE|123456789|101|1"), ("Grupa1", "CZ|12345678|9|1"), ("Grupa2", "FR|12345678901|40|1")]);

        var uek = XDocument.Parse(VatUeBudowniczy.Zbuduj(new WejscieVatUe(Zasady, Listopad, "5260250274", Podatnik, jest, bylo))).Root!;
        XNamespace k = "http://crd.gov.pl/wzor/2021/01/26/10316/";
        var grupy = uek.Element(k + "PozycjeSzczegolowe")!.Elements().ToList();
        grupy.Select(g => (g.Name.LocalName, string.Join('|', g.Elements().Select(p => p.Value)))).ShouldBe(
            [("Grupa1", "DE|123456789|101|1|DE|123456789|90|1"), ("Grupa2", "FR|12345678901|40|1"), ("Grupa3", "EL|123456789|7")]);
        grupy[0].Elements().Select(p => p.Name.LocalName).ShouldBe(PolaKorekty);
        grupy[2].Elements().Select(p => p.Name.LocalName).ShouldBe(PolaUslug);
    }

    private static Domain.SharedKernel.Results.Result<InformacjaVatUe> Zatwierdz(InformacjaVatUe? poprzednia, ZestawienieVatUe z) =>
        InformacjaVatUe.Zatwierdz(new InformacjaVatUeId(Guid.CreateVersion7()), Firma, Listopad, poprzednia, z, null, Teraz);
}
