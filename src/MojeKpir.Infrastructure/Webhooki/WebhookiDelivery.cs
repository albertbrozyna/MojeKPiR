using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Akcje;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Webhooki;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Webhooki;
using MojeKpir.Infrastructure.Akcje;
using MojeKpir.Infrastructure.Messaging;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Webhooki;

/// <summary>Katalog subskrybowalnych zdarzeń: kontrakty z rejestru, które niosą <c>TenantId</c> i nie są wewnętrzne (<see cref="ReguliWebhookow.WylaczonePrefiksy"/>).</summary>
internal sealed class WebhookEventCatalog : IWebhookEventCatalog
{
    private readonly IReadOnlyList<string> _types;
    private readonly HashSet<string> _set;

    public WebhookEventCatalog(EventContractRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        _types = [.. registry.Names.Where(n => !ReguliWebhookow.WylaczonePrefiksy.Any(p => n.StartsWith(p, StringComparison.Ordinal)) && WebhookTenantIdReader.Has(registry.TypeOf(n)))];
        _set = [.. _types];
    }

    public IReadOnlyList<string> Types => _types;

    public bool IsSubscribable(string type) => _set.Contains(type);
}

internal static class WebhookTenantIdReader
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, System.Reflection.PropertyInfo?> Cache = new();

    public static bool Has(Type eventType) => Find(eventType) is not null;

    public static Guid? Read(IDomainEvent domainEvent) => Find(domainEvent.GetType())?.GetValue(domainEvent) as Guid?;

    private static System.Reflection.PropertyInfo? Find(Type type) =>
        Cache.GetOrAdd(type, t => t.GetProperty("TenantId") is { } p && p.PropertyType == typeof(Guid) ? p : null);
}

/// <summary>Koperta JSON wysyłana odbiorcy: <c>{ id, type, tenantId, occurredAt, data }</c>; <c>id</c> = identyfikator dostawy (stały przy ponowieniach — klucz deduplikacji odbiorcy).</summary>
internal sealed class WebhookEnvelopeFactory : IWebhookEnvelopeFactory
{
    public static string Build(Guid deliveryId, string type, Guid tenantId, DateTimeOffset occurredAt, JsonNode? data) =>
        new JsonObject
        {
            ["id"] = deliveryId,
            ["type"] = type,
            ["tenantId"] = tenantId,
            ["occurredAt"] = occurredAt.ToString("O", CultureInfo.InvariantCulture),
            ["data"] = data,
        }.ToJsonString();

    public string BuildPing(Guid deliveryId, Guid tenantId, Guid subscriptionId, DateTimeOffset now) =>
        Build(deliveryId, ReguliWebhookow.TypPing, tenantId, now, new JsonObject { ["subscriptionId"] = subscriptionId, ["message"] = "ping" });
}

/// <summary>
/// Wysyłka przez wspólny, chroniony przed SSRF transport (<see cref="IWebhookTransport"/>, ADR-047) z podpisem HMAC-SHA256 i znacznikiem czasu.
/// Klasyfikacja: 2xx = sukces; 408/429/5xx i błędy sieci = przejściowy; adres niepubliczny i pozostałe kody = trwały.
/// </summary>
internal sealed class WebhookSender(IWebhookTransport transport, IOptions<WebhookOptions> options, TimeProvider time) : IWebhookSender
{
    public async Task<WynikProbyWebhooka> SendAsync(WebhookSendRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var timestamp = time.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var headers = new Dictionary<string, string>
        {
            ["X-MojeKpir-Delivery"] = request.DeliveryId.ToString(),
            ["X-MojeKpir-Event"] = request.EventType,
            ["X-MojeKpir-Timestamp"] = timestamp,
            ["X-MojeKpir-Signature"] = WebhookSignature.Prefix + WebhookActionHandler.Sign(request.Secret, timestamp, request.Body),
        };

        try
        {
            var odpowiedz = await transport.SendAsync(
                request.Url, request.Body, headers, TimeSpan.FromSeconds(Math.Clamp(options.Value.TimeoutSekundy, 1, 60)), cancellationToken).ConfigureAwait(false);
            var s = odpowiedz.StatusCode;
            var rodzaj = s is >= 200 and < 300 ? RodzajWynikuWebhooka.Sukces : s is 408 or 429 or >= 500 ? RodzajWynikuWebhooka.Przejsciowy : RodzajWynikuWebhooka.Trwaly;
            return new WynikProbyWebhooka(rodzaj, s, odpowiedz.Excerpt);
        }
        catch (Exception ex) when (ex is WebhookBlockedException || ex.InnerException is WebhookBlockedException)
        {
            return new WynikProbyWebhooka(RodzajWynikuWebhooka.Trwaly, null, "akcje.webhook_adres_niepubliczny");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new WynikProbyWebhooka(RodzajWynikuWebhooka.Przejsciowy, null, "timeout");
        }
#pragma warning disable CA1031 // każdy inny błąd sieci/TLS jest przejściowy; do dziennika trafia tylko nazwa typu (bez komunikatu)
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return new WynikProbyWebhooka(RodzajWynikuWebhooka.Przejsciowy, null, "blad_sieci:" + ex.GetType().Name);
        }
    }
}

/// <summary>
/// Fan-out: dla każdego zdarzenia z outboxa tworzy dostawę dla aktywnych subskrypcji tenanta zdarzenia (<c>TenantId</c> z ładunku). Dostawa sama raisuje
/// <see cref="DostawaWebhookaZaplanowana"/> (kolejna wiadomość outboxa) — dzięki temu ponowienia i dead-letter robi ten sam mechanizm co dla pozostałych zdarzeń.
/// Zdarzenia wewnętrzne i spoza katalogu są pomijane bez kosztu zapytania.
/// </summary>
internal sealed partial class WebhookFanOutHandler<TEvent>(
    IWebhookEventCatalog katalog, EventContractRegistry registry, EventSerializer serializer, ITenantContext tenant, ISubskrypcjaWebhookaRepository subskrypcje,
    IDostawaWebhookaRepository dostawy, IIdGenerator ids, TimeProvider time, IOptions<WebhookiOptions> options, ILogger<WebhookFanOutHandler<TEvent>> logger)
    : IEventHandler<TEvent>
    where TEvent : IDomainEvent
{
    public async Task Handle(TEvent domainEvent, CancellationToken cancellationToken)
    {
        var typ = registry.NameOf(typeof(TEvent));
        if (!katalog.IsSubscribable(typ) || WebhookTenantIdReader.Read(domainEvent) is not { } tenantGuid)
        {
            return;
        }

        var tenantId = new TenantId(tenantGuid);
        await tenant.SwitchAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var aktywne = (await subskrypcje.ListAsync(cancellationToken).ConfigureAwait(false)).Where(s => s.Obejmuje(typ)).ToList();
        if (aktywne.Count == 0)
        {
            return;
        }

        var otwarte = await dostawy.CountOpenAsync(cancellationToken).ConfigureAwait(false);
        var teraz = time.GetUtcNow();
        var dane = JsonNode.Parse(serializer.Serialize(domainEvent).Payload);
        foreach (var s in aktywne)
        {
            if (otwarte >= options.Value.MaksOczekujacych)
            {
                LogLimit(options.Value.MaksOczekujacych, tenantGuid, typ);
                return;
            }

            var id = new DostawaWebhookaId(ids.NewId());
            var ladunek = WebhookEnvelopeFactory.Build(id.Value, typ, tenantGuid, teraz, dane?.DeepClone());
            var dostawa = DostawaWebhooka.Zaplanuj(id, tenantId, s.Id, typ, ladunek, false, teraz);
            if (dostawa.IsFailure)
            {
                LogPominieto(typ, dostawa.Error.Code);
                continue;
            }

            dostawy.Add(dostawa.Value);
            otwarte++;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Przekroczono limit oczekujących dostaw webhooków ({Limit}) dla tenanta {Tenant}; pominięto {Typ}.")]
    private partial void LogLimit(int limit, Guid tenant, string typ);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pominięto dostawę webhooka {Typ}: {Kod}")]
    private partial void LogPominieto(string typ, string kod);
}

/// <summary>Błąd przejściowy dostawy — wyjątek przekazuje ponowienie outboxowi (backoff wykładniczy z jitterem).</summary>
internal sealed class WebhookDeliveryRetryException(string message) : Exception(message);

/// <summary>
/// Pojedyncza próba dostawy. Wynik trwały lub wyczerpanie prób zapisuje się w transakcji outboxa; błąd przejściowy zapisuje próbę w niezależnej transakcji
/// (transakcja outboxa jest wycofywana wyjątkiem), po czym wyjątek zleca ponowienie z backoffem. Własny limit (<see cref="WebhookiOptions.MaksProb"/>)
/// kończy się statusem <c>Martwa</c> (dead-letter widoczny w API tenanta) zamiast dead-lettera outboxa.
/// </summary>
internal sealed class DostawaWebhookaHandler(
    ITenantContext tenant, IDostawaWebhookaRepository dostawy, ISubskrypcjaWebhookaRepository subskrypcje, IFieldEncryptor encryptor, IWebhookSender sender,
    IOptions<WebhookOptions> hosty, IOptions<WebhookiOptions> options, TimeProvider time, IServiceScopeFactory scopes)
    : IEventHandler<DostawaWebhookaZaplanowana>
{
    public async Task Handle(DostawaWebhookaZaplanowana domainEvent, CancellationToken cancellationToken)
    {
        var tenantId = new TenantId(domainEvent.TenantId);
        await tenant.SwitchAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (await dostawy.GetAsync(new DostawaWebhookaId(domainEvent.DostawaId), cancellationToken).ConfigureAwait(false) is not { } d
            || d.Status is not (StatusDostawyWebhooka.Oczekuje or StatusDostawyWebhooka.Ponawianie))
        {
            return;
        }

        var teraz = time.GetUtcNow();
        var s = await subskrypcje.GetAsync(d.SubskrypcjaId, cancellationToken).ConfigureAwait(false);
        if (s is null || !s.Aktywna)
        {
            d.OznaczNiepowodzenie("webhooki.subskrypcja_nieaktywna", teraz);
            return;
        }

        var uri = WebhookUrlPolicy.Waliduj(s.Url, hosty.Value.DozwoloneHosty);
        if (uri.IsFailure)
        {
            d.OznaczNiepowodzenie(uri.Error.Code, teraz);
            return;
        }

        var sekret = await encryptor.DecryptAsync(s.SekretZaszyfrowany, new EncryptionContext(tenantId, WebhookiPurpose.Sekret, s.Id.Value.ToString()), cancellationToken).ConfigureAwait(false);
        var wynik = await sender.SendAsync(new WebhookSendRequest(uri.Value, d.Ladunek, d.Id.Value, d.TypZdarzenia, sekret), cancellationToken).ConfigureAwait(false);
        var maks = options.Value.MaksProb;
        if (wynik.Rodzaj == RodzajWynikuWebhooka.Przejsciowy && d.Proby + 1 < maks)
        {
            await ZapiszNiezaleznieAsync(tenantId, d.Id, wynik, maks, cancellationToken).ConfigureAwait(false);
            throw new WebhookDeliveryRetryException($"Dostawa webhooka {d.Id.Value}: błąd przejściowy ({wynik.KodHttp?.ToString(CultureInfo.InvariantCulture) ?? wynik.Odpowiedz}).");
        }

        d.ZapiszProbe(wynik, maks, teraz);
    }

    private async Task ZapiszNiezaleznieAsync(TenantId tenantId, DostawaWebhookaId id, WynikProbyWebhooka wynik, int maks, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenantId, null);
        var db = sp.GetRequiredService<AppDbContext>();
        if (await db.Set<DostawaWebhooka>().FirstOrDefaultAsync(x => x.Id == id, cancellationToken).ConfigureAwait(false) is { } d)
        {
            d.ZapiszProbe(wynik, maks, time.GetUtcNow());
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
