using MojeKpir.Application.UkladyUI;

namespace MojeKpir.Application.UnitTests.UkladyUI;

public sealed class UkladOczyszczanieTests
{
    private static readonly UkladPoleKatalogDto[] Katalog =
    [
        new("nazwa", "Nazwa", "text", true, false, true, false),
        new("telefon", "Telefon", "text", false, true, false, false),
        new("nowe", "Nowe", "text", false, true, false, true),
    ];

    [Fact]
    public void Formularz_usuwa_nieznane_wymusza_widocznosc_i_dopisuje_brakujace_na_koncu()
    {
        var m = new UkladModel
        {
            Pola = [new("nazwa", false, Kolejnosc: 3), new("usuniete", true, Kolejnosc: 99), new("telefon", false, Kolejnosc: 7, Sekcja: "brak")],
            Sekcje = [new("s1", Zakladka: "brak")],
        };

        var wynik = UkladOczyszczanie.Formularz(m, Katalog);

        wynik.Pola.Select(p => p.Klucz).ShouldBe(["nazwa", "telefon", "nowe"]);
        wynik.Pola[0].Widoczne.ShouldBeTrue("pole wymagane nie może zniknąć");
        wynik.Pola[1].Widoczne.ShouldBeFalse();
        wynik.Pola[1].Sekcja.ShouldBeNull();
        wynik.Pola[2].Kolejnosc.ShouldBeGreaterThan(7);
        wynik.Sekcje.Single().Zakladka.ShouldBeNull();
    }

    [Fact]
    public void Formularz_ignoruje_duplikaty_i_kolumny()
    {
        var wynik = UkladOczyszczanie.Formularz(new UkladModel { Pola = [new("nazwa"), new("nazwa", false)], Kolumny = [new("nazwa")], Sortowanie = new("nazwa") }, Katalog);

        wynik.Pola.Count(p => p.Klucz == "nazwa").ShouldBe(1);
        wynik.Kolumny.ShouldBeEmpty();
        wynik.Sortowanie.ShouldBeNull();
    }

    [Fact]
    public void Lista_usuwa_nieznane_dopisuje_brakujace_i_pilnuje_przynajmniej_jednej_widocznej()
    {
        var m = new UkladModel { Kolumny = [new("nazwa", false), new("telefon", false), new("zniknela")], Sortowanie = new("telefon") };

        var wynik = UkladOczyszczanie.Lista(m, Katalog[..2]);
        UkladOczyszczanie.Lista(new UkladModel(), Katalog).Kolumny.Select(k => k.Klucz).ShouldBe(["nazwa", "telefon", "nowe"]);

        wynik.Kolumny.Select(k => k.Klucz).ShouldBe(["nazwa", "telefon"]);
        wynik.Kolumny.ShouldAllBe(k => k.Widoczna, "gdy wszystko ukryte, układ wraca do widoczności");
        wynik.Sortowanie.ShouldBeNull("telefon nie jest sortowalny");
        UkladOczyszczanie.Lista(new UkladModel { Kolumny = [new("nazwa")], Sortowanie = new("nazwa", "desc") }, Katalog).Sortowanie!.Kierunek.ShouldBe("desc");
    }
}
