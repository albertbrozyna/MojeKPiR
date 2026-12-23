using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Dokument zakupu (05c, ADR-078): koszt z podatkiem nieodliczonym, limity procentowe, kurs, duplikaty, cykl życia.</summary>
public sealed class DokumentZakupuTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzien = new(2026, 12, 10);
    private static readonly StronaFaktury Dostawca = new("Dostawca SA", "PL 526-025-02-74", "PL", "Prosta 1", "00-001 Warszawa");

    private static DanePozycjiZakupu Poz(decimal netto, decimal vat, decimal procentVat = 100, decimal procentKup = 100, string pole = "pozostale_wydatki") =>
        new("Pozycja", "uslugi_obce", pole, "23", netto, vat, procentVat, procentKup);

    private static DaneDokumentuZakupu Dane(params DanePozycjiZakupu[] pozycje) =>
        new("FV 1/2026", Dzien, Dzien, null, null, Dostawca, null, pozycje, "PLN", null);

    private static DokumentZakupu Nowy(DaneDokumentuZakupu dane) =>
        DokumentZakupu.Utworz(new DokumentZakupuId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FZ", dane, Teraz).Value;

    [Theory]
    [InlineData(100, 23, 100, 100, 23, 100)] // pełne odliczenie: koszt = netto
    [InlineData(100, 23, 0, 100, 0, 123)] // zwolniony z VAT: cały podatek w koszcie (art. 23 ust. 1 pkt 43 lit. a)
    [InlineData(100, 23, 50, 75, 11.5, 83.63)] // auto firmowe mieszane: (100 + 11,50) × 75 % = 83,625
    [InlineData(100, 23, 50, 20, 11.5, 22.3)] // auto prywatne: (100 + 11,50) × 20 %
    [InlineData(100, 23, 0, 0, 0, 0)] // reprezentacja
    public void Koszt_to_netto_z_podatkiem_nieodliczonym_razy_czesc_kosztowa(decimal netto, decimal vat, decimal pv, decimal pk, decimal odliczony, decimal koszt)
    {
        var d = Nowy(Dane(Poz(netto, vat, pv, pk)));
        d.VatOdliczony.ShouldBe(odliczony);
        d.KosztRazem.ShouldBe(koszt);
        d.BruttoRazem.ShouldBe(netto + vat);
    }

    [Fact]
    public void Koszty_sa_grupowane_wg_pol_ksiegi_bez_zer()
    {
        var d = Nowy(Dane(Poz(100, 23), Poz(50, 0), Poz(200, 46, pole: "zakup_towarow"), Poz(10, 0, procentKup: 0, pole: "wynagrodzenia")));
        d.Koszty.ShouldBe(new Dictionary<string, decimal> { ["pozostale_wydatki"] = 150m, ["zakup_towarow"] = 200m }, ignoreOrder: true);
        d.KosztRazem.ShouldBe(350m);
    }

    [Fact]
    public void Waluta_obca_wymaga_kursu_do_zatwierdzenia_i_nie_ma_polskiego_VAT()
    {
        var dane = Dane(Poz(100, 0)) with { Waluta = "EUR" };
        var d = Nowy(dane);
        d.KosztRazem.ShouldBeNull();
        d.Zatwierdz(Teraz).Error.Code.ShouldBe("zakup.niekompletny");
        d.UstalKurs(new KursFaktury(4.25m, Dzien.AddDays(-1), "238/A/NBP/2026", "Nbp", null));
        d.KosztRazem.ShouldBe(425m);
        d.Zatwierdz(Teraz).IsSuccess.ShouldBeTrue();

        DokumentZakupu.Utworz(new DokumentZakupuId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FZ", dane with { Pozycje = [Poz(100, 23)] }, Teraz)
            .Error.Details!.ShouldContainKey("pozycje[0].vat");
    }

    [Fact]
    public void Walidacja_wskazuje_pola()
    {
        var dane = Dane(Poz(-1, 0), Poz(1.001m, 0), Poz(1, 0, 101)) with { NumerObcy = " ", DataWplywu = Dzien.AddDays(-1) };
        var bledy = DokumentZakupu.Utworz(new DokumentZakupuId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FZ", dane, Teraz).Error.Details!;
        bledy.Keys.ShouldBe(["numerObcy", "dataWplywu", "pozycje[0].netto", "pozycje[1].netto", "pozycje[2].procentVat"], ignoreOrder: true);
    }

    [Fact]
    public void Cykl_zycia_szkic_zatwierdzony_anulowany()
    {
        var d = Nowy(Dane(Poz(100, 23)));
        d.Anuluj("pomyłka", Teraz).Error.Code.ShouldBe("zakup.anulowanie_niedozwolone");
        d.PotwierdzNieDuplikat().IsSuccess.ShouldBeTrue();
        d.NieDuplikat.ShouldBeTrue();
        d.Zmien(Dane(Poz(200, 46))).IsSuccess.ShouldBeTrue();
        d.NieDuplikat.ShouldBeFalse(); // potwierdzenie dotyczy tylko sprawdzonej treści
        d.Zatwierdz(Teraz).IsSuccess.ShouldBeTrue();
        d.Zmien(Dane(Poz(1, 0))).Error.Code.ShouldBe("zakup.nie_szkic");
        d.OznaczUsuniecieSzkicu().Error.Code.ShouldBe("zakup.nie_szkic");
        d.Anuluj(" ", Teraz).Error.Code.ShouldBe("zakup.powod_anulowania");
        d.Anuluj("wpisany dwa razy", Teraz).IsSuccess.ShouldBeTrue();
        d.Status.ShouldBe(StatusDokumentuZakupu.Anulowany);
        Nowy(Dane()).Zatwierdz(Teraz).Error.Details!.ShouldContainKey("pozycje");
    }

    [Fact]
    public void Duplikaty_numer_ksef_i_kwota()
    {
        var a = Nowy(Dane(Poz(100, 23)));
        var tenSamNumer = Nowy(Dane(Poz(5, 0)) with { NumerObcy = "fv  1/2026", Dostawca = Dostawca with { Nip = "5260250274" } });
        new DuplikatNumeruDostawcy().Pasuje(a, tenSamNumer).ShouldBeTrue();
        new DuplikatNumeruDostawcy().Pasuje(a, Nowy(Dane(Poz(100, 23)) with { DataWystawienia = new DateOnly(2025, 12, 10), DataSprzedazy = null })).ShouldBeFalse();
        new DuplikatNumeruDostawcy().Pasuje(a, Nowy(Dane(Poz(100, 23)) with { Dostawca = Dostawca with { Nip = "1234563218" } })).ShouldBeFalse();

        var ksef = Dane(Poz(1, 0)) with { NumerKsef = "5260250274-20261210-ABC", NumerObcy = "X" };
        new DuplikatNumeruKsef().Pasuje(Nowy(ksef), Nowy(ksef with { NumerObcy = "Y" })).ShouldBeTrue();
        new DuplikatNumeruKsef().Pasuje(a, a).ShouldBeFalse(); // brak numeru KSeF to nie duplikat

        var kwota = new DuplikatKwoty();
        kwota.Twarde.ShouldBeFalse();
        kwota.Pasuje(a, Nowy(Dane(Poz(123, 0)) with { NumerObcy = "Z", DataWystawienia = Dzien.AddDays(7), DataSprzedazy = null })).ShouldBeTrue();
        kwota.Pasuje(a, Nowy(Dane(Poz(123, 0)) with { NumerObcy = "Z", DataWystawienia = Dzien.AddDays(8), DataSprzedazy = null })).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Zły kod", 100, 100)]
    [InlineData("paliwo", 101, 100)]
    [InlineData("paliwo", 100, -1)]
    public void Kategoria_waliduje_kod_i_procenty(string kod, decimal vat, decimal kup) =>
        KategoriaKosztu.Utworz(new KategoriaKosztuId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), kod, LocalizedText.Of("Paliwo"), "pozostale_wydatki", vat, kup, true)
            .Error.Code.ShouldBe("kategoria_kosztu.niepoprawna");
}
