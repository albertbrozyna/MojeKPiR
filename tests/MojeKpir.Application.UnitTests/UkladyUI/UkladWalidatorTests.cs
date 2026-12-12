using MojeKpir.Application.UkladyUI;

namespace MojeKpir.Application.UnitTests.UkladyUI;

public sealed class UkladWalidatorTests
{
    private static readonly UkladPoleKatalogDto[] Formularz =
    [
        new("nazwa", "Nazwa", "text", true, false, false, false),
        new("telefon", "Telefon", "text", false, true, false, false),
        new("kraj", "Kraj", "text", true, true, false, false),
        new("polaWlasne.x", "X", "text", false, true, false, true),
    ];

    private static readonly UkladPoleKatalogDto[] Lista =
    [
        new("nazwa", "Nazwa", "text", false, true, true, false),
        new("telefon", "Telefon", "text", false, true, false, false),
    ];

    [Fact]
    public void Poprawny_uklad_formularza_przechodzi()
    {
        var m = new UkladModel
        {
            Zakladki = [new("a", "Ogólne")],
            Sekcje = [new("s1", "Dane", "a", 0, 12)],
            Pola = [new("nazwa", true, "Firma", 1, "s1", 1, 1, 6), new("telefon", false), new("kraj", false), new("polaWlasne.x", true, Wyrownanie: "right", Polozenie: "left")],
        };

        UkladWalidator.Waliduj(m, RodzajeUkladu.Formularz, Formularz).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Pole_wymagane_bez_domyslnej_nie_moze_byc_ukryte_a_z_domyslna_moze()
    {
        var wynik = UkladWalidator.Waliduj(new UkladModel { Pola = [new("nazwa", false)] }, RodzajeUkladu.Formularz, Formularz);

        wynik.Error.Details!.ShouldContainKey("pola[nazwa]");
        UkladWalidator.Waliduj(new UkladModel { Pola = [new("kraj", false)] }, RodzajeUkladu.Formularz, Formularz).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("<script>")]
    [InlineData("x>y")]
    [InlineData("tab\there")]
    [InlineData("")]
    public void Etykieta_nie_moze_zawierac_html_ani_znakow_sterujacych(string etykieta)
    {
        UkladWalidator.Waliduj(new UkladModel { Pola = [new("telefon", Etykieta: etykieta)] }, RodzajeUkladu.Formularz, Formularz).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Etykieta_ze_znakami_specjalnymi_bez_nawiasow_jest_dozwolona()
    {
        UkladWalidator.Waliduj(new UkladModel { Pola = [new("telefon", Etykieta: "Tel. & fax \"biuro\" 'x'")] }, RodzajeUkladu.Formularz, Formularz).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Nieznane_pola_duplikaty_i_zle_odwolania_sa_odrzucane()
    {
        var m = new UkladModel
        {
            Sekcje = [new("s1"), new("s1"), new("Zly Id")],
            Pola = [new("nie.ma"), new("telefon"), new("telefon"), new("nazwa", Sekcja: "brak"), new("kraj", Kolumna: 12, Szerokosc: 2), new("polaWlasne.x", Wyrownanie: "justify", Polozenie: "middle")],
        };

        var d = UkladWalidator.Waliduj(m, RodzajeUkladu.Formularz, Formularz).Error.Details!;

        d.ShouldContainKey("pola[nie.ma]");
        d.ShouldContainKey("sekcje");
        d["pola[telefon]"].ShouldContain(x => x.Contains("więcej niż raz"));
        d["pola[nazwa]"].ShouldContain(x => x.Contains("sekcję"));
        d["pola[kraj]"].ShouldContain(x => x.Contains("poza siatkę"));
        d["pola[polaWlasne.x]"].Length.ShouldBe(2);
    }

    [Fact]
    public void Limity_liczebnosci_sa_egzekwowane()
    {
        UkladWalidator.Waliduj(new UkladModel { Zakladki = [.. Enumerable.Range(0, 11).Select(i => new UkladZakladka($"z{i}", "Z"))] }, RodzajeUkladu.Formularz, Formularz).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Sekcje = [.. Enumerable.Range(0, 51).Select(i => new UkladSekcja($"s{i}"))] }, RodzajeUkladu.Formularz, Formularz).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Pola = [.. Enumerable.Range(0, 401).Select(i => new UkladPole($"p{i}"))] }, RodzajeUkladu.Formularz, Formularz).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(null, RodzajeUkladu.Formularz, Formularz).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Uklad_formularza_i_listy_nie_mieszaja_sie()
    {
        UkladWalidator.Waliduj(new UkladModel { Kolumny = [new("nazwa")] }, RodzajeUkladu.Formularz, Formularz).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Pola = [new("nazwa")] }, RodzajeUkladu.Lista, Lista).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Uklad_listy_waliduje_szerokosc_sortowanie_i_widocznosc()
    {
        UkladWalidator.Waliduj(new UkladModel { Kolumny = [new("nazwa", Szerokosc: 200, Wyrownanie: "right"), new("telefon", false)], Sortowanie = new("nazwa", "desc") }, RodzajeUkladu.Lista, Lista).IsSuccess.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Kolumny = [new("nazwa", Szerokosc: 39)] }, RodzajeUkladu.Lista, Lista).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Kolumny = [new("nazwa", Szerokosc: 801)] }, RodzajeUkladu.Lista, Lista).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Kolumny = [new("nazwa")], Sortowanie = new("telefon", "asc") }, RodzajeUkladu.Lista, Lista).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Kolumny = [new("nazwa")], Sortowanie = new("nazwa", "up") }, RodzajeUkladu.Lista, Lista).IsFailure.ShouldBeTrue();
        UkladWalidator.Waliduj(new UkladModel { Kolumny = [new("nazwa", false), new("telefon", false)] }, RodzajeUkladu.Lista, Lista).IsFailure.ShouldBeTrue();
    }
}
