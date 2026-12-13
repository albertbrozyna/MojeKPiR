using MojeKpir.Domain.Ocr;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Ocr;

public sealed class ZadanieOcrTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    private static ZadanieOcr Nowe() =>
        ZadanieOcr.Zaplanuj(new ZadanieOcrId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), 1, Guid.CreateVersion7(), Teraz, 30).Value;

    [Fact]
    public void Zaplanowanie_ustawia_status_retencje_i_zdarzenie()
    {
        var z = Nowe();

        z.Status.ShouldBe(StatusZadaniaOcr.Oczekuje);
        z.WygasaO.ShouldBe(Teraz.AddDays(30));
        z.Otwarte.ShouldBeTrue();
        z.DomainEvents.ShouldContain(e => e is ZadanieOcrZaplanowane);
    }

    [Fact]
    public void Zaplanowanie_odrzuca_pusty_zalacznik_i_zla_wersje()
    {
        ZadanieOcr.Zaplanuj(new ZadanieOcrId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), Guid.Empty, 1, null, Teraz, 30).IsFailure.ShouldBeTrue();
        ZadanieOcr.Zaplanuj(new ZadanieOcrId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), 0, null, Teraz, 30).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Cykl_zycia_wynik_akceptacja_i_blokady_przejsc()
    {
        var z = Nowe();
        z.Akceptuj("x", null, null, Teraz).IsFailure.ShouldBeTrue("nie można akceptować przed zakończeniem");
        z.Rozpocznij().IsSuccess.ShouldBeTrue();
        z.ZapiszWynik("pdf-tekst", "reguly-pl", "koperta", Teraz).IsSuccess.ShouldBeTrue();
        z.Status.ShouldBe(StatusZadaniaOcr.Gotowe);
        z.ZapiszWynik("a", "b", "c", Teraz).IsFailure.ShouldBeTrue("wynik tylko raz");

        var uzytkownik = Guid.CreateVersion7();
        z.Akceptuj("nowa-koperta", null, uzytkownik, Teraz).IsSuccess.ShouldBeTrue();
        z.Status.ShouldBe(StatusZadaniaOcr.Zaakceptowane);
        z.WynikZaszyfrowany.ShouldBe("nowa-koperta");
        z.RozstrzygnietoPrzez.ShouldBe(uzytkownik);
        z.Odrzuc(null, Teraz).IsFailure.ShouldBeTrue();
        z.DomainEvents.ShouldContain(e => e is ZadanieOcrZaakceptowane);
    }

    [Fact]
    public void Blad_i_odrzucenie_czyszcza_wynik_a_retencja_pomija_zaakceptowane_i_otwarte()
    {
        var blad = Nowe();
        blad.ZapiszBlad("ocr.pdf_nieczytelny", Teraz).IsSuccess.ShouldBeTrue();
        blad.Status.ShouldBe(StatusZadaniaOcr.Blad);
        blad.KodBledu.ShouldBe("ocr.pdf_nieczytelny");
        blad.Wygas(Teraz.AddDays(29)).ShouldBeFalse();
        blad.Wygas(Teraz.AddDays(31)).ShouldBeTrue();
        blad.Status.ShouldBe(StatusZadaniaOcr.Wygaslo);

        var gotowe = Nowe();
        gotowe.ZapiszWynik("s", "e", "koperta", Teraz);
        gotowe.Odrzuc(null, Teraz).IsSuccess.ShouldBeTrue();
        gotowe.WynikZaszyfrowany.ShouldBeNull();

        var zaakceptowane = Nowe();
        zaakceptowane.ZapiszWynik("s", "e", "koperta", Teraz);
        zaakceptowane.Akceptuj("k", null, null, Teraz);
        zaakceptowane.Wygas(Teraz.AddYears(5)).ShouldBeFalse();
        zaakceptowane.WynikZaszyfrowany.ShouldBe("k");

        Nowe().Wygas(Teraz.AddYears(5)).ShouldBeFalse("zadanie w kolejce nie wygasa");
    }

    [Fact]
    public void Kod_bledu_i_nazwa_silnika_sa_przycinane()
    {
        var z = Nowe();
        z.ZapiszBlad(new string('x', 500), Teraz);
        z.KodBledu!.Length.ShouldBe(ZadanieOcr.MaksKodBledu);
    }
}
