using System.Net;
using MojeKpir.Application.Akcje;

namespace MojeKpir.Application.UnitTests.Akcje;

public sealed class WebhookPolicyTests
{
    private static readonly string[] Dozwolone = ["hooks.example.com", "*.partner.pl"];

    [Theory]
    [InlineData("https://hooks.example.com/a/b?x=1")]
    [InlineData("https://HOOKS.example.com./a")]
    [InlineData("https://api.partner.pl/hook")]
    public void Poprawne_adresy_przechodza(string url) => WebhookUrlPolicy.Waliduj(url, Dozwolone).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nie-url")]
    [InlineData("http://hooks.example.com/a")]                 // nie https
    [InlineData("https://hooks.example.com:8443/a")]           // inny port
    [InlineData("https://user:pass@hooks.example.com/a")]      // dane logowania
    [InlineData("https://hooks.example.com/a#frag")]           // fragment
    [InlineData("https://127.0.0.1/a")]                        // literał IP
    [InlineData("https://[::1]/a")]
    [InlineData("https://169.254.169.254/latest/meta-data")]   // metadane chmury
    [InlineData("https://localhost/a")]
    [InlineData("https://intranet/a")]                         // jednoczłonowa nazwa
    [InlineData("https://srv.local/a")]
    [InlineData("https://db.internal/a")]
    [InlineData("ftp://hooks.example.com/a")]
    public void Niepoprawne_adresy_sa_odrzucane_jako_walidacja(string? url)
    {
        var wynik = WebhookUrlPolicy.Waliduj(url, ["*"]);

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Type.ShouldBe(MojeKpir.Domain.SharedKernel.Results.ErrorType.Validation);
    }

    [Theory]
    [InlineData("https://obcy.example.org/a")]
    [InlineData("https://partner.pl/a")]            // *.partner.pl nie obejmuje domeny nadrzędnej
    [InlineData("https://evilpartner.pl/a")]        // ani sufiksu bez kropki
    [InlineData("https://hooks.example.com.evil.io/a")]
    public void Host_poza_allowlista_jest_odrzucany(string url)
    {
        var wynik = WebhookUrlPolicy.Waliduj(url, Dozwolone);

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe("akcje.webhook_host_niedozwolony");
    }

    [Fact]
    public void Pusta_allowlista_wylacza_webhooki()
    {
        var wynik = WebhookUrlPolicy.Waliduj("https://hooks.example.com/a", []);

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe("akcje.webhook_wylaczone");
    }

    [Fact]
    public void Gwiazdka_dopuszcza_dowolny_publiczny_host_ale_nie_lokalny()
    {
        WebhookUrlPolicy.Waliduj("https://cokolwiek.example.net/a", ["*"]).IsSuccess.ShouldBeTrue();
        WebhookUrlPolicy.Waliduj("https://localhost/a", ["*"]).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("1.1.1.1", true)]
    [InlineData("93.184.216.34", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("192.0.2.10", false)]
    [InlineData("198.18.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("::", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fc00::1", false)]
    [InlineData("fd12:3456::1", false)]
    [InlineData("ff02::1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]       // IPv4 zmapowany do IPv6
    [InlineData("::ffff:8.8.8.8", true)]
    [InlineData("2002:7f00:0001::1", false)]      // 6to4 osadzający 127.0.0.1
    [InlineData("64:ff9b::7f00:1", false)]        // NAT64 osadzający 127.0.0.1
    [InlineData("2606:4700:4700::1111", true)]
    public void Klasyfikacja_adresow_ip(string ip, bool publiczny) => PublicIpClassifier.IsPublic(IPAddress.Parse(ip)).ShouldBe(publiczny);
}
