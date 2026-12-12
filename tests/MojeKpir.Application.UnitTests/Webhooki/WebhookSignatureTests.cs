using MojeKpir.Application.Webhooki;

namespace MojeKpir.Application.UnitTests.Webhooki;

public sealed class WebhookSignatureTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Okno = TimeSpan.FromMinutes(5);

    private static string Znacznik(DateTimeOffset t) => t.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void Poprawny_podpis_w_oknie_jest_akceptowany()
    {
        var ts = Znacznik(Teraz.AddSeconds(-30));
        var podpis = WebhookSignature.Prefix + WebhookSignature.Sign("sekret", ts, "{\"a\":1}");

        WebhookSignature.Verify("sekret", ts, "{\"a\":1}", podpis, Teraz, Okno).ShouldBeTrue();
    }

    [Fact]
    public void Zmieniona_tresc_zly_sekret_i_zly_prefiks_sa_odrzucane()
    {
        var ts = Znacznik(Teraz);
        var hex = WebhookSignature.Sign("sekret", ts, "body");

        WebhookSignature.Verify("sekret", ts, "body2", WebhookSignature.Prefix + hex, Teraz, Okno).ShouldBeFalse();
        WebhookSignature.Verify("inny", ts, "body", WebhookSignature.Prefix + hex, Teraz, Okno).ShouldBeFalse();
        WebhookSignature.Verify("sekret", ts, "body", hex, Teraz, Okno).ShouldBeFalse();
        WebhookSignature.Verify("sekret", ts, "body", WebhookSignature.Prefix + "00", Teraz, Okno).ShouldBeFalse();
    }

    [Theory]
    [InlineData(-301)]
    [InlineData(301)]
    public void Znacznik_poza_oknem_jest_odrzucany_nawet_z_poprawnym_podpisem(int sekundy)
    {
        var ts = Znacznik(Teraz.AddSeconds(sekundy));
        var podpis = WebhookSignature.Prefix + WebhookSignature.Sign("sekret", ts, "body");

        WebhookSignature.Verify("sekret", ts, "body", podpis, Teraz, Okno).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-1")]
    [InlineData("1.5")]
    public void Niepoprawny_znacznik_jest_odrzucany(string ts) =>
        WebhookSignature.Verify("sekret", ts, "body", WebhookSignature.Prefix + "00", Teraz, Okno).ShouldBeFalse();
}
