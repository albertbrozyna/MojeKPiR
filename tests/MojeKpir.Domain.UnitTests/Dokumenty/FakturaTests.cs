using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Wyliczenia faktury wg art. 106e ust. 1 pkt 11–15, ust. 7–11 ustawy o VAT (t.j. Dz.U. 2026 poz. 1263; ADR-073).</summary>
public sealed class FakturaTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    // Wartości jak w danych reguły vat.zasady_faktury (testy domeny nie czytają plików reguł).
    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki", "SumaPozycji"], ["zw"], 15000m, 15, 60);

    private static readonly StronaFaktury Sprzedawca = new("Firma Sp", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");
    private static readonly StronaFaktury Nabywca = new("Klient", "1234563218", "PL", "Krzywa 2", "00-002 Kraków");

    private static DanePozycjiFaktury P(decimal ilosc, decimal cena, string stawka, string nazwa = "Usługa") => new(nazwa, "szt", ilosc, cena, stawka);

    private static DaneFaktury Dane(
        IReadOnlyList<DanePozycjiFaktury> pozycje, MetodaLiczeniaFaktury metoda = MetodaLiczeniaFaktury.OdNetto, MetodaSumowaniaVat sumowanie = MetodaSumowaniaVat.OdSumyStawki,
        StronaFaktury? sprzedawca = null, StronaFaktury? nabywca = null, string? kodZw = null, string? podstawa = null) =>
        new(new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 15), sprzedawca ?? Sprzedawca, nabywca ?? Nabywca, null, metoda, sumowanie, pozycje,
            PodstawaZwolnieniaKod: kodZw, PodstawaZwolnienia: podstawa);

    private static Faktura Nowa(DaneFaktury dane) =>
        Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "fv", dane, Zasady, Teraz).Value;

    [Fact]
    public void Od_netto_kwota_podatku_od_sumy_wartosci_w_stawce_z_zaokragleniem_do_grosza()
    {
        // 3 × 0,10 zł × 23%: od sumy w stawce 0,30 × 23% = 0,069 → 0,07 (art. 106e ust. 1 pkt 14, ust. 11).
        var f = Nowa(Dane([P(1, 0.10m, "23"), P(1, 0.10m, "23"), P(1, 0.10m, "23")]));

        f.Podsumowanie.ShouldHaveSingleItem().ShouldBe(new SumaStawki("23", 0.30m, 0.07m, 0.37m));
        f.Pozycje.ShouldAllBe(p => p.KwotaVat == null);
        (f.NettoRazem, f.VatRazem, f.BruttoRazem).ShouldBe((0.30m, 0.07m, 0.37m));
        f.TypDokumentu.ShouldBe("FV");
        f.Status.ShouldBe(StatusFaktury.Szkic);
        f.DomainEvents.OfType<FakturaUtworzona>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Suma_kwot_podatku_pozycji_moze_roznic_sie_od_liczenia_od_sumy()
    {
        // Art. 106e ust. 10: 3 × round(0,10 × 23%) = 3 × 0,02 = 0,06.
        var f = Nowa(Dane([P(1, 0.10m, "23"), P(1, 0.10m, "23"), P(1, 0.10m, "23")], sumowanie: MetodaSumowaniaVat.SumaPozycji));

        f.Pozycje.ShouldAllBe(p => p.KwotaVat == 0.02m);
        f.Podsumowanie.ShouldHaveSingleItem().ShouldBe(new SumaStawki("23", 0.30m, 0.06m, 0.36m));
    }

    [Fact]
    public void Od_brutto_podatek_wg_wzoru_z_ust_7_a_netto_jako_roznica_ust_9()
    {
        // 123,00 brutto × 23 / 123 = 23,00; 100 brutto 8%: 100 × 8 / 108 = 7,407… → 7,41; netto 92,59.
        var f = Nowa(Dane([P(1, 123m, "23"), P(2, 50m, "8")], MetodaLiczeniaFaktury.OdBrutto));

        f.Podsumowanie.ShouldBe([new SumaStawki("23", 100m, 23m, 123m), new SumaStawki("8", 92.59m, 7.41m, 100m)]);
        f.BruttoRazem.ShouldBe(223m);
        f.Pozycje[1].Wartosc.ShouldBe(100m);
    }

    [Fact]
    public void Polowa_grosza_zaokraglana_w_gore_ponizej_pomijana()
    {
        // 0,50 × 1 zł × 23% = 0,115 → 0,12 (końcówka 0,5 gr w górę); 0,02 × 23% = 0,0046 → 0,00.
        Nowa(Dane([P(0.5m, 1m, "23")])).VatRazem.ShouldBe(0.12m);
        Nowa(Dane([P(1, 0.02m, "23")])).VatRazem.ShouldBe(0m);
        // Wartość pozycji też w groszach: 3 × 0,3333 = 0,9999 → 1,00.
        Nowa(Dane([P(3, 0.3333m, "8")])).Pozycje[0].Wartosc.ShouldBe(1.00m);
    }

    [Fact]
    public void Stawki_zwolnione_i_zero_bez_podatku_w_osobnych_grupach_po_stawkach_procentowych()
    {
        var f = Nowa(Dane([P(1, 10m, "zw"), P(1, 10m, "0"), P(1, 10m, "5"), P(1, 10m, "23")], kodZw: "art113ust1", podstawa: "art. 113 ust. 1 ustawy o VAT"));

        f.Podsumowanie.Select(s => s.StawkaVat).ShouldBe(["23", "5", "0", "zw"]);
        f.Podsumowanie.Single(s => s.StawkaVat == "zw").ShouldBe(new SumaStawki("zw", 10m, 0m, 10m));
        f.Podsumowanie.Single(s => s.StawkaVat == "0").Vat.ShouldBe(0m);
        f.VatRazem.ShouldBe(2.80m);
    }

    [Fact]
    public void Wlasnosc_suma_pozycji_rowna_sumie_stawek_i_brak_ujemnych_kwot()
    {
        var los = new Random(2026);
        string[] stawki = ["23", "8", "5", "0", "zw"];
        for (var i = 0; i < 300; i++)
        {
            var pozycje = Enumerable.Range(0, los.Next(1, 8))
                .Select(_ => P(decimal.Round((decimal)los.NextDouble() * 50m + 0.0001m, 4), decimal.Round((decimal)los.NextDouble() * 1000m, 4), stawki[los.Next(stawki.Length)]))
                .ToList();
            foreach (var metoda in new[] { MetodaLiczeniaFaktury.OdNetto, MetodaLiczeniaFaktury.OdBrutto })
            {
                foreach (var sumowanie in new[] { MetodaSumowaniaVat.OdSumyStawki, MetodaSumowaniaVat.SumaPozycji })
                {
                    var (wyliczone, sumy) = Faktura.Przelicz(pozycje, metoda, sumowanie, Zasady);
                    sumy.Sum(s => metoda == MetodaLiczeniaFaktury.OdNetto ? s.Netto : s.Brutto).ShouldBe(wyliczone.Sum(p => p.Wartosc));
                    sumy.ShouldAllBe(s => s.Netto >= 0 && s.Vat >= 0 && s.Brutto == s.Netto + s.Vat);
                    sumy.ShouldAllBe(s => decimal.Round(s.Vat, 2) == s.Vat && decimal.Round(s.Netto, 2) == s.Netto);
                }
            }
        }
    }

    [Fact]
    public void Walidacja_pozycji_stawki_i_metody_sumowania_z_zasad()
    {
        var bledna = Faktura.UtworzSzkic(
            new FakturaId(Guid.CreateVersion7()), Tenant, "FV", Dane([P(0, 1m, "23"), P(1, -1m, "23"), P(1, 1m, "np"), new DanePozycjiFaktury(" ", null, 1, 1, "8")]), Zasady, Teraz);
        bledna.Error.Code.ShouldBe("faktura.niepoprawna");
        bledna.Error.Details!.Keys.ShouldBe(["pozycje[0].ilosc", "pozycje[1].cenaJednostkowa", "pozycje[2].stawkaVat", "pozycje[3].nazwa"], ignoreOrder: true);

        var tylkoOdSumy = Zasady with { MetodyVatDozwolone = ["OdSumyStawki"] };
        Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FV", Dane([P(1, 1, "23")], sumowanie: MetodaSumowaniaVat.SumaPozycji), tylkoOdSumy, Teraz)
            .Error.Details!.ShouldContainKey("metodaSumowaniaVat");
    }

    [Fact]
    public void Wystawienie_wymaga_kompletnosci_i_podstawy_zwolnienia()
    {
        var bezNabywcy = Nowa(Dane([P(1, 1, "23")]) with { Nabywca = null });
        bezNabywcy.Wystaw("FV/1/2026", Zasady, Teraz).Error.Code.ShouldBe("faktura.niekompletna");

        var bezPozycji = Nowa(Dane([]));
        bezPozycji.SprawdzGotowoscDoWystawienia(Zasady).Error.Details!.ShouldContainKey("pozycje");

        var bezNipSprzedawcy = Nowa(Dane([P(1, 1, "23")], sprzedawca: Sprzedawca with { Nip = null }));
        bezNipSprzedawcy.SprawdzGotowoscDoWystawienia(Zasady).Error.Details!.ShouldContainKey("sprzedawca");

        var zwolniona = Nowa(Dane([P(1, 1, "zw")]));
        zwolniona.Wystaw("FV/1/2026", Zasady, Teraz).Error.Code.ShouldBe("faktura.podstawa_zwolnienia");
        zwolniona.Numer.ShouldBeNull();

        Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FV", Dane([P(1, 1, "zw")], kodZw: "art43ust1"), Zasady, Teraz)
            .Error.Details!.ShouldContainKey("podstawaZwolnienia");
    }

    [Fact]
    public void Wystawiona_faktura_jest_niezmienna_i_nie_mozna_jej_usunac()
    {
        var f = Nowa(Dane([P(2, 100m, "23")]));
        f.Wystaw(" FV/7/12/2026 ", Zasady, Teraz).IsSuccess.ShouldBeTrue();

        f.Status.ShouldBe(StatusFaktury.Wystawiona);
        f.Numer.ShouldBe("FV/7/12/2026");
        f.WystawionoO.ShouldBe(Teraz);
        var zdarzenie = f.DomainEvents.OfType<FakturaWystawiona>().ShouldHaveSingleItem();
        (zdarzenie.Numer, zdarzenie.NettoRazem, zdarzenie.VatRazem, zdarzenie.BruttoRazem).ShouldBe(("FV/7/12/2026", 200m, 46m, 246m));

        f.Zmien(Dane([P(1, 1m, "23")]), Zasady).Error.Code.ShouldBe("faktura.wystawiona");
        f.Wystaw("FV/8/12/2026", Zasady, Teraz).Error.Code.ShouldBe("faktura.wystawiona");
        f.OznaczUsuniecieSzkicu().Error.Code.ShouldBe("faktura.wystawiona");
        f.BruttoRazem.ShouldBe(246m);
        f.Numer.ShouldBe("FV/7/12/2026");
    }

    [Fact]
    public void Zmiana_szkicu_przelicza_sumy_i_normalizuje_strony()
    {
        var f = Nowa(Dane([P(1, 100m, "23")]));
        f.Zmien(Dane([P(1, 100m, "8")], nabywca: new StronaFaktury(" Klient ", " 123-456-32-18 ", "pl", " Krzywa 2 ", " ")), Zasady).IsSuccess.ShouldBeTrue();

        f.VatRazem.ShouldBe(8m);
        f.Nabywca.ShouldBe(new StronaFaktury("Klient", "1234563218", "PL", "Krzywa 2", null));
        f.DomainEvents.OfType<FakturaZmieniona>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Procent_stawki_tylko_dla_kluczy_liczbowych()
    {
        Faktura.ProcentStawki("23").ShouldBe(23m);
        Faktura.ProcentStawki("zw").ShouldBeNull();
        Zasady.Zaokraglij(-0.005m).ShouldBe(-0.01m);
    }
}
