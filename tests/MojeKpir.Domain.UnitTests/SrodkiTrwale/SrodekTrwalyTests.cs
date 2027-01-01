using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Domain.UnitTests.SrodkiTrwale;

/// <summary>Karta i plan amortyzacji (art. 22f–22m ustawy o PIT, ADR-072): przypadki brzegowe wyliczeń i walidacji z danych reguł.</summary>
public sealed class SrodekTrwalyTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    private static readonly IReadOnlyList<MetodaAmortyzacji> Metody =
    [
        new("liniowa", "art. 22i", AlgorytmAmortyzacji.Liniowy, [RodzajSrodkaTrwalego.SrodekTrwaly], StawkaZWykazu: true, MaksWspolczynnik: 2m),
        new("degresywna", "art. 22k ust. 1", AlgorytmAmortyzacji.Degresywny, [RodzajSrodkaTrwalego.SrodekTrwaly], ["3", "4", "5", "6", "7", "8"], ["741"], StawkaZWykazu: true, MaksWspolczynnik: 2m),
        new("indywidualna", "art. 22j", AlgorytmAmortyzacji.Liniowy, [RodzajSrodkaTrwalego.SrodekTrwaly],
            Warianty: [new("gr_3_6_8_do_25000", "24 m-ce", ["3", "4", "5", "6", "8"], WartoscDo: 25000m, MinMiesiecy: 24)], WymaganeOswiadczenia: ["uzywany_lub_ulepszony"]),
        new("wnip_liniowa", "art. 22m", AlgorytmAmortyzacji.Liniowy, [RodzajSrodkaTrwalego.Wnip],
            Warianty: [new("licencje", "24 m-ce", MinMiesiecy: 24), new("spoldzielcze", "2,5%", StalaStawkaProc: 2.5m)]),
        new("jednorazowa_niskocenna", "art. 22f ust. 3", AlgorytmAmortyzacji.Jednorazowy, [RodzajSrodkaTrwalego.SrodekTrwaly, RodzajSrodkaTrwalego.Wnip],
            MaksWartosc: 10000m, MiesiacOdpisu: MiesiacOdpisuJednorazowego.PrzyjecieLubNastepny),
        new("jednorazowa_de_minimis", "art. 22k ust. 7", AlgorytmAmortyzacji.Jednorazowy, [RodzajSrodkaTrwalego.SrodekTrwaly], ["3", "4", "5", "6", "7", "8"], ["741"],
            LimitRoczny: true, MiesiacOdpisu: MiesiacOdpisuJednorazowego.OdWprowadzeniaWRoku, WymaganeOswiadczenia: ["maly_podatnik"]),
    ];

    private static readonly IReadOnlyList<PozycjaWykazuStawek> Wykaz =
    [
        new("04", 10m, "4", "Maszyny ogólnego zastosowania"),
        new("04", 30m, "487", "Zespoły komputerowe"),
        new("07", 20m, "741", "Samochody osobowe"),
        new("07", 20m, "742", "Samochody ciężarowe"),
        new("01", 2.5m, "10", "Budynki niemieszkalne"),
        new("01", 10m, "103", "Kioski towarowe"),
    ];

    private static readonly KontekstAmortyzacji Kontekst = new(Metody, Wykaz, s => s is "487" or "491" or "741" or "742" or "103" or "010");

    private static DaneSrodkaTrwalego Dane(decimal wartosc = 12000m, string metoda = "liniowa", string kst = "487", decimal? stawka = 30m) => new(
            RodzajSrodkaTrwalego.SrodekTrwaly, "ST/1", "Serwer", kst, new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 10), new DateOnly(2026, 3, 15), wartosc,
            "FV 1/2026", metoda, StawkaWykazuProc: stawka);

    private static SrodekTrwaly Przyjmij(DaneSrodkaTrwalego dane, KontekstAmortyzacji? kontekst = null)
    {
        var wynik = SrodekTrwaly.Przyjmij(new SrodekTrwalyId(Guid.CreateVersion7()), Tenant, dane, kontekst ?? Kontekst, Teraz);
        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? string.Join("; ", wynik.Error.Details?.SelectMany(d => d.Value) ?? [wynik.Error.Message]) : null);
        return wynik.Value;
    }

    [Fact]
    public void Liniowa_zaczyna_od_miesiaca_po_wprowadzeniu_i_sumuje_sie_do_wartosci()
    {
        var plan = Przyjmij(Dane(12000m)).Plan();

        plan[0].ShouldBe(new PozycjaPlanuAmortyzacji(2026, 4, 300m, 300m, 11700m));
        plan.Count.ShouldBe(40);
        plan.Sum(p => p.Kwota).ShouldBe(12000m);
        plan[^1].WartoscNetto.ShouldBe(0m);
    }

    [Fact]
    public void Zaokragla_do_groszy_a_ostatni_odpis_wyrownuje()
    {
        var plan = Przyjmij(Dane(10000.01m) with { SymbolKst = "742", StawkaWykazuProc = 20m }).Plan();

        plan[0].Kwota.ShouldBe(166.67m);
        plan.Sum(p => p.Kwota).ShouldBe(10000.01m);
        plan[^1].Kwota.ShouldBe(10000.01m - (166.67m * (plan.Count - 1)));
        plan.ShouldAllBe(p => p.Kwota > 0 && decimal.Round(p.Kwota, 2) == p.Kwota);
    }

    [Fact]
    public void Degresywna_przechodzi_na_liniowa_gdy_kwota_degresywna_spada_ponizej_liniowej()
    {
        var dane = Dane(100000m, "degresywna", "742", 20m) with { DataPrzyjecia = new DateOnly(2025, 12, 5), DataNabycia = new DateOnly(2025, 12, 1), DataWprowadzenia = new DateOnly(2025, 12, 5), Wspolczynnik = 2m };
        var srodek = Przyjmij(dane);
        var plan = srodek.Plan();
        decimal Rok(int r) => plan.Where(p => p.Rok == r).Sum(p => p.Kwota);

        srodek.StawkaProc.ShouldBe(40m);
        plan[0].ShouldBe(new PozycjaPlanuAmortyzacji(2026, 1, 3333.33m, 3333.33m, 96666.67m));
        Rok(2026).ShouldBe(39999.96m);
        Rok(2027).ShouldBe(24000m);
        plan.First(p => p.Rok == 2028).Kwota.ShouldBe(1666.67m);
        Rok(2026).ShouldBeGreaterThan(20000m);
        Rok(2027).ShouldBeGreaterThan(20000m);
        plan.Sum(p => p.Kwota).ShouldBe(100000m);
    }

    [Fact]
    public void Degresywna_niedostepna_dla_samochodu_osobowego()
    {
        var wynik = SrodekTrwaly.Przyjmij(new SrodekTrwalyId(Guid.CreateVersion7()), Tenant, Dane(50000m, "degresywna", "741", 20m), Kontekst, Teraz);

        wynik.Error.Details!.ShouldContainKey("metoda");
    }

    [Fact]
    public void Zwiekszenie_wartosci_dziala_od_miesiaca_nastepnego()
    {
        var srodek = Przyjmij(Dane(12000m) with { SymbolKst = "742", StawkaWykazuProc = 20m });

        srodek.ZwiekszWartosc(new DateOnly(2026, 5, 10), 2400m, "Ulepszenie FV 7/2026").IsSuccess.ShouldBeTrue();
        var plan = srodek.Plan();

        plan.Single(p => p is { Rok: 2026, Miesiac: 5 }).Kwota.ShouldBe(200m);
        plan.Single(p => p is { Rok: 2026, Miesiac: 6 }).Kwota.ShouldBe(240m);
        plan.Sum(p => p.Kwota).ShouldBe(14400m);
        srodek.Wartosc.ShouldBe(14400m);
    }

    private static UlgaFirmy Zawieszenie(DateOnly od, DateOnly? doDnia) => UlgaFirmy.Utworz(new(Guid.CreateVersion7()), Tenant, ZawieszenieDzialalnosci.Rodzaj, od, doDnia).Value;

    [Theory]
    [InlineData("liniowa")]
    [InlineData("degresywna")]
    public void Zawieszenie_przesuwa_plan_od_miesiaca_po_zawieszeniu_do_wznowienia(string metoda)
    {
        var bez = Przyjmij(Dane(12000m, metoda)).Plan();
        var srodek = Przyjmij(Dane(12000m, metoda));
        srodek.UwzglednijZawieszenia([Zawieszenie(new(2026, 6, 1), new(2026, 9, 14))]);
        var plan = srodek.Plan();

        // Czerwiec to miesiąc zawieszenia, wrzesień — wznowienia: oba z odpisem; lipiec i sierpień bez.
        plan.Take(5).Select(p => p.Miesiac).ShouldBe([4, 5, 6, 9, 10]);
        plan.Sum(p => p.Kwota).ShouldBe(bez.Sum(p => p.Kwota));
        plan[^1].WartoscNetto.ShouldBe(0m);
        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 7)).Value.ShouldBeNull();
    }

    [Fact]
    public void Zawieszenie_nie_cofa_zaksiegowanych_odpisow_i_nie_zostawia_zaleglych_przy_sprzedazy()
    {
        var srodek = Przyjmij(Dane());
        srodek.UwzglednijZawieszenia([Zawieszenie(new(2026, 4, 10), null)]);
        foreach (var m in new[] { 4, 5 })
        {
            // Maj naliczono, zanim zapisano zawieszenie.
            srodek.DodajOdpis(new MiesiacAmortyzacji(2026, m), 300m, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        }

        srodek.Plan().Select(p => p.Miesiac).ShouldBe([4, 5]);
        srodek.Zbyj(new DateOnly(2026, 11, 5), true, "FV 1").IsSuccess.ShouldBeTrue();
        srodek.KosztPrzyZbyciu(null, false).Value.ShouldBe(11_400m);
    }

    [Fact]
    public void Odpis_kwartalny_pomija_miesiace_zawieszenia()
    {
        var srodek = Przyjmij(Dane() with { OkresOdpisow = OkresOdpisow.Kwartalny });
        srodek.UwzglednijZawieszenia([Zawieszenie(new(2026, 4, 10), new(2026, 5, 31))]);
        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 6)).Value.ShouldBe(600m);
    }

    [Fact]
    public void Likwidacja_w_trakcie_roku_konczy_plan_w_miesiacu_likwidacji()
    {
        var srodek = Przyjmij(Dane());

        srodek.Zbyj(new DateOnly(2026, 7, 20), false, "Protokół likwidacji 1/2026").IsSuccess.ShouldBeTrue();

        srodek.Status.ShouldBe(StatusSrodkaTrwalego.Zlikwidowany);
        srodek.Plan()[^1].ShouldBe(new PozycjaPlanuAmortyzacji(2026, 7, 300m, 1200m, 10800m));
        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 8)).Value.ShouldBeNull();
        srodek.ZwiekszWartosc(new DateOnly(2026, 8, 1), 10m, "x").Error.Code.ShouldBe("st.zbyty");
    }

    [Fact]
    public void Odpisy_kwartalne_ksiegowane_na_koniec_kwartalu_i_kolejno()
    {
        var srodek = Przyjmij(Dane() with { OkresOdpisow = OkresOdpisow.Kwartalny });

        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 4)).Value.ShouldBeNull();
        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 6)).Value.ShouldBe(900m);
        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 9)).Error.Code.ShouldBe("st.zalegly_odpis");

        srodek.DodajOdpis(new MiesiacAmortyzacji(2026, 6), 900m, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 6)).Value.ShouldBeNull();
        srodek.DoZaksiegowania(new MiesiacAmortyzacji(2026, 9)).Value.ShouldBe(900m);
        srodek.Umorzenie.ShouldBe(900m);
    }

    [Fact]
    public void Po_pierwszym_odpisie_karta_jest_niezmienialna_a_odpisy_nie_przekraczaja_wartosci()
    {
        var srodek = Przyjmij(Dane(600m));
        srodek.DodajOdpis(new MiesiacAmortyzacji(2026, 4), 300m, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();

        srodek.Zmien(Dane(700m), Kontekst).Error.Code.ShouldBe("st.po_pierwszym_odpisie");
        srodek.MoznaUsunac().IsFailure.ShouldBeTrue();
        srodek.DodajOdpis(new MiesiacAmortyzacji(2026, 5), 300.01m, Guid.CreateVersion7()).Error.Code.ShouldBe("st.odpis_ponad_wartosc");
        srodek.DodajOdpis(new MiesiacAmortyzacji(2026, 5), 300m, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        srodek.Status.ShouldBe(StatusSrodkaTrwalego.Zamortyzowany);
        srodek.Zbyj(new DateOnly(2026, 4, 30), true, "FV sprzedaży").Error.Code.ShouldBe("st.zbycie_przed_odpisami");
    }

    [Fact]
    public void Jednorazowa_niskocenna_w_miesiacu_przyjecia_albo_nastepnym_do_progu()
    {
        var dane = Dane(8000m, "jednorazowa_niskocenna", "487", null);

        Przyjmij(dane).Plan().ShouldBe([new PozycjaPlanuAmortyzacji(2026, 3, 8000m, 8000m, 0m)]);
        Przyjmij(dane with { MiesiacOdpisuJednorazowego = new DateOnly(2026, 4, 1) }).Plan()[0].Miesiac.ShouldBe(4);

        Bledy(dane with { MiesiacOdpisuJednorazowego = new DateOnly(2026, 5, 1) }).ShouldContainKey("miesiacOdpisuJednorazowego");
        Bledy(dane with { WartoscPoczatkowa = 10000.01m }).ShouldContainKey("wartoscPoczatkowa");
    }

    [Fact]
    public void De_minimis_wymaga_oswiadczenia_i_miesci_sie_w_limicie_rocznym()
    {
        var dane = Dane(150000m, "jednorazowa_de_minimis", "487", null);
        var zLimitem = Kontekst with { LimitRoczny = 213000m, WykorzystanyLimit = 70000m };

        Bledy(dane, zLimitem).ShouldContainKey("oswiadczenia");
        Bledy(dane with { Oswiadczenia = ["maly_podatnik"] }, zLimitem).ShouldContainKey("wartoscPoczatkowa");
        Bledy(dane with { Oswiadczenia = ["maly_podatnik"] }, Kontekst).ShouldContainKey("metoda");
        Przyjmij(dane with { Oswiadczenia = ["maly_podatnik"], MiesiacOdpisuJednorazowego = new DateOnly(2026, 11, 1) }, zLimitem with { WykorzystanyLimit = 63000m })
            .Plan().Single().Miesiac.ShouldBe(11);
    }

    [Fact]
    public void Stawka_z_wykazu_wspolczynnik_i_kst_walidowane_danymi()
    {
        Bledy(Dane(stawka: 25m)).ShouldContainKey("stawkaWykazuProc");
        Przyjmij(Dane(stawka: 10m)).StawkaProc.ShouldBe(10m);
        Bledy(Dane(stawka: 30m) with { Wspolczynnik = 2.5m }).ShouldContainKey("wspolczynnik");
        Przyjmij(Dane(stawka: 30m) with { Wspolczynnik = 0.5m }).StawkaProc.ShouldBe(15m);
        Bledy(Dane(kst: "999")).ShouldContainKey("symbolKst");
        Bledy(Dane(kst: "010")).ShouldContainKey("stawkaWykazuProc");
        Przyjmij(Dane(kst: "103", stawka: 2.5m)).StawkaProc.ShouldBe(2.5m);
    }

    [Fact]
    public void Stawka_indywidualna_i_wnip_wg_okresu_minimalnego()
    {
        var indywidualna = Dane(20000m, "indywidualna", "491", null) with { Wariant = "gr_3_6_8_do_25000", StawkaProc = 50m, Oswiadczenia = ["uzywany_lub_ulepszony"] };
        Przyjmij(indywidualna).Plan().Count.ShouldBe(24);
        Bledy(indywidualna with { StawkaProc = 50.01m }).ShouldContainKey("stawkaProc");
        Bledy(indywidualna with { WartoscPoczatkowa = 25000.01m }).ShouldContainKey("wariant");

        var wnip = new DaneSrodkaTrwalego(
            RodzajSrodkaTrwalego.Wnip, "WNiP/1", "Licencja ERP", null, new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 5), new DateOnly(2026, 1, 5), 24000m, null,
            "wnip_liniowa", "licencje", StawkaProc: 50m);
        Przyjmij(wnip).Plan()[0].ShouldBe(new PozycjaPlanuAmortyzacji(2026, 2, 1000m, 1000m, 23000m));
        Przyjmij(wnip with { Wariant = "spoldzielcze" }).StawkaProc.ShouldBe(2.5m);
        Bledy(wnip with { SymbolKst = "487" }).ShouldContainKey("symbolKst");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Plan_dla_losowych_danych_sumuje_sie_do_wartosci_bez_ujemnych_odpisow(int ziarno)
    {
        var los = new Random(ziarno);
        for (var i = 0; i < 200; i++)
        {
            var wartosc = Math.Round((decimal)los.NextDouble() * 500000m, 2) + 0.01m;
            var stawka = new[] { 2.5m, 10m, 14m, 20m, 30m }[los.Next(5)];
            var algorytm = (AlgorytmAmortyzacji)los.Next(1, 3);
            var wsp = algorytm == AlgorytmAmortyzacji.Degresywny ? 2m : 1m;
            var zwiekszenia = los.Next(3) == 0 ? new[] { (new MiesiacAmortyzacji(2027, los.Next(1, 13)), 1000.55m) } : [];
            var plan = AlgorytmyAmortyzacji.Dla(algorytm).Plan(new ParametryPlanu(algorytm, wartosc, stawka * wsp, stawka, new MiesiacAmortyzacji(2026, los.Next(1, 13)), null, zwiekszenia));

            plan.Sum(p => p.Kwota).ShouldBe(wartosc + zwiekszenia.Sum(z => z.Item2));
            plan.ShouldAllBe(p => p.Kwota > 0 && p.WartoscNetto >= 0);
            if (algorytm == AlgorytmAmortyzacji.Degresywny && plan.Count > 12)
            {
                plan.Where(p => p.Rok == 2026).Average(p => p.Kwota).ShouldBeGreaterThanOrEqualTo(Math.Round(wartosc * stawka / 1200m, 2) - 0.01m);
            }
        }
    }

    private static IReadOnlyDictionary<string, string[]> Bledy(DaneSrodkaTrwalego dane, KontekstAmortyzacji? kontekst = null) =>
        SrodekTrwaly.Przyjmij(new SrodekTrwalyId(Guid.CreateVersion7()), Tenant, dane, kontekst ?? Kontekst, Teraz).Error.Details!;


    [Fact]
    public void Dane_ewidencji_mozna_uzupelnic_po_odpisie_a_przyczyna_musi_pasowac_do_wykreslenia()
    {
        const string ksef = "5260001246-20260605-ABCDEF-123456-7B";
        var s = Przyjmij(Dane());
        s.DodajOdpis(new MiesiacAmortyzacji(2026, 4), 300m, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        s.UzupelnijDaneEwidencji(SposobNabyciaSrodka.Wytworzenie, null, " ").IsSuccess.ShouldBeTrue();
        s.SposobNabycia.ShouldBe(SposobNabyciaSrodka.Wytworzenie);
        s.UzupelnijDaneEwidencji(null, PrzyczynaWykresleniaSrodka.Kradziez, null).Error.Details!.ShouldContainKey("przyczyna");
        s.UzupelnijDaneEwidencji(null, null, ksef).Error.Details!.ShouldContainKey("numerKsef");

        var data = new DateOnly(2026, 6, 5);
        s.Zbyj(data, true, "FV 1", PrzyczynaWykresleniaSrodka.Kradziez).Error.Details!.ShouldContainKey("przyczyna");
        s.Zbyj(data, false, "Protokół", PrzyczynaWykresleniaSrodka.Sprzedaz).Error.Details!.ShouldContainKey("przyczyna");
        s.Zbyj(data, true, "FV 1", null, "123").Error.Details!.ShouldContainKey("numerKsef");
        s.Zbyty.ShouldBeFalse();
        s.Zbyj(data, true, "FV 1", null, ksef).IsSuccess.ShouldBeTrue();
        (s.PrzyczynaWykreslenia, s.NumerKsefZbycia).ShouldBe((PrzyczynaWykresleniaSrodka.Sprzedaz, ksef));

        s.UzupelnijDaneEwidencji(SposobNabyciaSrodka.FakturaVat, null, null).IsSuccess.ShouldBeTrue();
        (s.PrzyczynaWykreslenia, s.NumerKsefZbycia).ShouldBe((PrzyczynaWykresleniaSrodka.Sprzedaz, null));
    }

    [Fact]
    public void Koszt_zbycia_liczy_sie_po_wszystkich_odpisach_i_zalezy_od_sposobu_zbycia()
    {
        static SrodekTrwaly Zbyty(bool sprzedaz, PrzyczynaWykresleniaSrodka? przyczyna = null, bool odpisany = true)
        {
            var s = Przyjmij(Dane());
            if (odpisany)
            {
                s.DodajOdpis(new MiesiacAmortyzacji(2026, 4), 300m, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
            }

            s.Zbyj(new DateOnly(2026, 4, 20), sprzedaz, "FV", przyczyna).IsSuccess.ShouldBeTrue();
            return s;
        }

        Przyjmij(Dane()).KosztPrzyZbyciu(null, true).Error.Code.ShouldBe("st.nie_zbyty");
        Zbyty(true, odpisany: false).KosztPrzyZbyciu(null, true).Error.Code.ShouldBe("st.zalegly_odpis");
        Zbyty(true).KosztPrzyZbyciu(null, false).Value.ShouldBe(11_700m);
        Zbyty(true).KosztPrzyZbyciu(50_000m, false).Value.ShouldBe(11_700m); // limit wyższy niż wartość
        Zbyty(true).KosztPrzyZbyciu(6_000m, false).Value.ShouldBe(5_700m); // limit − odpisy w kosztach
        Zbyty(true).KosztPrzyZbyciu(300m, false).Error.Code.ShouldBe("st.zbycie_zamortyzowany");
        Zbyty(false, PrzyczynaWykresleniaSrodka.Kradziez).KosztPrzyZbyciu(null, false).Error.Code.ShouldBe("st.potwierdz_warunki_straty");
        Zbyty(false, PrzyczynaWykresleniaSrodka.Kradziez).KosztPrzyZbyciu(null, true).Value.ShouldBe(11_700m);
        Zbyty(false, PrzyczynaWykresleniaSrodka.Kradziez).KosztPrzyZbyciu(6_000m, true).Error.Code.ShouldBe("st.strata_auta_ponad_limit");
        Zbyty(false, PrzyczynaWykresleniaSrodka.Darowizna).KosztPrzyZbyciu(null, true).Error.Code.ShouldBe("st.zbycie_bez_kosztu");
    }
}
