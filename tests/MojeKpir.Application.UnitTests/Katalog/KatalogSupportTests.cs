using MojeKpir.Application.Katalog;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.SharedKernel.Results;
using NSubstitute;

namespace MojeKpir.Application.UnitTests.Katalog;

public sealed class KatalogSupportTests
{
    private static readonly DateOnly Dzien = new(2026, 12, 12);

    private static IRuleSetResolver Reguly(Result<IReadOnlyList<string>> wynik)
    {
        var zestaw = Substitute.For<IRuleSet>();
        zestaw.Get(RuleKeys.VatStawki).Returns(wynik);
        var resolver = Substitute.For<IRuleSetResolver>();
        resolver.ForAsync(Dzien, Arg.Any<CancellationToken>()).Returns(zestaw);
        return resolver;
    }

    [Fact]
    public async Task Stawka_z_regul_jest_akceptowana_niezaleznie_od_wielkosci_liter()
    {
        var reguly = Reguly(Result<IReadOnlyList<string>>.Success(["alfa", "ZW"]));
        (await KatalogSupport.SprawdzStawkeAsync(reguly, "ALFA", Dzien, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await KatalogSupport.SprawdzStawkeAsync(reguly, " zw ", Dzien, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Stawka_spoza_regul_to_blad_walidacji_z_lista_dozwolonych()
    {
        var wynik = await KatalogSupport.SprawdzStawkeAsync(Reguly(Result<IReadOnlyList<string>>.Success(["a", "b"])), "c", Dzien, TestContext.Current.CancellationToken);
        wynik.Error.Code.ShouldBe("katalog.stawka_vat");
        wynik.Error.Details!["stawkaVat"][0].ShouldContain("a, b");
    }

    [Fact]
    public async Task Regula_niedostepna_blokuje_zapis_stawki_bez_wartosci_domyslnej()
    {
        var wynik = await KatalogSupport.SprawdzStawkeAsync(
            Reguly(Result<IReadOnlyList<string>>.Failure(Error.BusinessRule("regula.niezweryfikowana", "x"))), "23", Dzien, TestContext.Current.CancellationToken);
        wynik.Error.Code.ShouldBe("regula.niezweryfikowana");
    }

    [Fact]
    public async Task Brak_stawki_nie_wymaga_regul()
    {
        var resolver = Substitute.For<IRuleSetResolver>();
        (await KatalogSupport.SprawdzStawkeAsync(resolver, null, Dzien, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        await resolver.DidNotReceive().ForAsync(Arg.Any<DateOnly>(), Arg.Any<CancellationToken>());
    }

    private sealed class DodatkoweJednostki : IJednostkaMiaryZrodlo
    {
        public IEnumerable<JednostkaMiary> Jednostki => [new("para", "para", "para")];
    }

    [Fact]
    public async Task Rejestr_laczy_zrodla_i_odrzuca_duplikaty()
    {
        var rejestr = new RejestrJednostek([new PodstawoweJednostkiMiary(), new DodatkoweJednostki()]);
        (await rejestr.IstniejeAsync("para", TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await rejestr.IstniejeAsync("szt", TestContext.Current.CancellationToken)).ShouldBeTrue();
        (await rejestr.IstniejeAsync("nieznana", TestContext.Current.CancellationToken)).ShouldBeFalse();
        rejestr.Wszystkie.Select(j => j.Klucz).ShouldBe([.. rejestr.Wszystkie.Select(j => j.Klucz).Order(StringComparer.Ordinal)]);
        Should.Throw<InvalidOperationException>(() => new RejestrJednostek([new PodstawoweJednostkiMiary(), new PodstawoweJednostkiMiary()]));

        (await KatalogSupport.SprawdzJednostkeAsync(rejestr, " SZT ", TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await KatalogSupport.SprawdzJednostkeAsync(rejestr, "xx", TestContext.Current.CancellationToken)).Error.Code.ShouldBe("katalog.jednostka");
    }

    [Fact]
    public void Walidator_wyszukiwania_pilnuje_frazy_i_rodzaju()
    {
        var walidator = new SzukajPozycjiKataloguValidator();
        walidator.Validate(new SzukajPozycjiKatalogu("ab", "towar", null, null, false, null, null, null)).IsValid.ShouldBeTrue();
        walidator.Validate(new SzukajPozycjiKatalogu("a", null, null, null, false, null, null, null)).IsValid.ShouldBeFalse();
        walidator.Validate(new SzukajPozycjiKatalogu(null, "cos", null, null, false, null, null, null)).IsValid.ShouldBeFalse();
    }
}
