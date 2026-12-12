using System.Net;
using System.Net.Sockets;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Akcje;

/// <summary>Opcje webhooków akcji własnych (<c>Akcje:Webhook</c>). Domyślnie lista dozwolonych hostów jest pusta, czyli webhooki są wyłączone (deny by default).</summary>
public sealed class WebhookOptions
{
    public const string Section = "Akcje:Webhook";

    /// <summary>Dozwolone hosty: dokładna nazwa, <c>*.przyklad.pl</c> (dowolna poddomena) lub <c>*</c> (dowolny host publiczny).</summary>
    public string[] DozwoloneHosty { get; set; } = [];

    public int TimeoutSekundy { get; set; } = 10;
}

/// <summary>Walidacja adresu webhooka (składnia i allowlista); sprawdzenie adresów IP po rozwiązaniu nazwy robi transport w chwili połączenia.</summary>
public static class WebhookUrlPolicy
{
    public const int MaksDlugosc = 500;

    public static Result<Uri> Waliduj(string? url, IReadOnlyCollection<string> dozwoloneHosty)
    {
        ArgumentNullException.ThrowIfNull(dozwoloneHosty);
        if (string.IsNullOrWhiteSpace(url) || url.Length > MaksDlugosc || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return Error.Validation("akcje.webhook_url", $"Adres webhooka jest wymagany (poprawny URL, do {MaksDlugosc} znaków).");
        }

        if (uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment) || uri.Port != 443)
        {
            return Error.Validation("akcje.webhook_url", "Adres webhooka: wyłącznie https, port 443, bez danych logowania i fragmentu.");
        }

        var host = uri.IdnHost.TrimEnd('.').ToLowerInvariant();
        if (host.Length == 0 || IPAddress.TryParse(host.Trim('[', ']'), out _) || !host.Contains('.', StringComparison.Ordinal)
            || host is "localhost" || host.EndsWith(".localhost", StringComparison.Ordinal) || host.EndsWith(".local", StringComparison.Ordinal)
            || host.EndsWith(".internal", StringComparison.Ordinal) || host.EndsWith(".lan", StringComparison.Ordinal))
        {
            return Error.Validation("akcje.webhook_host", "Host webhooka musi być publiczną nazwą DNS (bez adresów IP i nazw lokalnych).");
        }

        var dozwolone = dozwoloneHosty.Where(h => !string.IsNullOrWhiteSpace(h)).ToList();
        if (dozwolone.Count == 0)
        {
            return Error.BusinessRule("akcje.webhook_wylaczone", "Administrator instancji nie dopuścił żadnych hostów webhooków (Akcje:Webhook:DozwoloneHosty).");
        }

        return dozwolone.Any(wzorzec => Pasuje(host, wzorzec))
            ? uri
            : Error.BusinessRule("akcje.webhook_host_niedozwolony", "Host webhooka nie znajduje się na liście dozwolonych hostów instancji.");
    }

    private static bool Pasuje(string host, string wzorzec)
    {
        var w = wzorzec.Trim().ToLowerInvariant();
        return w == "*"
            || w == host
            || (w.StartsWith("*.", StringComparison.Ordinal) && host.EndsWith(w[1..], StringComparison.Ordinal) && host.Length > w.Length - 1);
    }
}

/// <summary>Klasyfikacja adresów IP: webhook może łączyć się wyłącznie z adresami publicznymi (ochrona przed SSRF).</summary>
public static class PublicIpClassifier
{
    public static bool IsPublic(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsPublicV4(address.GetAddressBytes()),
            AddressFamily.InterNetworkV6 => IsPublicV6(address),
            _ => false,
        };
    }

    private static bool IsPublicV4(byte[] b) => !(
        b[0] == 0                                           // 0.0.0.0/8
        || b[0] == 10                                       // prywatne
        || (b[0] == 100 && b[1] is >= 64 and <= 127)        // CGNAT 100.64/10
        || b[0] == 127                                      // loopback
        || (b[0] == 169 && b[1] == 254)                     // link-local (w tym metadane chmury)
        || (b[0] == 172 && b[1] is >= 16 and <= 31)         // prywatne
        || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2)     // 192.0.0.0/24, TEST-NET-1
        || (b[0] == 192 && b[1] == 168)                     // prywatne
        || (b[0] == 198 && b[1] is 18 or 19)                // benchmark
        || (b[0] == 198 && b[1] == 51 && b[2] == 100)       // TEST-NET-2
        || (b[0] == 203 && b[1] == 0 && b[2] == 113)        // TEST-NET-3
        || b[0] >= 224);                                    // multicast, zarezerwowane, broadcast

    private static bool IsPublicV6(IPAddress a)
    {
        var b = a.GetAddressBytes();
        if (a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.IsIPv6Multicast || IPAddress.IsLoopback(a) || a.Equals(IPAddress.IPv6None) || a.Equals(IPAddress.IPv6Any))
        {
            return false;
        }

        if ((b[0] & 0xFE) == 0xFC)
        {
            return false; // ULA fc00::/7
        }

        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0d && b[3] == 0xb8)
        {
            return false; // dokumentacja 2001:db8::/32
        }

        if (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0 && b[3] == 0)
        {
            return false; // Teredo 2001::/32
        }

        // 6to4 (2002::/16) i NAT64 (64:ff9b::/96) osadzają adres IPv4 — oceniamy go jak zwykły IPv4.
        if (b[0] == 0x20 && b[1] == 0x02)
        {
            return IsPublicV4([b[2], b[3], b[4], b[5]]);
        }

        if (b[0] == 0 && b[1] == 0x64 && b[2] == 0xff && b[3] == 0x9b && b[4..12].All(x => x == 0))
        {
            return IsPublicV4([b[12], b[13], b[14], b[15]]);
        }

        // ::/8 (m.in. zgodne z IPv4 ::a.b.c.d) nie jest adresem publicznym.
        return b[0] != 0;
    }
}
