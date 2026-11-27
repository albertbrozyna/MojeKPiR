using MojeKpir.Domain.Identity;

namespace MojeKpir.Domain.UnitTests.Identity;

public sealed class SesjaUzytkownikaTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan ZycieSesji = TimeSpan.FromDays(30);
    private static readonly TimeSpan ZycieTokenu = TimeSpan.FromDays(7);

    private static (SesjaUzytkownika Sesja, RefreshToken Token) Nowa() =>
        SesjaUzytkownika.Utworz(
            new SesjaId(Guid.CreateVersion7()), new UserId(Guid.CreateVersion7()), KanalSesji.Token,
            "agent", "10.0.0.1", T0, ZycieSesji, new RefreshTokenId(Guid.CreateVersion7()), "h0", ZycieTokenu);

    private static RefreshTokenId Id() => new(Guid.CreateVersion7());

    [Fact]
    public void Rotacja_wydaje_nowy_token_i_oznacza_stary_jako_wykorzystany()
    {
        var (sesja, _) = Nowa();

        var wynik = sesja.Rotuj("h0", Id(), "h1", T0.AddMinutes(5), ZycieTokenu, "10.0.0.2");

        wynik.IsSuccess.ShouldBeTrue();
        sesja.Tokeny.Count.ShouldBe(2);
        sesja.Tokeny.Single(t => t.Hash == "h0").Wykorzystano.ShouldBe(T0.AddMinutes(5));
        sesja.IpOstatniegoUzycia.ShouldBe("10.0.0.2");
    }

    [Fact]
    public void Ponowne_uzycie_starego_tokenu_odwoluje_cala_sesje_i_zglasza_zdarzenie()
    {
        var (sesja, _) = Nowa();
        sesja.Rotuj("h0", Id(), "h1", T0.AddMinutes(1), ZycieTokenu, null).IsSuccess.ShouldBeTrue();

        var reuse = sesja.Rotuj("h0", Id(), "h2", T0.AddMinutes(2), ZycieTokenu, null);

        reuse.IsFailure.ShouldBeTrue();
        reuse.Error.Code.ShouldBe("auth.refresh_reuse_detected");
        sesja.Odwolana.ShouldBeTrue();
        sesja.DomainEvents.OfType<WykrytoPonowneUzycieTokenu>().ShouldHaveSingleItem();
        sesja.Rotuj("h1", Id(), "h3", T0.AddMinutes(3), ZycieTokenu, null).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Nieznany_hash_jest_odrzucany_bez_odwolania_sesji()
    {
        var (sesja, _) = Nowa();

        var wynik = sesja.Rotuj("obcy", Id(), "h1", T0, ZycieTokenu, null);

        wynik.Error.Code.ShouldBe("auth.invalid_refresh_token");
        sesja.Odwolana.ShouldBeFalse();
    }

    [Fact]
    public void Limit_absolutny_nie_jest_przedluzany_rotacja()
    {
        var (sesja, _) = Nowa();
        var czas = T0;
        var hash = "h0";
        for (var i = 1; i <= 3; i++)
        {
            czas = czas.AddDays(6);
            var wynik = sesja.Rotuj(hash, Id(), $"h{i}", czas, ZycieTokenu, null);
            wynik.IsSuccess.ShouldBeTrue();
            hash = $"h{i}";
        }

        sesja.WygasaO.ShouldBe(T0 + ZycieSesji);
        sesja.Rotuj(hash, Id(), "hx", T0 + ZycieSesji, ZycieTokenu, null).IsFailure.ShouldBeTrue();
        sesja.Tokeny.Max(t => t.WygasaO).ShouldBeLessThanOrEqualTo(T0 + ZycieSesji);
    }

    [Fact]
    public void Wygasly_token_jest_odrzucany()
    {
        var (sesja, _) = Nowa();

        sesja.Rotuj("h0", Id(), "h1", T0 + ZycieTokenu, ZycieTokenu, null).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Losowe_sekwencje_rotacji_zachowuja_niezmienniki()
    {
        var rng = new Random(42);
        for (var run = 0; run < 200; run++)
        {
            var (sesja, _) = Nowa();
            var biezacy = "h0";
            var uzyte = new List<string>();
            var czas = T0;
            for (var krok = 0; krok < 20; krok++)
            {
                czas = czas.AddHours(rng.Next(1, 48));
                var uzyjStarego = uzyte.Count > 0 && rng.Next(4) == 0;
                var hash = uzyjStarego ? uzyte[rng.Next(uzyte.Count)] : biezacy;
                var nowy = $"h{run}-{krok}";
                var wynik = sesja.Rotuj(hash, Id(), nowy, czas, ZycieTokenu, null);
                if (wynik.IsSuccess)
                {
                    uzyte.Add(biezacy);
                    biezacy = nowy;
                    sesja.Odwolana.ShouldBeFalse();
                }
                else if (uzyjStarego && sesja.Tokeny.Single(t => t.Hash == hash).WygasaO > czas)
                {
                    sesja.Odwolana.ShouldBeTrue();
                    break;
                }

                sesja.Tokeny.Count(t => t.Wykorzystano is null).ShouldBeLessThanOrEqualTo(1);
            }
        }
    }

    [Fact]
    public void Nazwa_jest_przycinana_i_ograniczona()
    {
        var (sesja, _) = Nowa();

        sesja.Nazwij("  Laptop  ").IsSuccess.ShouldBeTrue();
        sesja.Nazwa.ShouldBe("Laptop");
        sesja.Nazwij(new string('x', 101)).Error.Code.ShouldBe("sesja.nazwa_za_dluga");
    }
}

public sealed class PolitykaHaslaTests
{
    [Theory]
    [InlineData("", false)]
    [InlineData("krotkie", false)]
    [InlineData("dwanascieznak", true)]
    [InlineData("zażółć gęślą jaźń", true)]
    public void Dlugosc_minimalna(string haslo, bool ok) => PolitykaHasla.Waliduj(haslo).IsSuccess.ShouldBe(ok);

    [Fact]
    public void Brak_regul_kompozycji_i_limit_gorny_co_najmniej_64()
    {
        PolitykaHasla.Waliduj(new string('a', 64)).IsSuccess.ShouldBeTrue();
        PolitykaHasla.Waliduj(new string('a', PolitykaHasla.MaksymalnaDlugosc + 1)).IsFailure.ShouldBeTrue();
        PolitykaHasla.MaksymalnaDlugosc.ShouldBeGreaterThanOrEqualTo(64);
    }
}
