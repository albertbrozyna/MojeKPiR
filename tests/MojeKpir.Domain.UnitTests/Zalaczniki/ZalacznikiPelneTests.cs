using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Domain.UnitTests.Zalaczniki;

public sealed class ZalacznikiPelneTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static DaneWersjiZalacznika Dane(string nazwa = "faktura.pdf", char znak = 'a') =>
        new(nazwa, new string(znak, 64), "klucz", "application/pdf", 1024, new string(znak, 64), StatusSkanu.Nieprzeskanowany);

    private static Zalacznik Nowy(string nazwa = "faktura.pdf") =>
        Zalacznik.Utworz(new ZalacznikId(Guid.CreateVersion7()), new WersjaZalacznikaId(Guid.CreateVersion7()), Tenant, "kontrahent", Guid.CreateVersion7(), Dane(nazwa), null, Teraz).Value;

    private static TagZalacznikaId NowyTag() => new(Guid.CreateVersion7());

    // ----- PolitykaRetencji -----

    [Fact]
    public void Polityka_bez_lat_albo_poza_zakresem_nie_istnieje()
    {
        PolitykaRetencji.Z(null).ShouldBeNull();
        PolitykaRetencji.Z(0).ShouldBeNull();
        PolitykaRetencji.Z(-1).ShouldBeNull();
        PolitykaRetencji.Z(PolitykaRetencji.MaksymalnaLiczbaLat + 1).ShouldBeNull();
        PolitykaRetencji.Z(5).ShouldNotBeNull();
    }

    [Theory]
    [InlineData("2026-01-01", 5, "2031-12-31")]
    [InlineData("2026-12-31", 5, "2031-12-31")]
    [InlineData("2024-02-29", 1, "2025-12-31")]
    [InlineData("2020-06-15", 10, "2030-12-31")]
    public void Koniec_retencji_to_koniec_roku_dokumentu_plus_lata(string dokument, int lata, string oczekiwany) =>
        PolitykaRetencji.Z(lata)!.KoniecRetencji(DateOnly.Parse(dokument, System.Globalization.CultureInfo.InvariantCulture))
            .ShouldBe(DateOnly.Parse(oczekiwany, System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void Dla_wielu_dokumentow_obowiazuje_najdluzszy_okres_a_bez_dokumentow_brak_retencji()
    {
        var polityka = PolitykaRetencji.Z(5)!;
        polityka.KoniecRetencji([new DateOnly(2022, 3, 1), new DateOnly(2025, 11, 30), new DateOnly(2023, 1, 1)]).ShouldBe(new DateOnly(2030, 12, 31));
        polityka.KoniecRetencji([]).ShouldBeNull();
    }

    // ----- Tagi i opis -----

    [Theory]
    [InlineData("  Umowa   Ramowa ", "umowa ramowa")]
    [InlineData("ŻÓŁĆ", "żółć")]
    [InlineData("a\u0000b\u202Ec", "abc")]
    [InlineData("   ", "")]
    [InlineData(null, "")]
    public void Normalizacja_tagu(string? wejscie, string oczekiwany) => TagZalacznika.Normalizuj(wejscie).ShouldBe(oczekiwany);

    [Fact]
    public void Ustawienie_tagow_normalizuje_deduplikuje_i_zwraca_roznice()
    {
        var z = Nowy();
        var pierwsza = z.UstawTagi(["Umowa", " umowa ", "Pilne"], NowyTag).Value;
        pierwsza.Dodane.Select(t => t.Tag).ShouldBe(["umowa", "pilne"]);
        pierwsza.Usuniete.ShouldBeEmpty();
        z.Tagi.Select(t => t.Tag).ShouldBe(["umowa", "pilne"]);

        var druga = z.UstawTagi(["pilne", "2026"], NowyTag).Value;
        druga.Dodane.Select(t => t.Tag).ShouldBe(["2026"]);
        druga.Usuniete.Select(t => t.Tag).ShouldBe(["umowa"]);
        z.Tagi.Select(t => t.Tag).ShouldBe(["pilne", "2026"]);

        z.DomainEvents.OfType<TagiZalacznikaUstawione>().Count().ShouldBe(2);
        z.UstawTagi(["2026", "pilne"], NowyTag).Value.Dodane.ShouldBeEmpty();
        z.DomainEvents.OfType<TagiZalacznikaUstawione>().Count().ShouldBe(2);
    }

    [Fact]
    public void Tagi_odrzucaja_pusty_za_dlugi_i_zbyt_wiele()
    {
        var z = Nowy();
        z.UstawTagi(["ok", "  "], NowyTag).Error.Code.ShouldBe("zalaczniki.tag");
        z.UstawTagi([new string('x', TagZalacznika.MaksymalnaDlugosc + 1)], NowyTag).Error.Code.ShouldBe("zalaczniki.tag");
        z.UstawTagi(Enumerable.Range(0, Zalacznik.MaksymalnaLiczbaTagow + 1).Select(i => "t" + i), NowyTag).Error.Code.ShouldBe("zalaczniki.tagi_limit");
        z.Tagi.ShouldBeEmpty();
    }

    [Fact]
    public void Tekst_wyszukiwania_zawiera_nazwe_opis_tagi_i_etykiete_wlasciciela()
    {
        var z = Nowy("Umowa najmu.pdf");
        z.UstawTagi(["Najem"], NowyTag).IsSuccess.ShouldBeTrue();
        z.UstawOpis("  Lokal przy ul. Długiej  ", "ACME Sp. z o.o. 5260250274").IsSuccess.ShouldBeTrue();
        z.Opis.ShouldBe("Lokal przy ul. Długiej");
        z.TekstSzukania.ShouldBe("Umowa najmu.pdf Lokal przy ul. Długiej najem ACME Sp. z o.o. 5260250274");

        z.UstawOpis(null, null).IsSuccess.ShouldBeTrue();
        z.TekstSzukania.ShouldBe("Umowa najmu.pdf najem");

        z.DodajWersje(new WersjaZalacznikaId(Guid.CreateVersion7()), Dane("Aneks.pdf", 'b'), null, Teraz).IsSuccess.ShouldBeTrue();
        z.TekstSzukania.ShouldBe("Aneks.pdf Umowa najmu.pdf najem");
    }

    [Fact]
    public void Za_dlugi_opis_jest_odrzucony() =>
        Nowy().UstawOpis(new string('o', Zalacznik.MaksymalnaDlugoscOpisu + 1), null).Error.Code.ShouldBe("zalaczniki.opis_dlugosc");

    // ----- Retencja -----

    [Fact]
    public void Podniesienie_retencji_tylko_wydluza()
    {
        var z = Nowy();
        z.PodniesRetencje(null).ShouldBeFalse();
        z.PodniesRetencje(new DateOnly(2031, 12, 31)).ShouldBeTrue();
        z.PodniesRetencje(new DateOnly(2030, 12, 31)).ShouldBeFalse();
        z.PodniesRetencje(new DateOnly(2031, 12, 31)).ShouldBeFalse();
        z.RetencjaDo.ShouldBe(new DateOnly(2031, 12, 31));
        z.PodniesRetencje(new DateOnly(2035, 12, 31)).ShouldBeTrue();
        z.RetencjaDo.ShouldBe(new DateOnly(2035, 12, 31));
    }

    [Fact]
    public void Usuniecie_przed_koncem_retencji_jest_zablokowane_a_po_koncu_dozwolone()
    {
        var z = Nowy();
        z.PodniesRetencje(new DateOnly(2031, 12, 31));
        z.Usun(new DateOnly(2031, 12, 31), null, Teraz).Error.Code.ShouldBe("zalaczniki.retencja");
        z.Usuniety.ShouldBeFalse();
        z.Usun(new DateOnly(2032, 1, 1), null, Teraz).IsSuccess.ShouldBeTrue();
    }

    // ----- Kwarantanna -----

    [Fact]
    public void Wersja_zainfekowana_trafia_do_kwarantanny_i_nie_jest_serwowana_a_inne_wersje_tak()
    {
        var z = Nowy();
        z.DodajWersje(new WersjaZalacznikaId(Guid.CreateVersion7()), Dane("v2.pdf", 'b'), null, Teraz);
        z.CzyMoznaSerwowac(1).ShouldBeTrue();
        z.CzyMoznaSerwowac(3).ShouldBeFalse();

        z.ZapiszWynikSkanu(1, StatusSkanu.Zainfekowany, Teraz.AddDays(1)).IsSuccess.ShouldBeTrue();
        z.CzyMoznaSerwowac(1).ShouldBeFalse();
        z.CzyMoznaSerwowac(2).ShouldBeTrue();
        z.Wersje.Single(w => w.Numer == 1).SkanowanoO.ShouldBe(Teraz.AddDays(1));
        z.DomainEvents.OfType<ZalacznikWKwarantannie>().Single().Numer.ShouldBe(1);

        // Powtórny skan zainfekowanej nie dubluje zdarzenia; fałszywy alarm można odwołać kolejnym skanem.
        z.ZapiszWynikSkanu(1, StatusSkanu.Zainfekowany, Teraz.AddDays(2));
        z.DomainEvents.OfType<ZalacznikWKwarantannie>().Count().ShouldBe(1);
        z.ZapiszWynikSkanu(1, StatusSkanu.Czysty, Teraz.AddDays(3));
        z.CzyMoznaSerwowac(1).ShouldBeTrue();
        z.ZapiszWynikSkanu(9, StatusSkanu.Czysty, Teraz).Error.Code.ShouldBe("zalaczniki.wersja_nie_istnieje");
    }

    [Fact]
    public void Status_nieprzeskanowany_nie_ustawia_czasu_skanu()
    {
        var z = Nowy();
        z.ZapiszWynikSkanu(1, StatusSkanu.Nieprzeskanowany, Teraz.AddDays(1));
        z.Biezaca!.SkanowanoO.ShouldBeNull();
    }
}
