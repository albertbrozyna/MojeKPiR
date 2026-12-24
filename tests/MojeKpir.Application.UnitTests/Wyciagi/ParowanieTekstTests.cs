using MojeKpir.Application.Wyciagi.Parowanie;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.UnitTests.Wyciagi;

public sealed class ParowanieTekstTests
{
    [Theory]
    [InlineData("ZAPLATA FV/1/2026", "FV/1/2026", true)]
    [InlineData("ZAPLATA FV 1 2026 DZIEKUJE", "FV/1/2026", true)]
    [InlineData("FV1/2026", "FV/1/2026", true)]
    [InlineData("FV/11/2026", "FV/1/2026", false)]
    [InlineData("FV/1/20261", "FV/1/2026", false)]
    [InlineData("FV/11/2026", "1/2026", false)]
    [InlineData("FV/1/2026", "1/2026", false)]
    [InlineData("FAKTURA 1/2026.", "1/2026", true)]
    [InlineData("FAKTURA NR 12", "12", false)]
    [InlineData("FAKTURA", "FAKTURA", false)]
    public void Numer_dokumentu_tylko_jako_calosc(string tytul, string numer, bool oczekiwane) =>
        TekstParowania.ZawieraNumer(tytul, TekstParowania.Zwarty(tytul), numer).ShouldBe(oczekiwane);

    [Theory]
    [InlineData("NIP 526-025-02-74 FAKTURA", "5260250274")]
    [InlineData("NIP5260250274", "5260250274")]
    [InlineData("RACHUNEK 61109010140000071219812874", null)]
    public void Nip_w_tytule(string tytul, string? nip) => TekstParowania.Nipy(tytul).ShouldBe(nip is null ? [] : [nip]);

    [Fact]
    public void Numer_ksef_takze_rozdzielony_spacja()
    {
        const string numer = "5260250274-20261201-0123456789AB-CD";
        TekstParowania.NumeryKsef($"ZA {numer}").ShouldBe([numer]);
        TekstParowania.NumeryKsef("ZA 5260250274-20261201-012345 6789AB-CD").ShouldBe([numer]);
        TekstParowania.NumeryKsef("ZA FAKTURE").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Żółw Sp. z o.o.", "ZOLW SPOLKA Z OGRANICZONA ODPOWIEDZIALNOSCIA", true)]
    [InlineData("Jan Kowalski", "KOWALSKI JAN UL. PROSTA 1", true)]
    [InlineData("Jan Kowalski", "Jan Nowak", false)]
    [InlineData("Sp. z o.o.", "Inna sp. z o.o.", false)]
    [InlineData(null, "Jan", false)]
    public void Nazwa_bez_formy_prawnej_i_polskich_znakow(string? nasza, string? zBanku, bool oczekiwane) => TekstParowania.TaSamaNazwa(nasza, zBanku).ShouldBe(oczekiwane);

    [Theory]
    [InlineData("/TI/N5260250274/OKR/26M11/SFP/PIT5L", "2026-11", "PIT5L")]
    [InlineData("/TI/N5260250274/OKR/26K04/SFP/VAT-7K", "2026-Q4", "VAT")]
    [InlineData("/TI/N5260250274/OKR/26M13/SFP/PIT5", null, "PIT5")]
    [InlineData("ZALICZKA PIT ZA LISTOPAD", null, null)]
    public void Tytul_przelewu_podatkowego(string tytul, string? okres, string? symbol)
    {
        var p = PrzelewPodatkowy.Z(tytul);
        (p.Okres, p.Symbol).ShouldBe((okres, symbol));
    }

    [Theory]
    [InlineData("/SFP/PIT5L", 1.0)]
    [InlineData("ZALICZKA PIT", 1.0)]
    [InlineData("PODATEK", 0.5)]
    [InlineData("/SFP/VAT-7", null)]
    [InlineData("CIT ZA 11", null)]
    public void Podatek_dochodowy_po_symbolu_lub_slowach(string tytul, double? sila) => PrzelewPodatkowy.Z(tytul).Pasuje("PIT", "PPL").ShouldBe((decimal?)sila);

    [Fact]
    public void Niezalezne_powody_podnosza_pewnosc_ale_nie_ponad_jeden()
    {
        var u = new DaneUstawienParowania { Wagi = new Dictionary<string, decimal> { ["a"] = 0.6m, ["b"] = 0.5m, ["c"] = 1m } };
        SilnikParowania.Pewnosc(u, []).ShouldBe(0m);
        SilnikParowania.Pewnosc(u, [new("a", 1m)]).ShouldBe(0.6m);
        SilnikParowania.Pewnosc(u, [new("a", 1m), new("b", 1m)]).ShouldBe(0.8m);
        SilnikParowania.Pewnosc(u, [new("a", 1m), new("b", 0.5m)]).ShouldBe(0.7m);
        SilnikParowania.Pewnosc(u, [new("a", 1m), new("c", 1m)]).ShouldBe(1m);
        SilnikParowania.Pewnosc(u, [new("nieznany", 1m)]).ShouldBe(0m);
    }

    [Fact]
    public void Ustawienia_pilnuja_zakresow()
    {
        var id = new UstawieniaParowaniaId(Guid.CreateVersion7());
        var firma = new MojeKpir.Domain.SharedKernel.Primitives.TenantId(Guid.CreateVersion7());
        UstawieniaParowania.Utworz(id, firma, new DaneUstawienParowania()).IsSuccess.ShouldBeTrue();
        foreach (var zle in new DaneUstawienParowania[]
        {
            new() { Prog = 0.4m }, new() { Prog = 1.1m }, new() { Minimum = 0.95m }, new() { TolerancjaDni = 91 }, new() { Wagi = new Dictionary<string, decimal> { ["a"] = 2m } },
            new() { Rozpoznawanie = new Dictionary<string, string> { ["zus"] = new('1', 501) } },
        })
        {
            UstawieniaParowania.Utworz(id, firma, zle).IsFailure.ShouldBeTrue();
        }
    }
}
