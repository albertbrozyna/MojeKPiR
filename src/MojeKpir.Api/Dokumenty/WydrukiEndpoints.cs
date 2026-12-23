using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Dokumenty;

internal static class PdfOdpowiedz
{
    public static IResult Plik(Result<PlikPdfDto> wynik, HttpContext http)
    {
        if (wynik.IsFailure)
        {
            return wynik.ToHttpResult();
        }

        http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        return Results.File(wynik.Value.Tresc, "application/pdf", wynik.Value.NazwaPliku, enableRangeProcessing: false);
    }
}

public sealed class DownloadInvoicePdfEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/pdf", async (Guid id, string? jezyk, bool? duplikat, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                PdfOdpowiedz.Plik(await dispatcher.Send(new PobierzPdfFaktury(id, jezyk, duplikat ?? false), ct), http))
            .RequirePermission("faktury.odczyt");
}

public sealed class GetInvoiceEmailProposalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/wysylki/propozycja", async (Guid id, string? jezyk, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PropozycjaWysylki(id, jezyk), ct)).ToHttpResult())
            .RequirePermission("faktury.wysylka");
}

public sealed class SendInvoiceEmailEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("faktury/{id:guid}/wyslij-email", async (
                Guid id, WysylkaFakturyDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WyslijFakture(id, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("faktury.wysylka")
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy);
}

public sealed class GetInvoiceEmailsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/wysylki", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new WysylkiFaktury(id), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class GetInvoiceEmailFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/wysylka/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneWysylkiFaktury(), ct)).ToHttpResult())
            .RequirePermission("faktury.wysylka");
}

public sealed class GetPrintSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/wydruki", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzUstawieniaWydrukow(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class SavePrintSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("firma/wydruki", async (UstawieniaWydrukowDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszUstawieniaWydrukow(body), ct)).ToHttpResult())
            .RequirePermission("firma.edycja");
}

public sealed class GetPrintSettingsVersionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/wydruki/wersje", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new WersjeUstawienWydrukow(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class RestorePrintSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firma/wydruki/wersje/{wersja:int}/przywroc", async (int wersja, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocUstawieniaWydrukow(wersja), ct)).ToHttpResult())
            .RequirePermission("firma.edycja");
}

public sealed class GetPrintSettingsFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/wydruki/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneUstawienWydrukow(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class PreviewPrintSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firma/wydruki/podglad", async (UstawieniaWydrukowDane body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
                PdfOdpowiedz.Plik(await dispatcher.Send(new PodgladWydruku(body), ct), http))
            .RequirePermission("firma.odczyt")
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy);
}
