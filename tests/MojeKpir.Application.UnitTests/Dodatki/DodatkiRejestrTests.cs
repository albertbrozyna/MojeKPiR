using MojeKpir.Application.Dodatki;
using MojeKpir.Extensions.Ui;

namespace MojeKpir.Application.UnitTests.Dodatki;

/// <summary>Walidacja deklaracji ekranów dodatków (ADR-069): błędna deklaracja jest pomijana z powodem, poprawne ekrany trafiają do rejestru.</summary>
public sealed class DodatkiRejestrTests
{
    private static readonly AddonField[] Pola = [new("nazwa", AddonFieldTypes.Text, "Nazwa", 1)];

    [Fact]
    public void Rejestr_przyjmuje_poprawne_i_odrzuca_bledne_deklaracje_z_powodem()
    {
        var rejestr = DodatkiRejestr.Zbuduj([typeof(DodatkiRejestrTests).Assembly], null);
        var dodatek = typeof(DodatkiRejestrTests).Assembly.GetName().Name!.ToLowerInvariant();

        rejestr.Ekrany.Select(e => e.Ekran.Id).ShouldBe(["formularz", "lista"]);
        rejestr.Znajdz(dodatek, "lista")!.ZasobUkladu.ShouldBe($"dodatek.{dodatek}.lista");
        rejestr.Znajdz(dodatek, "lista")!.Sciezka.ShouldBe($"/dodatki/{dodatek}/lista");
        rejestr.Odrzucone.Select(o => o.Ekran).ShouldBe(["Zle Id", "lista", "sierota", null], ignoreOrder: true);
        rejestr.Odrzucone.Single(o => o.Ekran == "sierota").Powod.ShouldContain("nie istnieje");
        rejestr.Odrzucone.Single(o => o.Ekran is null).Powod.ShouldContain("konstruktor");
    }

    [Theory]
    [InlineData("../admin")]
    [InlineData("/api/v1/x")]
    [InlineData("a//b")]
    [InlineData("https://zly.example")]
    public void DataEndpoint_musi_byc_sciezka_wzgledna(string endpoint) =>
        new AddonScreen("e", AddonScreenKinds.List, "T", "x.odczyt", endpoint, Pola).Validate().ShouldNotBeNull();

    [Fact]
    public void Pole_wyboru_wymaga_opcji_a_typ_musi_byc_znany() =>
        new AddonScreen("e", AddonScreenKinds.Form, "T", "x.odczyt", "x", [new AddonField("a", AddonFieldTypes.Enum, "A", 1), new AddonField("b", "skrypt", "B", 2)])
            .Validate().ShouldNotBeNull();

    public sealed class PoprawneEkrany : IAddonScreenProvider
    {
        public IEnumerable<AddonScreen> Screens =>
        [
            new("lista", AddonScreenKinds.List, "Lista", "x.odczyt", "x", Pola, FormScreen: "formularz", Menu: new AddonMenuItem("Dodatki", 1)),
            new("formularz", AddonScreenKinds.Form, "Formularz", "x.odczyt", "x", Pola, ListScreen: "lista"),
            new("lista", AddonScreenKinds.List, "Duplikat", "x.odczyt", "x", Pola),
            new("Zle Id", AddonScreenKinds.List, "Zły", "x.odczyt", "x", Pola),
            new("sierota", AddonScreenKinds.List, "Sierota", "x.odczyt", "x", Pola, FormScreen: "brak"),
        ];
    }

    public sealed class BezKonstruktoraBezparametrowego(string prefiks) : IAddonScreenProvider
    {
        public IEnumerable<AddonScreen> Screens => [new(prefiks, AddonScreenKinds.List, "T", "x.odczyt", "x", Pola)];
    }
}
