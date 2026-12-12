using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Webhooki;

namespace MojeKpir.Domain.UnitTests.Webhooki;

public sealed class WebhookiDomainTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static SubskrypcjaWebhooka Subskrypcja(params string[] typy) =>
        SubskrypcjaWebhooka.Utworz(new SubskrypcjaWebhookaId(Guid.CreateVersion7()), Tenant, "ERP", "https://hooks.example.com/x", typy.Length == 0 ? ["kontrahenci.created.v1"] : typy, true, "szyfr", Teraz).Value;

    private static DostawaWebhooka Dostawa() =>
        DostawaWebhooka.Zaplanuj(new DostawaWebhookaId(Guid.CreateVersion7()), Tenant, new SubskrypcjaWebhookaId(Guid.CreateVersion7()), "kontrahenci.created.v1", "{}", false, Teraz).Value;

    [Fact]
    public void Subskrypcja_normalizuje_typy_i_zglasza_zdarzenie()
    {
        var s = Subskrypcja("kontrahenci.created.v1", "firmy.firma-created.v1", "kontrahenci.created.v1");

        s.TypyZdarzen.ShouldBe(["firmy.firma-created.v1", "kontrahenci.created.v1"]);
        s.Obejmuje("kontrahenci.created.v1").ShouldBeTrue();
        s.Obejmuje("kontrahenci.changed.v1").ShouldBeFalse();
        s.DomainEvents.Single().ShouldBeOfType<SubskrypcjaWebhookaZmieniona>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("zle")]
    [InlineData("kontrahenci.created")]
    [InlineData("Kontrahenci.created.v1")]
    [InlineData("kontrahenci..created.v1")]
    [InlineData("kontrahenci.created.v0")]
    public void Niepoprawny_typ_zdarzenia_jest_odrzucony(string typ) =>
        SubskrypcjaWebhooka.Utworz(new SubskrypcjaWebhookaId(Guid.CreateVersion7()), Tenant, "ERP", "https://hooks.example.com/x", [typ], true, "s", Teraz).IsFailure.ShouldBeTrue();

    [Fact]
    public void Wylaczona_subskrypcja_nie_obejmuje_zdarzen()
    {
        var s = Subskrypcja();
        s.Zmien("ERP", "https://hooks.example.com/x", ["kontrahenci.created.v1"], false).IsSuccess.ShouldBeTrue();
        s.Obejmuje("kontrahenci.created.v1").ShouldBeFalse();
    }

    [Fact]
    public void Dostawa_przechodzi_przez_ponawianie_do_dead_letter_i_mozna_ja_ponowic()
    {
        var d = Dostawa();
        d.DomainEvents.Single().ShouldBeOfType<DostawaWebhookaZaplanowana>();
        d.ClearDomainEvents();
        d.Ponow().IsFailure.ShouldBeTrue(); // oczekująca nie wymaga ponowienia

        var przejsciowy = new WynikProbyWebhooka(RodzajWynikuWebhooka.Przejsciowy, 503, "Service\nUnavailable");
        d.ZapiszProbe(przejsciowy, 3, Teraz).ShouldBe(StatusDostawyWebhooka.Ponawianie);
        d.ZapiszProbe(przejsciowy, 3, Teraz).ShouldBe(StatusDostawyWebhooka.Ponawianie);
        d.ZapiszProbe(przejsciowy, 3, Teraz).ShouldBe(StatusDostawyWebhooka.Martwa);
        d.Proby.ShouldBe(3);
        d.Odpowiedz.ShouldBe("Service Unavailable");

        d.Ponow().IsSuccess.ShouldBeTrue();
        d.Status.ShouldBe(StatusDostawyWebhooka.Oczekuje);
        d.Proby.ShouldBe(0);
        d.DomainEvents.Single().ShouldBeOfType<DostawaWebhookaZaplanowana>();

        d.ZapiszProbe(new WynikProbyWebhooka(RodzajWynikuWebhooka.Sukces, 200, null), 3, Teraz).ShouldBe(StatusDostawyWebhooka.Dostarczona);
        d.DostarczonoO.ShouldBe(Teraz);
        d.Ponow().IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Blad_trwaly_konczy_dostawe_bez_ponowien_ale_mozna_ja_ponowic_recznie()
    {
        var d = Dostawa();
        d.ZapiszProbe(new WynikProbyWebhooka(RodzajWynikuWebhooka.Trwaly, 404, null), 6, Teraz).ShouldBe(StatusDostawyWebhooka.Niepowodzenie);
        d.Ponow().IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Odpowiedz_jest_skracana()
    {
        DostawaWebhooka.Skroc(new string('x', 5000))!.Length.ShouldBe(ReguliWebhookow.MaksOdpowiedz);
        DostawaWebhooka.Skroc(null).ShouldBeNull();
    }

    [Fact]
    public void Test_ping_nie_zglasza_zdarzenia_i_nie_ma_statusu_ponawiania()
    {
        var d = DostawaWebhooka.UtworzTest(
            new DostawaWebhookaId(Guid.CreateVersion7()), Tenant, new SubskrypcjaWebhookaId(Guid.CreateVersion7()), "{}", new WynikProbyWebhooka(RodzajWynikuWebhooka.Przejsciowy, 500, null), Teraz);

        d.DomainEvents.ShouldBeEmpty();
        d.Test.ShouldBeTrue();
        d.Status.ShouldBe(StatusDostawyWebhooka.Niepowodzenie);
    }

    [Fact]
    public void Zbyt_duzy_ladunek_jest_odrzucony() =>
        DostawaWebhooka.Zaplanuj(new DostawaWebhookaId(Guid.CreateVersion7()), Tenant, new SubskrypcjaWebhookaId(Guid.CreateVersion7()), "a.b.v1", new string('x', ReguliWebhookow.MaksLadunek + 1), false, Teraz).IsFailure.ShouldBeTrue();
}
