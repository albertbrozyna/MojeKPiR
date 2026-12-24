using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Kontrahenci;

public sealed class WeryfikacjaKontrahentaTests
{
    private static readonly DateOnly Dzien = new(2026, 12, 24);
    private static readonly DateTimeOffset Teraz = new(2026, 12, 24, 10, 0, 0, TimeSpan.Zero);

    private static WeryfikacjaKontrahenta Zapisz(DaneWeryfikacji dane) =>
        WeryfikacjaKontrahenta.Zapisz(new WeryfikacjaKontrahentaId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), new KontrahentId(Guid.CreateVersion7()), dane, Teraz);

    [Theory]
    [InlineData(WynikWeryfikacji.Niepotwierdzony, ZrodloWeryfikacji.Brak)]
    [InlineData(WynikWeryfikacji.Potwierdzony, ZrodloWeryfikacji.Brak)]
    [InlineData(WynikWeryfikacji.Nieustalony, ZrodloWeryfikacji.Online)]
    public void Brak_odpowiedzi_to_zawsze_i_tylko_wynik_nieustalony(WynikWeryfikacji wynik, ZrodloWeryfikacji zrodlo) =>
        Should.Throw<ArgumentException>(() => Zapisz(new DaneWeryfikacji(RodzajWeryfikacji.WykazStatus, "5260250274", Dzien, wynik, zrodlo)));

    [Fact]
    public void Teksty_zrodla_sa_skracane()
    {
        var w = Zapisz(new DaneWeryfikacji(RodzajWeryfikacji.Vies, "PL5260250274", Dzien, WynikWeryfikacji.Potwierdzony, ZrodloWeryfikacji.Online, IdentyfikatorZapytania: new string('x', 200), CzasZrodla: " "));
        w.IdentyfikatorZapytania!.Length.ShouldBe(WeryfikacjaKontrahenta.DlugoscTekstuZrodla);
        w.CzasZrodla.ShouldBeNull();
    }

    [Fact]
    public void Status_rachunku_nie_cofa_sie_do_wczesniejszego_dnia_a_wykrycie_zglasza_zdarzenie_raz()
    {
        var r = Rachunek();
        r.StatusWeryfikacji.ShouldBe(StatusRachunku.DoWeryfikacji);
        r.UstawWeryfikacje(StatusRachunku.SpozaWykazu, Dzien);
        r.UstawWeryfikacje(StatusRachunku.SpozaWykazu, Dzien.AddDays(1));
        r.UstawWeryfikacje(StatusRachunku.NaWykazie, Dzien);
        (r.StatusWeryfikacji, r.OstatniaWeryfikacja).ShouldBe((StatusRachunku.SpozaWykazu, Dzien.AddDays(1)));
        r.DomainEvents.OfType<RachunekSpozaBialejListyWykryty>().ShouldHaveSingleItem().NaDzien.ShouldBe(Dzien);
    }

    private static RachunekKontrahenta Rachunek() =>
        RachunekKontrahenta.Utworz(new RachunekKontrahentaId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), new KontrahentId(Guid.CreateVersion7()), "szyfrogram", "indeks", "PL61…2874", "PLN", DateTimeOffset.UnixEpoch);
}
