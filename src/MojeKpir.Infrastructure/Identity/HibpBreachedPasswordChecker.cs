using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Infrastructure.Identity;

public sealed class BreachCheckOptions
{
    public const string Section = "Identity:BreachCheck";

    public bool Enabled { get; set; }

    public bool FailOpen { get; set; } = true;

    public int TimeoutSeconds { get; set; } = 3;

    public string BaseUrl { get; set; } = "https://api.pwnedpasswords.com/";
}

/// <summary>HIBP Pwned Passwords (k-anonymity): do usługi trafia wyłącznie 5-znakowy prefiks SHA-1; <c>Add-Padding</c> ukrywa liczbę trafień.</summary>
internal sealed partial class HibpBreachedPasswordChecker(HttpClient http, IOptions<BreachCheckOptions> options, ILogger<HibpBreachedPasswordChecker> logger)
    : IBreachedPasswordChecker
{
    public async Task<bool> IsBreachedAsync(string password, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (!settings.Enabled)
        {
            return false;
        }

        var (prefix, suffix) = Sha1Split(password);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"range/{prefix}", UriKind.Relative));
            request.Headers.Add("Add-Padding", "true");
            using var response = await http.SendAsync(request, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
            return body.Split('\n').Select(line => line.Trim()).Any(line =>
                line.StartsWith(suffix, StringComparison.OrdinalIgnoreCase)
                && int.TryParse(line.AsSpan(suffix.Length + 1), out var count)
                && count > 0);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(ex.GetType().Name, settings.FailOpen);
            if (settings.FailOpen)
            {
                return false;
            }

            throw;
        }
    }

    [SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "Protokół HIBP Pwned Passwords wymaga SHA-1 (k-anonymity); nie służy do ochrony hasła.")]
    private static (string Prefix, string Suffix) Sha1Split(string password)
    {
        var hex = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        return (hex[..5], hex[5..]);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Usługa sprawdzania wycieków haseł niedostępna ({Reason}); fail-open={FailOpen}.")]
    private partial void LogUnavailable(string reason, bool failOpen);
}
