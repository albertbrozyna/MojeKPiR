using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Domain.UnitTests.Vat;

public sealed class RozliczenieVatTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Firma = new(Guid.CreateVersion7());
    private static readonly ZasadyRozliczeniaVat Zasady = new(25, 0, 3, 2, [new("40_dni", 40, "art. 87 ust. 2")]);
    private static readonly DyspozycjaNadwyzkiVat Bez = new(0m, null);
    private static readonly OkresPodatkowy Listopad = OkresPodatkowy.Dla(new DateOnly(2026, 11, 1), RodzajOkresu.Miesiac);

    private static ZapisVat Zapis(RejestrVat rejestr, string? powod = null, params StawkaZapisuVat[] stawki) => ZapisVat.Utworz(
        new ZapisVatId(Guid.CreateVersion7()), Firma,
        new DaneZapisuVat(rejestr, Guid.CreateVersion7(), "FV", "1", null, new DateOnly(2026, 11, 10), null, stawki),
        "test", new DateOnly(2026, 11, 10), null, powod, Teraz);

    private static ZapisVat Sprzedaz(decimal netto, decimal vat, string stawka = "23") => Zapis(RejestrVat.Sprzedaz, null, new StawkaZapisuVat(stawka, netto, vat, 0m));

    private static ZapisVat Zakup(decimal netto, decimal vat, decimal odliczenie) => Zapis(RejestrVat.Zakup, null, new StawkaZapisuVat("23", netto, vat, odliczenie));

    [Fact]
    public void Podatek_nalezny_zaokragla_sie_per_stawka_do_pelnych_zlotych_a_naliczony_lacznie()
    {
        var k = KwotyRozliczeniaVat.Oblicz(
            [Sprzedaz(100.50m, 23.12m), Sprzedaz(101.00m, 23.23m), Sprzedaz(10.49m, 0.50m, "5"), Zakup(100m, 23m, 11.50m), Zakup(10m, 2.30m, 1.99m)], 0m, Bez, Zasady).Value;
        k.Stawki.ShouldBe([new("23", 202m, 46m), new("5", 10m, 1m)]); // 201,50 → 202; 46,35 → 46; 0,50 → 1
        (k.VatNalezny, k.VatNaliczony, k.DoWplaty, k.Nadwyzka).ShouldBe((47m, 13m, 34m, 0m));
    }

    [Fact]
    public void Naliczony_dzieli_sie_na_srodki_trwale_i_pozostale_zaokraglane_osobno()
    {
        var k = KwotyRozliczeniaVat.Oblicz(
            [Zapis(RejestrVat.Zakup, null, new StawkaZapisuVat("23", 2000.40m, 460.50m, 460.50m, true), new StawkaZapisuVat("23", 100m, 23m, 11.50m))], 0m, Bez, Zasady).Value;
        (k.Zakupy!.VatSrodkiTrwale, k.Zakupy.VatPozostale, k.VatNaliczony).ShouldBe((461m, 12m, 473m)); // łącznie byłoby 472
    }

    [Fact]
    public void Oznaczenia_mozna_zmienic_po_rozliczeniu_ale_nie_na_stornie()
    {
        var z = Sprzedaz(100m, 23m);
        z.Rozlicz(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        z.Oznacz(new OznaczeniaJpkVat("DI", null, ["GTU_12"])).IsSuccess.ShouldBeTrue();
        z.Oznaczenia.Kody.ShouldBe(["GTU_12"]);
        z.Storno(new ZapisVatId(Guid.CreateVersion7()), Teraz).Value.Oznacz(OznaczeniaJpkVat.Puste).Error.Code.ShouldBe("vat.oznaczenia_storno");
    }

    [Fact]
    public void Nadwyzka_dzieli_sie_na_zwrot_i_przeniesienie_a_zapis_oczekujacy_nie_wchodzi_do_rozliczenia()
    {
        ZapisVat[] zapisy = [Sprzedaz(100m, 23m), Zakup(1000m, 230m, 230m), Zapis(RejestrVat.Sprzedaz, "zaplata", new StawkaZapisuVat("23", 1000m, 230m, 0m))];
        var k = KwotyRozliczeniaVat.Oblicz(zapisy, 50m, new(100m, "40_dni"), Zasady).Value;
        (k.DoWplaty, k.Nadwyzka, k.DoZwrotu, k.DoPrzeniesienia).ShouldBe((0m, 257m, 100m, 157m));

        static string Pole(Result<KwotyRozliczeniaVat> r) => r.Error.Details!.Keys.Single();
        Pole(KwotyRozliczeniaVat.Oblicz(zapisy, 50m, new(258m, "40_dni"), Zasady)).ShouldBe("doZwrotu");
        Pole(KwotyRozliczeniaVat.Oblicz(zapisy, 50m, new(1.5m, "40_dni"), Zasady)).ShouldBe("doZwrotu");
        Pole(KwotyRozliczeniaVat.Oblicz(zapisy, 50m, new(1m, "60_dni"), Zasady)).ShouldBe("terminZwrotu");
        Pole(KwotyRozliczeniaVat.Oblicz(zapisy, -1m, Bez, Zasady)).ShouldBe("zPrzeniesienia");
    }

    [Fact]
    public void Korekta_wymaga_zmiany_i_uzasadnienia()
    {
        Result<RozliczenieVat> Zatwierdz(RozliczenieVat? poprzednia, KwotyRozliczeniaVat kwoty, bool nowe, string? powod) =>
            RozliczenieVat.Zatwierdz(new RozliczenieVatId(Guid.CreateVersion7()), Firma, Listopad, poprzednia, kwoty, nowe, powod, Teraz);

        var kwoty = KwotyRozliczeniaVat.Oblicz([Sprzedaz(100m, 23m)], 0m, Bez, Zasady).Value;
        var takieSame = KwotyRozliczeniaVat.Oblicz([Sprzedaz(100m, 23m)], 0m, Bez, Zasady).Value;
        var inne = KwotyRozliczeniaVat.Oblicz([Sprzedaz(200m, 46m)], 0m, Bez, Zasady).Value;
        var v1 = Zatwierdz(null, kwoty, true, null).Value;
        (v1.Wersja, v1.Okres).ShouldBe((1, Listopad));
        Zatwierdz(v1, takieSame, false, "x").Error.Code.ShouldBe("vat.rozliczenie_bez_zmian");
        Zatwierdz(v1, inne, false, " ").Error.Details!.Keys.ShouldBe(["uzasadnienie"]);
        Zatwierdz(v1, inne, false, "Dodatkowa faktura").Value.Wersja.ShouldBe(2);
        Zatwierdz(v1, takieSame, true, "Dokument bez wpływu na kwoty").Value.Wersja.ShouldBe(2);
    }

    [Fact]
    public void Rozliczony_zapis_jest_niezmienny_i_mozna_go_tylko_odwrocic()
    {
        var z = Zakup(100m, 23m, 11.50m);
        z.Storno(new ZapisVatId(Guid.CreateVersion7()), Teraz).IsFailure.ShouldBeTrue();
        z.Ujmij(new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 3), null).IsSuccess.ShouldBeTrue();
        z.Miesiac.ShouldBe(new DateOnly(2026, 12, 1));
        z.Rozlicz(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        z.Ujmij(new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 3), null).Error.Code.ShouldBe("vat.zapis_rozliczony");
        z.Rozlicz(Guid.CreateVersion7()).IsFailure.ShouldBeTrue();
        var storno = z.Storno(new ZapisVatId(Guid.CreateVersion7()), Teraz).Value;
        (storno.NettoRazem, storno.KwotaPodatku, storno.Miesiac, storno.RozliczenieId).ShouldBe((-100m, -11.50m, z.Miesiac, null));
        KwotyRozliczeniaVat.Oblicz([z, storno], 0m, Bez, Zasady).Value.VatNaliczony.ShouldBe(0m);
    }

    [Fact]
    public void Termin_i_odstep_dzialaja_dla_miesiecy_i_kwartalow_przez_granice_roku()
    {
        var kwartal = OkresPodatkowy.Dla(new DateOnly(2026, 11, 1), RodzajOkresu.Kwartal);
        Zasady.Termin(Listopad).ShouldBe(new DateOnly(2026, 12, 25));
        Zasady.Termin(kwartal).ShouldBe(new DateOnly(2027, 1, 25));
        OkresyVat.Odstep(Listopad, OkresPodatkowy.Dla(new DateOnly(2027, 2, 1), RodzajOkresu.Miesiac)).ShouldBe(3);
        OkresyVat.Odstep(kwartal, OkresPodatkowy.Dla(new DateOnly(2027, 5, 1), RodzajOkresu.Kwartal)).ShouldBe(2);
    }

    [Fact]
    public void Limit_zwolnienia_jest_proporcjonalny_w_roku_rozpoczecia_i_wskazuje_dokument_przekraczajacy()
    {
        LimitZwolnieniaVat.LimitRoku(240_000m, 2026, null).ShouldBe(240_000m);
        LimitZwolnieniaVat.LimitRoku(240_000m, 2026, new DateOnly(2025, 7, 1)).ShouldBe(240_000m);
        LimitZwolnieniaVat.LimitRoku(240_000m, 2026, new DateOnly(2026, 1, 1)).ShouldBe(240_000m);
        LimitZwolnieniaVat.LimitRoku(240_000m, 2026, new DateOnly(2026, 7, 1)).ShouldBe(120_986.30m); // 184/365

        static SprzedazDoLimitu S(int dzien, string numer, decimal netto) => new(new DateOnly(2026, 3, dzien), numer, netto, 0m);
        var rowno = LimitZwolnieniaVat.Oblicz(100m, [S(1, "A", 60m), S(2, "B", 40m)]);
        (rowno.Wykorzystanie, rowno.Przekroczenie).ShouldBe((100m, null)); // równo z limitem — jeszcze nie przekroczony
        LimitZwolnieniaVat.Oblicz(100m, [S(3, "C", -50m), S(2, "B", 41m), S(1, "A", 60m)]).Przekroczenie!.Numer.ShouldBe("B"); // późniejsza korekta nie przywraca zwolnienia
    }

    [Fact]
    public void Korekta_odliczenia_ma_osobna_kwote_i_wchodzi_do_podatku_naliczonego()
    {
        var k = KwotyRozliczeniaVat.Oblicz(
            [Zakup(1000m, 230m, 230m), Zapis(RejestrVat.Zakup, null, new StawkaZapisuVat("", 0m, 0m, -100.40m, true, true))], 0m, Bez, Zasady).Value;
        (k.Zakupy!.VatSrodkiTrwale, k.Zakupy.KorektaSrodkiTrwale, k.Zakupy.KorektaPozostale, k.VatNaliczony).ShouldBe((0m, -100m, 0m, 130m));
    }
}
