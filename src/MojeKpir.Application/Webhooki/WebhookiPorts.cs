using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Webhooki;

namespace MojeKpir.Application.Webhooki;

/// <summary>Opcje webhooków wychodzących (<c>Webhooki</c>); dozwolone hosty i timeout są wspólne z akcjami własnymi (<c>Akcje:Webhook</c>, ADR-047).</summary>
public sealed class WebhookiOptions
{
    public const string Section = "Webhooki";

    /// <summary>Limit subskrypcji na firmę.</summary>
    public int MaksSubskrypcji { get; set; } = 20;

    /// <summary>Liczba prób dostawy (łącznie z pierwszą) przed dead-letterem; musi być nie większa niż <c>Outbox:MaxAttempts</c>.</summary>
    public int MaksProb { get; set; } = 6;

    /// <summary>Limit dostaw oczekujących/ponawianych na firmę; po przekroczeniu nowe zdarzenia nie są planowane (ochrona przed zalaniem).</summary>
    public int MaksOczekujacych { get; set; } = 1000;

    /// <summary>Limit test-pingów na firmę w ciągu minuty.</summary>
    public int MaksPingowNaMinute { get; set; } = 5;

    /// <summary>Okno ochrony przed powtórzeniem (sekundy) rekomendowane odbiorcom i stosowane przez <see cref="WebhookSignature.Verify"/>.</summary>
    public int OknoPowtorzenSekundy { get; set; } = 300;
}

/// <summary>
/// Podpis webhooka: <c>HMAC-SHA256(sekret, "{timestamp}.{body}")</c> zapisany jako <c>v1=hex</c> w nagłówku <c>X-MojeKpir-Signature</c>
/// (ten sam format co akcje własne, ADR-047). Weryfikacja odbiorcy sprawdza podpis w stałym czasie i okno czasowe (anty-replay).
/// </summary>
public static class WebhookSignature
{
    public const string Prefix = "v1=";

    public static string Sign(string secret, string timestamp, string body)
    {
        ArgumentNullException.ThrowIfNull(secret);
        ArgumentNullException.ThrowIfNull(timestamp);
        ArgumentNullException.ThrowIfNull(body);
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "." + body)));
    }

    /// <summary>Weryfikuje nagłówki żądania po stronie odbiorcy; <c>false</c> przy złym podpisie, niepoprawnym znaczniku albo znaczniku poza oknem.</summary>
    public static bool Verify(string secret, string timestamp, string body, string signatureHeader, DateTimeOffset now, TimeSpan window)
    {
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
        {
            return false;
        }

        var age = now - DateTimeOffset.FromUnixTimeSeconds(seconds);
        if (age.Duration() > window || signatureHeader is null || !signatureHeader.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var expected = Encoding.ASCII.GetBytes(Sign(secret, timestamp, body));
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(signatureHeader[Prefix.Length..]));
    }
}

/// <summary>Żądanie jednej wysyłki webhooka (sekret jawny tylko w pamięci).</summary>
public sealed record WebhookSendRequest(Uri Url, string Body, Guid DeliveryId, string EventType, string Secret);

/// <summary>Port wysyłki webhooka (implementacja w Infrastructure korzysta z transportu chroniącego przed SSRF, ADR-047).</summary>
public interface IWebhookSender
{
    Task<WynikProbyWebhooka> SendAsync(WebhookSendRequest request, CancellationToken cancellationToken);
}

/// <summary>Budowa koperty JSON webhooka (serializacja JSON jest poza warstwą Application).</summary>
public interface IWebhookEnvelopeFactory
{
    string BuildPing(Guid deliveryId, Guid tenantId, Guid subscriptionId, DateTimeOffset now);
}

/// <summary>Katalog zdarzeń, które można subskrybować (kontrakty publiczne z rejestru zdarzeń, bez wewnętrznych).</summary>
public interface IWebhookEventCatalog
{
    IReadOnlyList<string> Types { get; }

    bool IsSubscribable(string type);
}

public interface ISubskrypcjaWebhookaRepository
{
    void Add(SubskrypcjaWebhooka subskrypcja);

    void Remove(SubskrypcjaWebhooka subskrypcja);

    Task<SubskrypcjaWebhooka?> GetAsync(SubskrypcjaWebhookaId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<SubskrypcjaWebhooka>> ListAsync(CancellationToken cancellationToken);
}

public interface IDostawaWebhookaRepository
{
    void Add(DostawaWebhooka dostawa);

    Task<DostawaWebhooka?> GetAsync(DostawaWebhookaId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<DostawaWebhooka>> ListAsync(
        SubskrypcjaWebhookaId subskrypcja, StatusDostawyWebhooka? status, DateTimeOffset? przed, int limit, CancellationToken cancellationToken);

    Task<int> CountOpenAsync(CancellationToken cancellationToken);

    Task<int> CountTestsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Usuwa dziennik dostaw subskrypcji (przy usunięciu subskrypcji).</summary>
    Task RemoveForSubscriptionAsync(SubskrypcjaWebhookaId subskrypcja, CancellationToken cancellationToken);
}

internal static class WebhookiSupport
{
    public const string PurposeSekret = "webhook-sekret";

    public static readonly MojeKpir.Domain.SharedKernel.Results.Error NieIstnieje =
        MojeKpir.Domain.SharedKernel.Results.Error.NotFound("webhooki.nie_istnieje", "Subskrypcja webhooka nie istnieje.");

    public static readonly MojeKpir.Domain.SharedKernel.Results.Error DostawaNieIstnieje =
        MojeKpir.Domain.SharedKernel.Results.Error.NotFound("webhooki.dostawa_nie_istnieje", "Dostawa webhooka nie istnieje.");

    public static Security.EncryptionContext Kontekst(TenantId tenant, Guid id) => new(tenant, PurposeSekret, id.ToString());
}
