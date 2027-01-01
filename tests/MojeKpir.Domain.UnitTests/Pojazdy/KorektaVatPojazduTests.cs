using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Pojazdy;

/// <summary>Etap 10b-2 (ADR-113): korekta VAT od zakupu samochodu po zmianie sposobu używania albo sprzedaży (art. 90b ustawy o VAT).</summary>
public sealed class KorektaVatPojazduTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 1, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Zakup = new(2026, 1, 20);
    private static readonly ZasadyKorektyVatPojazdu Zasady = new(60, 15_000m, 12);

    private static readonly RegulyPojazdow Reguly = new(
        [new("osobowy", true, true, "x"), new("powyzej_3_5t", false, false, "x")],
        [new("firmowy", "x", SrodekTrwaly: true), new("leasing", "x")],
        [new("eksploatacja", "x", WgUzytkowania: true)],
        [new("ewidencja", "x", WymagaEwidencji: true, WymagaVat26: true, Vat100: true, Kup100: true), new("wykluczony", "x", WymagaVat26: true, Vat100: true)],
        [new("pozostale", 100_000m, "x")],
        new ZasadyPojazdow(50m, 75m, 150_000m, 25, ["741"]));

    private static DanePojazdu Dane(string rodzaj = "osobowy", string tytul = "firmowy") =>
        new("WA1", "Skoda", "Octavia", rodzaj, tytul, "spalinowy_hybrydowy", 120, new DateOnly(2026, 1, 20), 100_000m, DataNabycia: Zakup, VatNabycia: 23_000m);

    private static Pojazd Nowy(string rodzaj = "osobowy") => Pojazd.Utworz(new PojazdId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), Dane(rodzaj), Reguly, Teraz).Value;

    private static void Wylaczny(Pojazd p, DateOnly od, string podstawa = "ewidencja") =>
        p.UstawSposob(new DaneSposobuUzytkowania(od, SposobUzytkowania.Wylaczny, podstawa, podstawa == "ewidencja" ? 1000 : null), Reguly, [], Teraz).IsSuccess.ShouldBeTrue();

    private static void Mieszany(Pojazd p, DateOnly od) =>
        p.UstawSposob(new DaneSposobuUzytkowania(od, SposobUzytkowania.Mieszany), Reguly, [], Teraz).IsSuccess.ShouldBeTrue();

    private static IReadOnlyList<WyliczonaKorektaVat> Wylicz(Pojazd p, DateOnly dzis, decimal wartosc = 100_000m, DateOnly? sprzedaz = null) =>
        KorektyVatPojazdu.Wylicz(p, new NabycieVatPojazdu(Zakup, 23_000m, wartosc, sprzedaz), dzis, Reguly, Zasady);

    [Fact]
    public void Przejscie_na_uzywanie_wylaczne_daje_dodatkowe_odliczenie_za_pozostale_miesiace()
    {
        var p = Nowy();
        Wylaczny(p, new DateOnly(2026, 6, 10));
        // Styczeń–maj: 5 miesięcy minęło, zostało 55 z 60; 23 000 × 50% × 55/60.
        Wylicz(p, new DateOnly(2026, 6, 15)).ShouldBe([new(new DateOnly(2026, 6, 1), 50m, 100m, 55, 60, 10_541.67m, false)]);
    }

    [Fact]
    public void Przejscie_na_uzywanie_mieszane_zmniejsza_odliczenie()
    {
        var p = Nowy();
        Wylaczny(p, Zakup, "wykluczony");
        p.ZapiszVat26(new DateOnly(2026, 2, 10), Reguly, new DateOnly(2026, 2, 10)).IsSuccess.ShouldBeTrue();
        Mieszany(p, new DateOnly(2027, 1, 1));
        var k = Wylicz(p, new DateOnly(2027, 1, 5)).ShouldHaveSingleItem();
        (k.ProcentPrzed, k.ProcentPo, k.Pozostalo, k.Kwota).ShouldBe((100m, 50m, 48, -9_200m));
    }

    [Fact]
    public void Vat26_po_terminie_przesuwa_korekte_na_miesiac_zlozenia()
    {
        var p = Nowy();
        Wylaczny(p, new DateOnly(2026, 6, 10));
        Wylicz(p, new DateOnly(2026, 8, 1)).ShouldBeEmpty();
        p.ZapiszVat26(new DateOnly(2026, 9, 14), Reguly, new DateOnly(2026, 9, 14)).IsSuccess.ShouldBeTrue();
        var k = Wylicz(p, new DateOnly(2026, 9, 20)).ShouldHaveSingleItem();
        (k.Miesiac, k.Pozostalo).ShouldBe((new DateOnly(2026, 9, 1), 52));
    }

    [Fact]
    public void Sprzedaz_w_okresie_korekty_dziala_jak_uzywanie_wylaczne_do_jego_konca()
    {
        var k = Wylicz(Nowy(), new DateOnly(2030, 12, 20), sprzedaz: new DateOnly(2030, 12, 5)).ShouldHaveSingleItem();
        (k.Sprzedaz, k.Pozostalo, k.Kwota).ShouldBe((true, 1, 191.67m));
        Wylicz(Nowy(), new DateOnly(2031, 1, 20), sprzedaz: new DateOnly(2031, 1, 5)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(15_000, 0)]
    [InlineData(15_001, 1)]
    public void Tani_samochod_ma_krotszy_okres_korekty(int wartosc, int korekt)
    {
        var p = Nowy();
        Wylaczny(p, new DateOnly(2027, 1, 1));
        Wylicz(p, new DateOnly(2027, 1, 5), wartosc).Count.ShouldBe(korekt);
    }

    [Fact]
    public void Pojazd_z_pelnym_odliczeniem_nie_ma_korekt_a_dane_zakupu_wymagaja_majatku_firmy()
    {
        Wylicz(Nowy("powyzej_3_5t"), new DateOnly(2026, 8, 1), sprzedaz: new DateOnly(2026, 7, 1)).ShouldBeEmpty();
        Nowy().Zmien(Dane(tytul: "leasing"), Reguly).Error.Details!.Keys.Order(StringComparer.Ordinal).ShouldBe(["dataNabycia", "vatNabycia"]);
    }
}
