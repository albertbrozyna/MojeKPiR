using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Api.Zalaczniki;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Ksef;

namespace MojeKpir.Api.Ksef;

/// <summary>Opis formularza wyłącznie dla dokumentacji OpenAPI (pola tekstowe muszą poprzedzać plik — odczyt strumieniowy).</summary>
public sealed record PrzeslijFaktureKsefFormularz(string? NumerKsef, IFormFile Plik);

public sealed class CheckInvoiceForKsefEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/ksef", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new SprawdzFaktureKsef(id), ct)).ToHttpResult())
            .RequirePermission("faktury.odczyt");
}

public sealed class DownloadInvoiceXmlEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("faktury/{id:guid}/ksef/xml", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzXmlFaktury(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                return Results.File(wynik.Value.Tresc, "application/xml", wynik.Value.NazwaPliku, enableRangeProcessing: false);
            })
            .RequirePermission("faktury.odczyt");
}

public sealed class ReadKsefPurchaseFileEndpoint : IEndpoint
{
    /// <summary>Zabezpieczenie Kestrela; limit pliku (3 MB z załącznikiem) pochodzi z reguły <c>ksef.fa</c>.</summary>
    private const long MaksymalneZadanie = 8L * 1024 * 1024;

    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zakupy/ksef/odczyt", (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                MultipartUpload.WithFileAsync(request, async (pola, _, plik) =>
                    (await dispatcher.Send(new OdczytajZakupKsef(plik, pola.GetValueOrDefault("numerKsef")), ct)).ToHttpResult(), ct))
            .Accepts<PrzeslijFaktureKsefFormularz>("multipart/form-data")
            .Produces<ZakupZKsefDto>()
            .WithMetadata(new RequestSizeLimitAttribute(MaksymalneZadanie))
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("zakupy.edycja");
}
