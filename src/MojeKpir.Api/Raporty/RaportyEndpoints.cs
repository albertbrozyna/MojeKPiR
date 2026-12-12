using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Raporty;

namespace MojeKpir.Api.Raporty;

/// <summary>Treść żądania uruchomienia/eksportu: parametry jako tekst (typowanie i walidacja po stronie serwera wg definicji raportu).</summary>
public sealed record RaportRequest(IReadOnlyDictionary<string, string?>? Parametry);

public sealed class RaportyCatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raporty", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new KatalogRaportow(), ct)).ToHttpResult())
            .RequirePermission("raporty.odczyt");
}

public sealed class WykonajRaportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("raporty/{kod}/wykonaj", async (string kod, RaportRequest? body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                return (await dispatcher.Send(new WykonajRaport(kod, body?.Parametry), ct)).ToHttpResult();
            })
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("raporty.odczyt");
}

public sealed class EksportujRaportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("raporty/{kod}/eksport", async (string kod, string? format, RaportRequest? body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new EksportujRaport(kod, format ?? string.Empty, body?.Parametry), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                return Results.File(wynik.Value.Tresc, wynik.Value.TypTresci, wynik.Value.Nazwa);
            })
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("raporty.eksport");
}
