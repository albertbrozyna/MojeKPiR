using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Rozrachunki;

public sealed class RozrachunekTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("00000000-0000-7000-8000-000000000001"));
    private static readonly DateOnly Dzien = new(2026, 12, 10);
    private int _nr;

    private Guid Nowy() => new(++_nr, 0, 0, new byte[8]);

    private Rozrachunek Naleznosc(decimal kwota = 100m, string waluta = "PLN", RodzajRozrachunku rodzaj = RodzajRozrachunku.Naleznosc) => Rozrachunek.Utworz(
        new RozrachunekId(Nowy()), Tenant,
        new DaneRozrachunku(rodzaj, ZrodloRozrachunku.Faktura, Nowy(), "FV/1", null, "Klient", null, Dzien, Dzien.AddDays(7), waluta, kwota), DateTimeOffset.UnixEpoch).Value;

    private Platnosc Zaplata(decimal kwota, KierunekPlatnosci kierunek = KierunekPlatnosci.Wplyw, string waluta = "PLN", int dni = 0) => Platnosc.Zarejestruj(
        new PlatnoscId(Nowy()), Tenant, new DanePlatnosci(kierunek, Dzien.AddDays(dni), kwota, waluta, "przelew", null, null, null, ZrodloPlatnosci.Reczna), DateTimeOffset.UnixEpoch).Value;

    [Fact]
    public void Zaplaty_czesciowe_zamykaja_rozrachunek_a_cofniecie_otwiera_go_ponownie()
    {
        var r = Naleznosc();
        var (p1, p2) = (Zaplata(40m), Zaplata(100m, dni: 3));
        p1.Przypisz(r, 40m).IsSuccess.ShouldBeTrue();
        (r.Status, r.Saldo, r.DataRozliczenia).ShouldBe((StatusRozrachunku.CzesciowoRozliczony, 60m, null));
        p2.Przypisz(r, 60.01m).Error.Code.ShouldBe("rozrachunek.przekroczone_saldo");
        p2.Przypisz(r, 60m).IsSuccess.ShouldBeTrue();
        (r.Status, r.DataRozliczenia, p2.Nierozliczono).ShouldBe((StatusRozrachunku.Rozliczony, Dzien.AddDays(3), 40m));
        r.DomainEvents.OfType<RozrachunekRozliczony>().Single().Dzien.ShouldBe(Dzien.AddDays(3));
        p1.Anuluj([r], "pomyłka").IsSuccess.ShouldBeTrue();
        (r.Saldo, r.DataRozliczenia, p1.Nierozliczono, p1.Alokacje.Count).ShouldBe((40m, null, 0m, 0));
        r.DomainEvents.OfType<RozrachunekOtwartyPonownie>().Count().ShouldBe(1);
        p1.Przypisz(r, 1m).Error.Code.ShouldBe("platnosc.anulowana");
    }

    [Fact]
    public void Korekta_po_zaplacie_daje_nadplate_ktora_zamyka_zwrot()
    {
        var r = Naleznosc();
        Zaplata(100m).Przypisz(r, 100m);
        var korekta = new DokumentKorygujacy(Nowy(), "KOR/1", Dzien.AddDays(1), -30m);
        r.Zmien(korekta).ShouldBeTrue();
        r.Zmien(korekta).ShouldBeFalse();
        (r.Status, r.Saldo).ShouldBe((StatusRozrachunku.Nadplata, -30m));
        Zaplata(10m).Przypisz(r, 10m).Error.Code.ShouldBe("rozrachunek.kierunek");
        Zaplata(30m, KierunekPlatnosci.Wyplyw).Przypisz(r, 30m).IsSuccess.ShouldBeTrue();
        (r.Status, r.Saldo, r.Rozliczono).ShouldBe((StatusRozrachunku.Rozliczony, 0m, 70m));
        r.CofnijZmiane(korekta.DokumentId, Dzien).ShouldBeTrue();
        r.Saldo.ShouldBe(30m);
    }

    [Fact]
    public void Anulowany_dokument_zostawia_zaplate_do_zwrotu()
    {
        var r = Naleznosc(rodzaj: RodzajRozrachunku.Zobowiazanie);
        Zaplata(40m, KierunekPlatnosci.Wyplyw).Przypisz(r, 40m);
        r.Anuluj(Dzien);
        (r.Status, r.Kwota, r.Saldo).ShouldBe((StatusRozrachunku.Nadplata, 0m, -40m));
        Zaplata(40m).Przypisz(r, 40m).IsSuccess.ShouldBeTrue();
        r.Status.ShouldBe(StatusRozrachunku.Anulowany);
    }

    [Fact]
    public void Waluta_wolne_srodki_i_przeterminowanie()
    {
        var r = Naleznosc();
        Zaplata(10m, waluta: "EUR").Przypisz(r, 10m).Error.Code.ShouldBe("platnosc.inna_waluta");
        Zaplata(10m).Przypisz(r, 11m).Error.Code.ShouldBe("platnosc.za_malo");
        Zaplata(10m).Przypisz(r, 0m).Error.Code.ShouldBe("platnosc.kwota_przypisania");
        (r.Przeterminowany(Dzien.AddDays(7)), r.Przeterminowany(Dzien.AddDays(8))).ShouldBe((false, true));
        Platnosc.Zarejestruj(
            new PlatnoscId(Nowy()), Tenant, new DanePlatnosci(KierunekPlatnosci.Wplyw, Dzien, 1.001m, "PL", "przelew", null, null, null, ZrodloPlatnosci.Reczna), DateTimeOffset.UnixEpoch)
            .Error.Code.ShouldBe("platnosc.nieprawidlowa");
    }
}
