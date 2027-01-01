using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Domain.UnitTests.Vat;

public sealed class WplataVatTests
{
    private static readonly DateOnly Dzis = new(2026, 12, 20);
    private static readonly OkresPodatkowy Listopad = OkresPodatkowy.Miesieczny(2026, 11).Value;

    private static Result<WplataVat> Utworz(DateOnly? data = null, OkresPodatkowy? okres = null, decimal kwota = 230m, string? opis = null) =>
        WplataVat.Utworz(new WplataVatId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), data ?? Dzis, okres ?? Listopad, kwota, opis, Dzis, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Zapisuje_okres_i_zglasza_zdarzenie()
    {
        var w = Utworz(opis: "  przelew ").Value;
        (w.Okres, w.Rok, w.Kwota, w.Opis).ShouldBe(("2026-11", 2026, 230m, "przelew"));
        w.DomainEvents.Single().ShouldBeOfType<WplataVatZarejestrowana>().Okres.ShouldBe("2026-11");
        Utworz(okres: OkresPodatkowy.Kwartalny(2026, 3).Value, opis: " ").Value.ShouldSatisfyAllConditions(k => k.Okres.ShouldBe("2026-Q3"), k => k.Opis.ShouldBeNull());
    }

    [Fact]
    public void Odrzuca_bledne_dane()
    {
        static IEnumerable<string> Pola(Result<WplataVat> r) => r.Error.Details!.Keys;
        Pola(Utworz(data: Dzis.AddDays(1))).ShouldBe(["data"]);
        Pola(Utworz(okres: OkresPodatkowy.Roczny(2026).Value)).ShouldBe(["okres"]);
        Pola(Utworz(kwota: 0m)).ShouldBe(["kwota"]);
        Pola(Utworz(kwota: 1.001m)).ShouldBe(["kwota"]);
        Pola(Utworz(opis: new string('x', 201))).ShouldBe(["opis"]);
    }
}
