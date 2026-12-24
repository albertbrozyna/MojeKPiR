using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Ksef;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Ksef;

public sealed record WyslijOczekujaceKsefBody(DateOnly Od, DateOnly Do);

internal static class KsefPliki
{
    public static IResult Plik(HttpContext http, byte[] tresc, string typ, string nazwa)
    {
        http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        return Results.File(tresc, typ, nazwa, enableRangeProcessing: false);
    }

    public static IResult Xml(HttpContext http, Result<PlikKsefDto> wynik) =>
        wynik.IsFailure ? wynik.ToHttpResult() : Plik(http, wynik.Value.Tresc, "application/xml", wynik.Value.NazwaPliku);
}

// ---------- Połączenie ----------

public sealed class GetKsefConnectionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/polaczenie", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzPolaczenieKsef(), ct)).ToHttpResult())
            .Produces<PolaczenieKsefDto>().RequirePermission("ksef.odczyt");
}

public sealed class ConfigureKsefConnectionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("ksef/polaczenie", async (PolaczenieKsefDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SkonfigurujPolaczenieKsef(body), ct)).ToHttpResult())
            .Produces<PolaczenieKsefDto>().WithMetadata(new RequestSizeLimitAttribute(256 * 1024)).RequirePermission("ksef.konfiguracja");
}

public sealed class DeleteKsefConnectionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("ksef/polaczenie", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunPolaczenieKsef(), ct)).ToHttpResult())
            .RequirePermission("ksef.konfiguracja");
}

public sealed class TestKsefConnectionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/polaczenie/test", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new TestujPolaczenieKsef(), ct)).ToHttpResult())
            .Produces<PolaczenieKsefDto>().RequireRateLimiting(IdentityApiExtensions.HeavyPolicy).RequirePermission("ksef.konfiguracja");
}

public sealed class GetKsefMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/metadane", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneKsef(), ct)).ToHttpResult())
            .Produces<KsefMetadaneDto>().RequirePermission("ksef.odczyt");
}

// ---------- Wysyłki ----------

public sealed class SendInvoiceToKsefEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/ksef/wyslij", async (Guid id, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WyslijDoKsef(id) { IdempotencyKey = key }, ct)).ToHttpResult())
            .Produces<WysylkaKsefDto>().RequirePermission("ksef.wysylka");
}

public sealed class SendPendingInvoicesToKsefEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/wyslij-oczekujace", async (
                WyslijOczekujaceKsefBody body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WyslijOczekujaceDoKsef(body.Od, body.Do) { IdempotencyKey = key }, ct)).ToHttpResult())
            .Produces<WynikWysylkiZbiorczejKsefDto>().RequireRateLimiting(IdentityApiExtensions.HeavyPolicy).RequirePermission("ksef.wysylka");
}

public sealed class ListKsefSubmissionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/wysylki", async (string? status, Guid? fakturaId, int? limit, string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajWysylekKsef(status, fakturaId, limit, cursor), ct)).ToHttpResult())
            .RequirePermission("ksef.odczyt");
}

public sealed class GetKsefSubmissionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/wysylki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzWysylkeKsef(id), ct)).ToHttpResult())
            .Produces<WysylkaKsefDto>().RequirePermission("ksef.odczyt");
}

public sealed class RetryKsefSubmissionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("ksef/wysylki/{id:guid}/ponow", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PonowWysylkeKsef(id), ct)).ToHttpResult())
            .Produces<WysylkaKsefDto>().RequirePermission("ksef.wysylka");
}

public sealed class DownloadKsefSubmissionXmlEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/wysylki/{id:guid}/xml", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                KsefPliki.Xml(http, await dispatcher.Send(new PobierzPlikWysylkiKsef(id, RodzajPlikuKsef.Faktura), ct)))
            .RequirePermission("ksef.odczyt");
}

public sealed class DownloadKsefUpoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/wysylki/{id:guid}/upo", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                KsefPliki.Xml(http, await dispatcher.Send(new PobierzPlikWysylkiKsef(id, RodzajPlikuKsef.Upo), ct)))
            .RequirePermission("ksef.odczyt");
}

public sealed class ListKsefSessionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("ksef/sesje", async (int? limit, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaSesjiKsef(limit), ct)).ToHttpResult())
            .Produces<IReadOnlyList<SesjaKsefDto>>().RequirePermission("ksef.odczyt");
}

public sealed class KsefInvoicePdfEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/wizualizacja-ksef", async (Guid id, string? jezyk, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new WizualizacjaKsef(id, jezyk), ct);
                return wynik.IsFailure ? wynik.ToHttpResult() : KsefPliki.Plik(http, wynik.Value.Tresc, "application/pdf", wynik.Value.NazwaPliku);
            })
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy).RequirePermission("faktury.odczyt");
}
