using System.Net;
using MojeKpir.Application.Akcje;

namespace MojeKpir.Application.UnitTests.Akcje;

/// <summary>Fuzz deterministyczny walidatora adresów webhooków (etap 14a, SSRF): akceptowany adres to zawsze https:443, nazwa DNS spoza zakresów lokalnych i z listy dozwolonych.</summary>
public sealed class WebhookPolicyFuzzTests
{
    private static readonly string[] Dozwolone = ["hooks.example.com", "*.partner.pl"];

    private static readonly string[] Hosty =
    [
        "hooks.example.com", "HOOKS.EXAMPLE.COM.", "a.partner.pl", "127.1", "0x7f.0.0.1", "2130706433", "0177.0.0.1", "[::1]", "[::ffff:127.0.0.1]", "[::ffff:7f00:1]",
        "169.254.169.254", "metadata.google.internal", "localhost", "LOCALHOST.", "x.localhost", "hooks.example.com@127.0.0.1", "127.0.0.1#.partner.pl", "a.partner.pl\\@127.0.0.1",
        "１２７.０.０.１", "hooks.example.com%00.evil.io", "hooks.example.com:443", "xn--80ak6aa92e.com", "0", "0.0.0.0", "[fe80::1%25eth0]", "ho\tks.example.com",
    ];

    private static readonly string[] Schematy = ["https", "http", "HTTPS", "ftp", "file", "gopher", "javascript", ""];

    [Fact]
    public void Zaakceptowany_adres_zawsze_spelnia_wszystkie_niezmienniki()
    {
        var rnd = new Random(14_003);
        var accepted = 0;
        for (var i = 0; i < 20_000; i++)
        {
            var host = Hosty[rnd.Next(Hosty.Length)];
            var port = rnd.Next(4) == 0 ? ":" + rnd.Next(0, 70000) : string.Empty;
            var user = rnd.Next(6) == 0 ? "u:p@" : string.Empty;
            var path = rnd.Next(3) == 0 ? "/" + string.Concat(Enumerable.Range(0, rnd.Next(0, 6)).Select(_ => (char)rnd.Next(0x20, 0x250))) : "/h";
            var fragment = rnd.Next(8) == 0 ? "#f" : string.Empty;
            var url = $"{Schematy[rnd.Next(Schematy.Length)]}://{user}{host}{port}{path}{fragment}";

            var result = WebhookUrlPolicy.Waliduj(url, Dozwolone);
            if (result.IsFailure)
            {
                continue;
            }

            accepted++;
            var uri = result.Value;
            uri.Scheme.ShouldBe("https", url);
            uri.Port.ShouldBe(443, url);
            uri.UserInfo.ShouldBeEmpty(url);
            uri.Fragment.ShouldBeEmpty(url);
            var h = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
            IPAddress.TryParse(h.Trim('[', ']'), out _).ShouldBeFalse(url);
            h.Contains('.', StringComparison.Ordinal).ShouldBeTrue(url);
            (h == "hooks.example.com" || h.EndsWith(".partner.pl", StringComparison.Ordinal)).ShouldBeTrue(url);
        }

        accepted.ShouldBeGreaterThan(0);
    }
}
