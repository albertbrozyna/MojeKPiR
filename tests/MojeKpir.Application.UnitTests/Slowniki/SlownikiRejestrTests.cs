using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.PolaWlasne.Types;
using MojeKpir.Application.Slowniki;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;
using MojeKpir.Domain.Slowniki;
using NSubstitute;

namespace MojeKpir.Application.UnitTests.Slowniki;

public sealed class SlownikiRejestrTests
{
    private sealed class Zrodlo(params SlownikWbudowany[] slowniki) : ISlownikZrodlo
    {
        public IEnumerable<SlownikWbudowany> Slowniki => slowniki;
    }

    private sealed class FakeResolver : IReferenceResolver
    {
        public bool IsKnownEntity(string entityType) => false;

        public Task<bool> ExistsAsync(string entityType, Guid id, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private static readonly SlownikWbudowany Priorytety = new("priorytety", "Priorytety", [new("niski", "Niski"), new("wysoki", """{"pl":"Wysoki","en":"High"}""")]);

    private static ITranslator Translator()
    {
        var t = Substitute.For<ITranslator>();
        t.Label(Arg.Any<string?>()).Returns(c => c.Arg<string?>() ?? string.Empty);
        t.Label(Arg.Any<LocalizedText>(), Arg.Any<string?>()).Returns(c => c.Arg<LocalizedText>().Resolve(["pl"]) ?? c.ArgAt<string?>(1) ?? string.Empty);
        return t;
    }

    private static (RejestrSlownikow Rejestr, ISlownikWlasnyRepository Repo) Rejestr(params ISlownikZrodlo[] zrodla)
    {
        var repo = Substitute.For<ISlownikWlasnyRepository>();
        return (new RejestrSlownikow(repo, zrodla, Translator()), repo);
    }

    private static SlownikWlasny Firmowy()
    {
        var s = SlownikWlasny.Utworz(new SlownikWlasnyId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "segmenty", new("Segmenty"), null, DateTimeOffset.UnixEpoch).Value;
        s.DodajPozycje("mala", new("Mała"), null, null);
        s.DodajPozycje("duza", new("Duża"), null, null);
        s.DezaktywujPozycje("duza");
        return s;
    }

    [Fact]
    public async Task Rejestr_laczy_wbudowane_i_firmowe_a_wbudowane_maja_pierwszenstwo()
    {
        var (rejestr, repo) = Rejestr(new Zrodlo(Priorytety));
        repo.FindByKodAsync("segmenty", Arg.Any<CancellationToken>()).Returns(Firmowy());
        var ct = TestContext.Current.CancellationToken;

        rejestr.JestWbudowany("PRIORYTETY").ShouldBeTrue();
        var wbudowany = (await rejestr.ZnajdzAsync("priorytety", ct))!;
        wbudowany.Wbudowany.ShouldBeTrue();
        wbudowany.Pozycje.Select(p => p.Kolejnosc).ShouldBe([10, 20]);
        (await rejestr.ZnajdzAsync("segmenty", ct))!.Wbudowany.ShouldBeFalse();
        (await rejestr.ZnajdzAsync("brak", ct)).ShouldBeNull();
        (await rejestr.ZnajdzAsync("Zły Kod!", ct)).ShouldBeNull();

        (await rejestr.CzyAktywnaPozycjaAsync("segmenty", "mala", ct)).ShouldBeTrue();
        (await rejestr.CzyAktywnaPozycjaAsync("segmenty", "duza", ct)).ShouldBeFalse();
        (await rejestr.CzyAktywnaPozycjaAsync("priorytety", "wysoki", ct)).ShouldBeTrue();
        (await rejestr.CzyAktywnaPozycjaAsync("brak", "x", ct)).ShouldBeFalse();
    }

    [Fact]
    public void Duplikat_lub_niepoprawny_slownik_wbudowany_to_blad_konfiguracji()
    {
        Should.Throw<InvalidOperationException>(() => Rejestr(new Zrodlo(Priorytety), new Zrodlo(Priorytety)).Rejestr.JestWbudowany("x"));
        Should.Throw<InvalidOperationException>(() => Rejestr(new Zrodlo(new SlownikWbudowany("Zły", "X", []))).Rejestr.JestWbudowany("x"));
        Should.Throw<InvalidOperationException>(() =>
            Rejestr(new Zrodlo(new SlownikWbudowany("dup", "X", [new("a", "A"), new("a", "B")]))).Rejestr.JestWbudowany("x"));
    }

    [Fact]
    public async Task Typ_pola_slownik_waliduje_opcje_i_wartosci_wzgledem_aktywnych_pozycji()
    {
        var (rejestr, repo) = Rejestr();
        repo.FindByKodAsync("segmenty", Arg.Any<CancellationToken>()).Returns(Firmowy());
        var typ = new SlownikFieldType(rejestr);
        var resolver = new FakeResolver();
        var opcje = FieldNode.Map([new FieldProperty("slownik", FieldNode.Of("segmenty"))]);

        typ.ValidateOptions(opcje, resolver).IsSuccess.ShouldBeTrue();
        typ.ValidateOptions(null, resolver).IsFailure.ShouldBeTrue();
        typ.ValidateOptions(FieldNode.Map([new FieldProperty("slownik", FieldNode.Of("Zły Kod"))]), resolver).IsFailure.ShouldBeTrue();
        typ.ValidateOptions(FieldNode.Map([new FieldProperty("slownik", FieldNode.Of("a")), new FieldProperty("inne", FieldNode.Of(1))]), resolver).IsFailure.ShouldBeTrue();

        var ctx = new FieldContext("segment", opcje, resolver);
        var ct = TestContext.Current.CancellationToken;
        (await typ.NormalizeAsync(FieldNode.Of("MALA"), ctx, ct)).Value.ToJson().ShouldBe("\"mala\"");
        (await typ.NormalizeAsync(FieldNode.Of("duza"), ctx, ct)).IsFailure.ShouldBeTrue();
        (await typ.NormalizeAsync(FieldNode.Of("brak"), ctx, ct)).IsFailure.ShouldBeTrue();
        (await typ.NormalizeAsync(FieldNode.Of(5), ctx, ct)).IsFailure.ShouldBeTrue();

        var ui = typ.UiHints(opcje);
        (ui.UiType, ui.LookupSource).ShouldBe(("slownik", "segmenty"));
        typ.PlanFilter("eq", " MALA ", ctx).Value.ContainsValue!.ToJson().ShouldBe("\"mala\"");
        typ.PlanFilter("gt", "x", ctx).IsFailure.ShouldBeTrue();
    }
}
