using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Faktury zaliczkowe, końcowe i proformy (05b-3, ADR-077; art. 106f ustawy o VAT).</summary>
public sealed class ZamowienieFakturyTests
{
    private static readonly DateOnly Dzien = new(2026, 12, 20);
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki", "SumaPozycji"], ["zw"], 15000m, 15, 60);
    private static readonly StronaFaktury Strona = new("Firma", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");

    private static DaneFaktury Dane(decimal? kwota, IReadOnlyList<ZaliczkaFaktury>? zaliczki = null, params DanePozycjiFaktury[] pozycje) =>
        new(Dzien, null, Strona, Strona, null, MetodaLiczeniaFaktury.OdNetto, MetodaSumowaniaVat.OdSumyStawki, pozycje, KwotaZaliczki: kwota, Zaliczki: zaliczki);

    private static DanePozycjiFaktury P(decimal cena, string stawka = "23") => new("Usługa", "szt.", 1m, cena, stawka);

    private static Faktura Zaliczka(decimal kwota, params DanePozycjiFaktury[] pozycje)
    {
        var f = Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FZAL", Dane(kwota, null, pozycje), Zasady, Teraz, RodzajFaktury.Zaliczkowa).Value;
        f.Wystaw("ZAL/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        return f;
    }

    private static ZaliczkaFaktury Stan(Faktura f) => new(f.Numer!, f.DataWystawienia, null, f.PodsumowaniePo);

    private static Result<Faktura> Kolejny(RodzajFaktury rodzaj, Faktura ostatnia, params ZaliczkaFaktury[] zaliczki) =>
        Faktura.UtworzKolejnyWZamowieniu(new FakturaId(Guid.CreateVersion7()), "X", rodzaj, ostatnia, zaliczki, Dzien, Zasady, Teraz);

    [Fact]
    public void Podatek_od_zaliczki_liczony_jest_w_stu_a_pozycje_opisuja_zamowienie()
    {
        var f = Zaliczka(300m, P(1000m)); // zamówienie 1230 brutto
        f.Podsumowanie.ShouldHaveSingleItem().ShouldBe(new SumaStawki("23", 243.90m, 56.10m, 300m)); // 300 × 23 / 123 = 56,0976
        f.Zamowienie!.Wartosc.ShouldHaveSingleItem().Brutto.ShouldBe(1230m);
        (f.ZamowienieId, f.NrWZamowieniu).ShouldBe((f.Id.Value, 1));
    }

    [Theory]
    [InlineData("0.01")]
    [InlineData("100.00")]
    [InlineData("1337.77")]
    [InlineData("1769.99")]
    public void Rozklad_na_stawki_sumuje_sie_do_kwoty_i_nie_przekracza_zadnej_stawki(string kwota)
    {
        var zaplata = decimal.Parse(kwota, System.Globalization.CultureInfo.InvariantCulture);
        var f = Zaliczka(zaplata, P(1000m), P(500m, "8")); // 1230 + 540 = 1770
        f.BruttoRazem.ShouldBe(zaplata);
        f.Podsumowanie.ShouldAllBe(s => s.Brutto <= (s.StawkaVat == "23" ? 1230m : 540m) && s.Netto + s.Vat == s.Brutto);
        Kolejny(RodzajFaktury.Koncowa, f, Stan(f)).Value.BruttoRazem.ShouldBe(1770m - zaplata);
    }

    [Fact]
    public void Koncowa_dzieli_calosc_sprzedazy_na_stawki_ryczaltu_przejete_z_zaliczki()
    {
        var zaliczka = Zaliczka(300m, P(1000m) with { StawkaRyczaltu = "12" }, P(500m) with { StawkaRyczaltu = "3" });
        var koncowa = Kolejny(RodzajFaktury.Koncowa, zaliczka, Stan(zaliczka)).Value;
        MojeKpir.Domain.Ryczalt.PodzialPrzychodu.Faktury(koncowa, null).ShouldBe(new Dictionary<string, decimal> { ["12"] = 1000m, ["3"] = 500m }, true);
    }

    [Fact]
    public void Koncowa_pomniejsza_wartosc_i_podatek_o_zaliczki_a_przychodem_jest_calosc()
    {
        var pierwsza = Zaliczka(300m, P(1000m));
        var druga = Kolejny(RodzajFaktury.Zaliczkowa, pierwsza, Stan(pierwsza)).Value;
        druga.BruttoRazem.ShouldBe(930m); // domyślnie cała pozostała kwota
        druga.Zmien(Dane(200m, [Stan(pierwsza)], P(1000m)), Zasady).IsSuccess.ShouldBeTrue();
        Kolejny(RodzajFaktury.Koncowa, druga, Stan(pierwsza)).Error.Code.ShouldBe("faktura.zamowienie_w_toku");
        druga.Wystaw("ZAL/2", Zasady, Teraz).IsSuccess.ShouldBeTrue();

        var koncowa = Kolejny(RodzajFaktury.Koncowa, druga, Stan(pierwsza), Stan(druga)).Value;
        // 230 − 56,10 − 37,40 VAT; 1000 − 243,90 − 162,60 netto
        koncowa.Podsumowanie.ShouldHaveSingleItem().ShouldBe(new SumaStawki("23", 593.50m, 136.50m, 730m));
        koncowa.WartoscSprzedazy.ShouldHaveSingleItem().Netto.ShouldBe(1000m);
        koncowa.Zamowienie!.Zaliczki.Select(z => z.Numer).ShouldBe(["ZAL/1", "ZAL/2"]);
        koncowa.Wystaw("FV/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        Kolejny(RodzajFaktury.Zaliczkowa, koncowa).Error.Code.ShouldBe("faktura.zamowienie_rozliczone");
    }

    [Fact]
    public void Suma_zaliczek_nie_przekracza_zamowienia_a_zaliczka_na_calosc_zamyka_lancuch()
    {
        Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FZAL", Dane(1230.01m, null, P(1000m)), Zasady, Teraz, RodzajFaktury.Zaliczkowa)
            .Error.Details!.ShouldContainKey("kwotaZaliczki");
        var calosc = Zaliczka(1230m, P(1000m));
        Kolejny(RodzajFaktury.Zaliczkowa, calosc, Stan(calosc)).Error.Code.ShouldBe("faktura.zaliczki_calosc");
        Kolejny(RodzajFaktury.Koncowa, calosc, Stan(calosc)).Error.Code.ShouldBe("faktura.zaliczki_calosc");
    }

    [Fact]
    public void Szkic_zaliczki_bez_kwoty_nie_daje_sie_wystawic_a_zwykla_faktura_jej_nie_przyjmuje()
    {
        var f = Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FZAL", Dane(null, null, P(1000m)), Zasady, Teraz, RodzajFaktury.Zaliczkowa).Value;
        f.BruttoRazem.ShouldBe(0m);
        f.Wystaw("ZAL/1", Zasady, Teraz).Error.Details!.ShouldContainKey("kwotaZaliczki");
        Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FV", Dane(1m, null, P(1000m)), Zasady, Teraz).Error.Details!.ShouldContainKey("kwotaZaliczki");
        Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FROZ", Dane(null, null, P(1000m)), Zasady, Teraz, RodzajFaktury.Koncowa)
            .Error.Code.ShouldBe("faktura.koncowa_z_zaliczek");
    }

    [Fact]
    public void Korekta_zaliczki_liczy_roznice_kwoty_a_koncowa_bierze_stan_po_korekcie()
    {
        var zaliczka = Zaliczka(300m, P(1000m));
        var korekta = Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", zaliczka, null, Dzien, Teraz).Value;
        korekta.BruttoRazem.ShouldBe(0m);
        korekta.Zmien(Dane(100m, null, P(1000m)) with { PrzyczynaKorekty = new("zwrot_zaplaty", CharakterPrzyczynyKorekty.Nastepcza, null) }, Zasady).IsSuccess.ShouldBeTrue();
        korekta.BruttoRazem.ShouldBe(-200m);
        korekta.Wystaw("KOR/1", Zasady, Teraz).IsSuccess.ShouldBeTrue(); // te same pozycje, inna kwota — to jest zmiana

        var koncowa = Kolejny(RodzajFaktury.Koncowa, zaliczka, new ZaliczkaFaktury("ZAL/1", Dzien, null, korekta.PodsumowaniePo)).Value;
        koncowa.BruttoRazem.ShouldBe(1130m);
    }

    [Fact]
    public void Proforma_daje_fakture_albo_zaliczke_i_nie_podlega_korekcie()
    {
        var pro = Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "PRO", Dane(null, null, P(1000m)), Zasady, Teraz, RodzajFaktury.Proforma).Value;
        Faktura.UtworzZProformy(new FakturaId(Guid.CreateVersion7()), "FV", RodzajFaktury.Podstawowa, pro, Dzien, Zasady, Teraz).Error.Code.ShouldBe("faktura.nie_proforma");
        pro.Wystaw("PRO/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", pro, null, Dzien, Teraz).Error.Code.ShouldBe("faktura.korekta_proformy");

        var fv = Faktura.UtworzZProformy(new FakturaId(Guid.CreateVersion7()), "FV", RodzajFaktury.Podstawowa, pro, Dzien, Zasady, Teraz).Value;
        (fv.Status, fv.BruttoRazem, fv.ProformaId).ShouldBe((StatusFaktury.Szkic, 1230m, pro.Id.Value));
        var zal = Faktura.UtworzZProformy(new FakturaId(Guid.CreateVersion7()), "FZAL", RodzajFaktury.Zaliczkowa, pro, Dzien, Zasady, Teraz).Value;
        (zal.BruttoRazem, zal.Zamowienie!.KwotaZaplaty).ShouldBe((1230m, 1230m));
    }

    [Fact]
    public void Koncowa_z_mniejsza_sprzedaza_niz_zaliczki_wymaga_korekty_zaliczek()
    {
        var zaliczka = Zaliczka(600m, P(1000m));
        var koncowa = Kolejny(RodzajFaktury.Koncowa, zaliczka, Stan(zaliczka)).Value;
        koncowa.Zmien(Dane(null, [Stan(zaliczka)], P(400m)), Zasady).Error.Details!.ShouldContainKey("pozycje");
    }
}
