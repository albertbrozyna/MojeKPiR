using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Api.Zalaczniki;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.RaportZgodnosci;

namespace MojeKpir.Api.RaportZgodnosci;

public sealed record ZlecRaportZgodnosciRequest(DateOnly Od, DateOnly Do, IReadOnlyList<string>? Sekcje);

/// <summary>Opis formularza weryfikacji wyłącznie dla dokumentacji OpenAPI.</summary>
public sealed record WeryfikujPakietFormularz(IFormFile Plik);

public sealed class ZlecRaportZgodnosciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("raport-zgodnosci", async (ZlecRaportZgodnosciRequest body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new ZlecRaportZgodnosci(body.Od, body.Do, body.Sekcje) { IdempotencyKey = key }, ct);
                return wynik.IsSuccess ? Results.Accepted($"/api/v1/raport-zgodnosci/{wynik.Value.Id}", wynik.Value) : wynik.ToHttpResult();
            })
            .Produces<RaportZgodnosciOdpowiedz>(StatusCodes.Status202Accepted)
            .RequirePermission("raport-zgodnosci.generuj");
}

public sealed class SekcjeRaportuZgodnosciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raport-zgodnosci/sekcje", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new SekcjeRaportuZgodnosci(), ct)).ToHttpResult())
            .RequirePermission("raport-zgodnosci.przegladaj");
}

public sealed class ListaRaportowZgodnosciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raport-zgodnosci", async (int? limit, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaRaportowZgodnosci(limit), ct)).ToHttpResult())
            .RequirePermission("raport-zgodnosci.przegladaj");
}

public sealed class PobierzRaportZgodnosciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raport-zgodnosci/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzRaportZgodnosci(id), ct)).ToHttpResult())
            .RequirePermission("raport-zgodnosci.przegladaj");
}

public sealed class PobierzPlikRaportuZgodnosciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raport-zgodnosci/{id:guid}/plik", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPlikRaportuZgodnosci(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var plik = wynik.Value;
                http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
                http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
                http.Response.Headers["X-Content-SHA256"] = plik.Sha256;
                return Results.File(plik.Tresc, "application/zip", plik.Nazwa, enableRangeProcessing: false);
            })
            .RequirePermission("raport-zgodnosci.generuj");
}

public sealed class WeryfikujRaportZgodnosciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("raport-zgodnosci/{id:guid}/weryfikacja", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new WeryfikujRaportZgodnosci(id), ct)).ToHttpResult())
            .RequirePermission("raport-zgodnosci.przegladaj");
}

public sealed class WeryfikujPlikRaportuZgodnosciEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        var limit = app.ServiceProvider.GetRequiredService<IOptions<RaportZgodnosciOptions>>().Value.MaksRozmiarBajtow;
        app.MapPost("raport-zgodnosci/weryfikacja", (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                MultipartUpload.WithFileAsync(request, async (_, _, plik) =>
                {
                    byte[]? bajty = null;
                    if (plik is not null)
                    {
                        using var bufor = new MemoryStream();
                        var porcja = new byte[81920];
                        int przeczytano;
                        while ((przeczytano = await plik.ReadAsync(porcja, ct)) > 0)
                        {
                            if (bufor.Length + przeczytano > limit)
                            {
                                return Results.Problem(
                                    statusCode: StatusCodes.Status413PayloadTooLarge, title: "Plik pakietu jest zbyt duży.",
                                    extensions: new Dictionary<string, object?> { ["code"] = "raport_zgodnosci.za_duzy" });
                            }

                            bufor.Write(porcja, 0, przeczytano);
                        }

                        bajty = bufor.ToArray();
                    }

                    return (await dispatcher.Send(new WeryfikujPlikRaportuZgodnosci(bajty), ct)).ToHttpResult();
                }, ct))
            .Accepts<WeryfikujPakietFormularz>("multipart/form-data")
            .Produces<WeryfikacjaRaportuZgodnosciOdpowiedz>()
            .WithMetadata(new RequestSizeLimitAttribute(limit + (1024 * 1024)))
            .RequirePermission("raport-zgodnosci.przegladaj");
    }
}
