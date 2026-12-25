using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Ksef;

/// <summary>Etap 06c-3 (ADR-101): wyjaśnienia różnic i osobny stan pobierania listy sprzedaży.</summary>
public sealed class WyjasnienieRoznicyKsefTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(new Guid("00000000-0000-0000-0000-000000000001"));
    private static readonly Guid Osoba = new("00000000-0000-0000-0000-000000000009");
    private static readonly Guid Obiekt = new("00000000-0000-0000-0000-000000000005");

    private static Domain.SharedKernel.Results.Result<WyjasnienieRoznicyKsef> Utworz(string? uzasadnienie) => WyjasnienieRoznicyKsef.Utworz(
        new WyjasnienieRoznicyKsefId(new Guid("00000000-0000-0000-0000-000000000002")), Tenant, SrodowiskoKsef.Test, "zakup_kwota", "k", Obiekt, null, new string('a', 64), uzasadnienie, Osoba, Teraz);

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Uzasadnienie_jest_wymagane(string? tekst) => Utworz(tekst).Error.Code.ShouldBe("ksef.roznica_uzasadnienie");

    [Fact]
    public void Uzasadnienie_ma_limit() => Utworz(new string('x', WyjasnienieRoznicyKsef.MaksUzasadnienia + 1)).IsFailure.ShouldBeTrue();

    [Fact]
    public void Cofnac_mozna_raz()
    {
        var w = Utworz(" Zaokrąglenie ").Value;
        (w.Uzasadnienie, w.Aktywne, w.Kto).ShouldBe(("Zaokrąglenie", true, Osoba));
        w.Cofnij(Osoba, Teraz.AddHours(1)).IsSuccess.ShouldBeTrue();
        (w.Aktywne, w.CofnietoO).ShouldBe((false, Teraz.AddHours(1)));
        w.Cofnij(null, Teraz.AddHours(2)).Error.Code.ShouldBe("ksef.roznica_nie_wyjasniona");
        w.CofnalKto.ShouldBe(Osoba);
        w.DomainEvents.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData(ZakresImportuKsef.Zakup, 1)]
    [InlineData(ZakresImportuKsef.Sprzedaz, 0)]
    public void Lista_sprzedazy_nie_zglasza_nowych_zakupow(ZakresImportuKsef zakres, int zdarzen)
    {
        var i = ImportKsef.Utworz(new ImportKsefId(Obiekt), Tenant, SrodowiskoKsef.Test, "5265877635", new DateOnly(2026, 12, 1), zakres);
        i.Zlec(Osoba, TimeSpan.FromMinutes(3), Teraz);
        i.Rozpocznij(Teraz);
        i.ZapiszStrone(2, Teraz, Teraz, Teraz);
        i.Zakoncz(true, null, Teraz);
        (i.Zakres, i.Nowe).ShouldBe((zakres, 0));
        i.DomainEvents.OfType<NoweFakturyZakupuKsef>().Count().ShouldBe(zdarzen);
    }
}
