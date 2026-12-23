using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Vat.Ue;

namespace MojeKpir.Api.Vat;

public sealed class ListEuSummariesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/ue", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new InformacjeVatUeRoku(rok), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetEuSummariesListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/ue/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyVatUe(), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetEuSummaryFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/ue/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneFormularzaVatUe(), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class GetEuSummaryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/ue/{miesiac}", async (string miesiac, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzInformacjeVatUe(miesiac), ct)).ToHttpResult())
            .RequirePermission("vat.odczyt");
}

public sealed class ApproveEuSummaryEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("vat/ue/{miesiac}/zatwierdz", async (
                string miesiac, ZatwierdzenieVatUeDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzInformacjeVatUe(miesiac, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("vat.zatwierdz");
}

public sealed class DownloadEuSummaryFileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("vat/ue/{miesiac}/plik", async (string miesiac, int? wersja, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPlikVatUe(miesiac, wersja), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                return Results.File(wynik.Value.Tresc, "application/xml", wynik.Value.Nazwa, enableRangeProcessing: false);
            })
            .RequirePermission("jpk.odczyt");
}
