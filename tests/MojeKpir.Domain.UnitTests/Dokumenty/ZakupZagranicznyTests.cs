using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Zakup z podatkiem rozliczanym przez nabywcę (ADR-086).</summary>
public sealed class ZakupZagranicznyTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzien = new(2026, 11, 20);
    private static readonly StronaFaktury Dostawca = new("Lieferant GmbH", "DE123456789", "DE", "Weg 1", "10115 Berlin");

    private static KursFaktury Kurs(decimal kurs) => new(kurs, Dzien, "A/1", "NBP", null);

    private static DaneDokumentuZakupu Dane(decimal procentVat, decimal procentKup, string? stawka = "23", decimal vat = 0m, KursFaktury? kursVat = null) => new(
        "RE-1", Dzien, null, Dzien, null, Dostawca, null, [new("Sprzęt", "uslugi_obce", "pozostale_wydatki", stawka, 100m, vat, procentVat, procentKup)], "EUR", Kurs(4.00m),
        Samoobliczenie: new SamoobliczenieVat("wnt", Dzien, kursVat));

    private static Domain.SharedKernel.Results.Result<DokumentZakupu> Utworz(DaneDokumentuZakupu dane) =>
        DokumentZakupu.Utworz(new DokumentZakupuId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FZ", dane, Teraz);

    [Theory]
    [InlineData(100, 100, 96.60, 400)] // podatek należny = naliczony, koszt = netto po kursie kosztu
    [InlineData(50, 75, 48.30, 336.23)] // (400 + 48,30) × 75 % = 336,225
    [InlineData(0, 100, 0, 496.60)] // zwolniony z VAT: podatek zwiększa koszt (art. 23 ust. 1 pkt 43 ustawy o PIT)
    public void Podatek_ma_wlasny_kurs_a_nieodliczona_czesc_zwieksza_koszt(decimal procentVat, decimal procentKup, decimal odliczony, decimal koszt)
    {
        var d = Utworz(Dane(procentVat, procentKup, kursVat: Kurs(4.20m))).Value;
        (d.VatNalezny, d.VatOdliczony, d.KosztRazem).ShouldBe((96.60m, odliczony, koszt));
        (d.BruttoRazem, d.VatRazem, d.Pozycje[0].PodstawaVat).ShouldBe((100m, 0m, 420m));
    }

    [Fact]
    public void Bez_kursu_podatku_nie_mozna_zatwierdzic_a_kwoty_podatku_nie_wpisuje_sie_recznie()
    {
        var d = Utworz(Dane(100, 100)).Value;
        (d.VatNalezny, d.KosztRazem).ShouldBe((null, null));
        d.Zatwierdz(Teraz).Error.Code.ShouldBe("zakup.niekompletny");
        d.UstalKurs(Kurs(4.00m), Kurs(4.20m)).IsSuccess.ShouldBeTrue();
        d.Zatwierdz(Teraz).IsSuccess.ShouldBeTrue();

        Utworz(Dane(100, 100, stawka: null, vat: 5m, kursVat: Kurs(4m))).Error.Details!.Keys.ShouldBe(["pozycje[0].vat", "pozycje[0].stawkaVat"], ignoreOrder: true);
    }

    [Theory]
    [InlineData("2026-10-07", "2026-10-20", "2026-10-20")]
    [InlineData("2026-10-07", "2026-11-20", "2026-11-15")]
    public void Obowiazek_przy_WNT_powstaje_z_faktura_najpozniej_15_dnia_nastepnego_miesiaca(string dostawa, string faktura, string obowiazek)
    {
        var wnt = new RodzajZakupuZagranicznego("wnt", true, ["PL"], 15, 23, 24, "art. 20 ust. 5");
        wnt.Obowiazek(DateOnly.Parse(dostawa, null), DateOnly.Parse(faktura, null)).ShouldBe(DateOnly.Parse(obowiazek, null));
        (wnt.NumerWlasciwy("DE123456789"), wnt.NumerWlasciwy("PL5260250274"), wnt.NumerWlasciwy(null)).ShouldBe((true, false, false));
    }
}
