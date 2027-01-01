using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Domain.UnitTests.SrodkiTrwale;

/// <summary>Etap 10a-4 (ADR-114): środek amortyzowany przed przejściem na program.</summary>
public sealed class StanOtwarciaTests
{
    private static readonly KontekstAmortyzacji Kontekst = new(
        [
            new("liniowa", "art. 22i", AlgorytmAmortyzacji.Liniowy, [RodzajSrodkaTrwalego.SrodekTrwaly], StawkaZWykazu: true, MaksWspolczynnik: 2m),
            new("degresywna", "art. 22k ust. 1", AlgorytmAmortyzacji.Degresywny, [RodzajSrodkaTrwalego.SrodekTrwaly], StawkaZWykazu: true, MaksWspolczynnik: 2m),
            new("jednorazowa", "art. 22f ust. 3", AlgorytmAmortyzacji.Jednorazowy, [RodzajSrodkaTrwalego.SrodekTrwaly], MiesiacOdpisu: MiesiacOdpisuJednorazowego.PrzyjecieLubNastepny),
        ],
        [new("07", 20m, "742", "Samochody ciężarowe")], _ => true);

    private static DaneSrodkaTrwalego Dane(string metoda = "liniowa", decimal wartosc = 60_000.01m, DateOnly? koniec = null, decimal? umorzenie = null, decimal? rok = null, decimal? koszt = null) => new(
        RodzajSrodkaTrwalego.SrodekTrwaly, "ST/1", "Dostawczy", "742", new DateOnly(2024, 1, 10), new DateOnly(2024, 1, 10), new DateOnly(2024, 1, 10), wartosc, null, metoda,
        StawkaWykazuProc: 20m, Wspolczynnik: metoda == "degresywna" ? 2m : 1m, OtwarcieDo: koniec, OtwarcieUmorzenie: umorzenie, OtwarcieWTymRoku: rok, OtwarcieKoszt: koszt);

    private static WynikKarty Przyjmij(DaneSrodkaTrwalego dane)
    {
        var w = SrodekTrwaly.Przyjmij(new SrodekTrwalyId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), dane, Kontekst, DateTimeOffset.UnixEpoch);
        return new(w.IsSuccess ? w.Value : null, w.IsFailure ? [.. w.Error.Details!.Keys.Order(StringComparer.Ordinal)] : []);
    }

    private sealed record WynikKarty(SrodekTrwaly? Srodek, IReadOnlyList<string> Bledy);

    /// <summary>Stan otwarcia zgodny z planem nie zmienia żadnego późniejszego odpisu — dla obu metod i dla końca roku, i dla środka roku.</summary>
    [Theory]
    [InlineData("liniowa", 2026, 12)]
    [InlineData("liniowa", 2026, 7)]
    [InlineData("degresywna", 2024, 6)]
    [InlineData("degresywna", 2025, 12)]
    [InlineData("degresywna", 2026, 7)]
    public void Plan_od_stanu_otwarcia_jest_dalsza_czescia_pelnego_planu(string metoda, int rok, int miesiac)
    {
        var pelny = Przyjmij(Dane(metoda)).Srodek!.Plan();
        var przed = pelny.Where(p => new MiesiacAmortyzacji(p.Rok, p.Miesiac) <= new MiesiacAmortyzacji(rok, miesiac)).ToList();
        var srodek = Przyjmij(Dane(metoda, koniec: new DateOnly(rok, miesiac, 15), umorzenie: przed.Sum(p => p.Kwota), rok: przed.Where(p => p.Rok == rok).Sum(p => p.Kwota))).Srodek!;
        srodek.Plan().ShouldBe(pelny.Skip(przed.Count));
        srodek.Umorzenie.ShouldBe(przed[^1].Umorzenie);
    }

    [Fact]
    public void Naliczanie_zaczyna_sie_po_stanie_otwarcia_a_sumy_roku_go_obejmuja()
    {
        var s = Przyjmij(Dane(wartosc: 60_000m, koniec: new DateOnly(2026, 10, 1), umorzenie: 33_000m, rok: 10_000m, koszt: 16_500m)).Srodek!;
        var listopad = new MiesiacAmortyzacji(2026, 11);
        s.DoZaksiegowania(new MiesiacAmortyzacji(2026, 10)).Value.ShouldBeNull();
        s.DoZaksiegowania(listopad).Value.ShouldBe(1000m);
        s.DodajOdpis(listopad, 1000m, Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        (s.Umorzenie, s.WartoscNetto, s.UmorzenieNa(listopad), s.UmorzenieNa(new MiesiacAmortyzacji(2026, 9))).ShouldBe((34_000m, 26_000m, 34_000m, 0m));
        s.OdpisyRoku(2026, listopad).ShouldBe((11_000m, 6_000m));
        s.Zbyj(new DateOnly(2026, 9, 30), true, "FV").Error.Code.ShouldBe("st.zbycie_przed_odpisami");
        s.ZwiekszWartosc(new DateOnly(2026, 9, 30), 100m, "x").Error.Code.ShouldBe("st.zwiekszenie_po_odpisach");
        s.Zbyj(new DateOnly(2026, 11, 30), true, "FV").IsSuccess.ShouldBeTrue();
        s.KosztPrzyZbyciu(30_000m, false).Value.ShouldBe(12_500m); // limit minus 16 500 i 1000 zaliczone do kosztów
    }

    [Fact]
    public void Umorzony_w_calosci_nie_ma_dalszych_odpisow()
    {
        var s = Przyjmij(Dane("jednorazowa", 5000m, new DateOnly(2024, 1, 31), 5000m)).Srodek!;
        (s.Status, s.Plan().Count).ShouldBe((StatusSrodkaTrwalego.Zamortyzowany, 0));
    }

    [Fact]
    public void Bledne_dane_wskazuja_pola()
    {
        Przyjmij(Dane(umorzenie: 10m)).Bledy.ShouldBe(["otwarcieUmorzenie"]);
        Przyjmij(Dane(koniec: new DateOnly(2024, 1, 31), umorzenie: 10m, rok: 10m)).Bledy.ShouldBe(["otwarcieDo"]);
        Przyjmij(Dane(koniec: new DateOnly(2025, 12, 1))).Bledy.ShouldBe(["otwarcieUmorzenie"]);
        Przyjmij(Dane(koniec: new DateOnly(2025, 12, 1), umorzenie: 60_000.02m)).Bledy.ShouldBe(["otwarcieUmorzenie"]);
        Przyjmij(Dane(koniec: new DateOnly(2025, 11, 1), umorzenie: 100m)).Bledy.ShouldBe(["otwarcieWTymRoku"]);
        Przyjmij(Dane(koniec: new DateOnly(2025, 12, 1), umorzenie: 100m, rok: 101m, koszt: -1m)).Bledy.ShouldBe(["otwarcieKoszt", "otwarcieWTymRoku"]);
        Przyjmij(Dane("jednorazowa", 5000m, new DateOnly(2024, 12, 1), 4000m)).Bledy.ShouldBe(["otwarcieUmorzenie"]);
    }
}
