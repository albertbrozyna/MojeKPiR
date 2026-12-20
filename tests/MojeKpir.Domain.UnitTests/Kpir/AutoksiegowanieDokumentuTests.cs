using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Kpir;

public sealed class AutoksiegowanieDokumentuTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    private static AutoksiegowanieDokumentu Nowy() =>
        AutoksiegowanieDokumentu.Rozpocznij(new AutoksiegowanieId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), "faktura.sprzedaz", Teraz);

    [Fact]
    public void Odrzucenie_zapisuje_powod_zdarzenie_i_pozwala_ponowic()
    {
        var r = Nowy();

        r.Odrzuc("kpir.okres_zamkniety", new DateOnly(2026, 12, 15), Teraz);

        (r.Status, r.KodPowodu, r.LiczbaProb).ShouldBe((StatusAutoksiegowania.Odrzucony, "kpir.okres_zamkniety", 1));
        r.DomainEvents.OfType<AutoksiegowanieOdrzucone>().ShouldHaveSingleItem().KodPowodu.ShouldBe("kpir.okres_zamkniety");
        r.MoznaPonowic().IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Utworzony_wpis_i_pominiecie_nie_sa_do_ponowienia()
    {
        var zWpisem = Nowy();
        var wpis = Guid.CreateVersion7();
        zWpisem.OznaczWpis(wpis, new DateOnly(2026, 12, 15), Teraz);
        var pominiety = Nowy();
        pominiety.Pomin("kpir.autoksiegowanie_metoda_kasowa", Teraz);

        (zWpisem.Status, zWpisem.WpisId, zWpisem.KodPowodu).ShouldBe((StatusAutoksiegowania.WpisUtworzony, wpis, null));
        zWpisem.MoznaPonowic().Error.Code.ShouldBe("kpir.autoksiegowanie_nie_do_ponowienia");
        pominiety.MoznaPonowic().IsFailure.ShouldBeTrue();
        pominiety.Status.ShouldBe(StatusAutoksiegowania.Pominiety);
    }

    [Fact]
    public void Zapis_z_dokumentu_wymaga_zrodla_i_zapamietuje_pochodzenie()
    {
        var wzor = WpisKpirTests.Wzor2026;
        var tenant = new TenantId(Guid.CreateVersion7());
        var dane = WpisKpirTests.Sprzedaz();

        WpisKpir.UtworzZDokumentu(new WpisKpirId(Guid.CreateVersion7()), tenant, wzor, dane, null, Guid.Empty, "faktura.sprzedaz", Teraz).Error.Code.ShouldBe("kpir.zrodlo");
        var dokument = Guid.CreateVersion7();
        var wpis = WpisKpir.UtworzZDokumentu(new WpisKpirId(Guid.CreateVersion7()), tenant, wzor, dane, null, dokument, "faktura.sprzedaz", Teraz).Value;

        (wpis.DokumentZrodlowyId, wpis.RegulaZrodlowa, wpis.Status).ShouldBe((dokument, "faktura.sprzedaz", StatusWpisuKpir.Roboczy));
    }
}
