using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Wymiana;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Api.Wymiana;

/// <summary>Opis formularza importu wyłącznie dla dokumentacji OpenAPI (pola tekstowe muszą poprzedzać plik — odczyt strumieniowy).</summary>
public sealed record PrzeslijPlikWymianyFormularz(
    string Encja, string? Format, Guid? ProfilId, string? Tryb, bool? PominBledne, string? Opcje, string? Mapowanie, IFormFile Plik);

internal static class WymianaHttp
{
    private const int MaxFieldBytes = 64 * 1024;
    private const int MaxFields = 10;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static long BodyLimit(IEndpointRouteBuilder app) => app.ServiceProvider.GetRequiredService<IOptions<WymianaOptions>>().Value.MaksRozmiarBajtow + (1024 * 1024);

    public static IResult Odrzucenie(Error error) => error.Code == "wymiana.za_duzy"
        ? Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: error.Message, extensions: new Dictionary<string, object?> { ["code"] = error.Code })
        : error.ToProblem();

    /// <summary>
    /// Czyta formularz multipart strumieniowo: pola tekstowe (do 64 KiB, maks. 10) muszą poprzedzać plik; plik jest buforowany z limitem rozmiaru i SHA-256.
    /// Nic nie trafia na dysk; nazwa pliku jest tylko etykietą (przycięta do nazwy bez ścieżki).
    /// </summary>
    public static async Task<IResult> WithUploadAsync(HttpRequest request, IOptions<WymianaOptions> options, Func<ZadanieImportu, Task<IResult>> onReady, CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var media) || !media.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return Problem("wymiana.multipart", "Oczekiwano multipart/form-data z polem „plik”.");
        }

        var boundary = HeaderUtilities.RemoveQuotes(media.Boundary).Value;
        if (string.IsNullOrEmpty(boundary) || boundary.Length > 200)
        {
            return Problem("wymiana.multipart", "Niepoprawny nagłówek multipart.");
        }

        var reader = new MultipartReader(boundary, request.Body) { HeadersCountLimit = 16, HeadersLengthLimit = 16 * 1024 };
        while (await reader.ReadNextSectionAsync(cancellationToken).ConfigureAwait(false) is { } section)
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) || !disposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (disposition.FileName.HasValue || disposition.FileNameStar.HasValue)
            {
                var name = (disposition.FileNameStar.HasValue ? disposition.FileNameStar.Value : disposition.FileName.Value)?.Trim('"');
                var plik = await PlikWymiany.CzytajAsync(section.Body, name, options.Value.MaksRozmiarBajtow, cancellationToken).ConfigureAwait(false);
                if (plik.IsFailure)
                {
                    return Odrzucenie(plik.Error);
                }

                var zadanie = Zadanie(fields, plik.Value);
                return zadanie.IsFailure ? zadanie.Error.ToProblem() : await onReady(zadanie.Value).ConfigureAwait(false);
            }

            if (fields.Count >= MaxFields)
            {
                return Problem("wymiana.multipart", "Zbyt wiele pól formularza.");
            }

            using var buffer = new MemoryStream();
            var chunk = new byte[1024];
            int n;
            while ((n = await section.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + n > MaxFieldBytes)
                {
                    return Problem("wymiana.multipart", "Pole formularza jest zbyt długie.");
                }

                buffer.Write(chunk, 0, n);
            }

            fields[HeaderUtilities.RemoveQuotes(disposition.Name).Value ?? string.Empty] = System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        }

        return Odrzucenie(WymianaPlikBrak);
    }

    private static readonly Error WymianaPlikBrak = Error.Validation("wymiana.brak_pliku", "Brak pliku w żądaniu (pole „plik” musi być ostatnie).");

    private static IResult Problem(string code, string title) =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: title, extensions: new Dictionary<string, object?> { ["code"] = code });

    private static Result<ZadanieImportu> Zadanie(Dictionary<string, string> pola, PlikWymiany plik)
    {
        string? Get(string key) => pola.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v.Trim() : null;
        Guid? profil = Get("profilId") is { } p && Guid.TryParse(p, CultureInfo.InvariantCulture, out var g) ? g : null;
        if (Get("profilId") is not null && profil is null)
        {
            return Error.Validation("wymiana.profil_id", "profilId musi być identyfikatorem GUID.");
        }

        OpcjeFormatu? opcje = null;
        IReadOnlyDictionary<string, string>? mapowanie = null;
        try
        {
            if (Get("opcje") is { } o)
            {
                opcje = JsonSerializer.Deserialize<OpcjeFormatu>(o, Json);
            }

            if (Get("mapowanie") is { } m)
            {
                mapowanie = JsonSerializer.Deserialize<Dictionary<string, string>>(m, Json);
            }
        }
        catch (JsonException)
        {
            return Error.Validation("wymiana.json_pola", "Pola „opcje” i „mapowanie” muszą być poprawnym JSON (obiekt opcji; obiekt kolumna → pole).");
        }

        var pomin = Get("pominBledne") is { } pb && bool.TryParse(pb, out var b) && b;
        return new ZadanieImportu(Get("encja") ?? string.Empty, Get("format"), plik, profil, opcje, mapowanie, Get("tryb"), pomin);
    }

    public static IResult Plik(HttpContext http, PlikEksportuDto plik)
    {
        http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        return Results.File(plik.Tresc, plik.TypTresci, plik.Nazwa);
    }
}

public sealed class WymianaCatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/katalog", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new KatalogWymiany(), ct)).ToHttpResult())
            .RequirePermission("wymiana.odczyt");
}

public sealed class ListExchangeProfilesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/profile", async (string? encja, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaProfiliWymiany(encja), ct)).ToHttpResult())
            .RequirePermission("wymiana.odczyt");
}

public sealed class GetExchangeProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/profile/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzProfilWymiany(id), ct)).ToHttpResult())
            .RequirePermission("wymiana.odczyt");
}

public sealed class CreateExchangeProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wymiana/profile", async (ProfilWymianyDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzProfilWymiany(body), ct)).ToCreatedResult(p => $"/api/v1/wymiana/profile/{p.Id}"))
            .RequirePermission("wymiana.import");
}

public sealed class UpdateExchangeProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("wymiana/profile/{id:guid}", async (Guid id, ProfilWymianyDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienProfilWymiany(id, body), ct)).ToHttpResult())
            .RequirePermission("wymiana.import");
}

public sealed class DeleteExchangeProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("wymiana/profile/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunProfilWymiany(id), ct)).ToHttpResult())
            .RequirePermission("wymiana.import");
}

public sealed class DetectExchangeFileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wymiana/import/rozpoznaj", (HttpRequest request, IOptions<WymianaOptions> options, IDispatcher dispatcher, CancellationToken ct) =>
                WymianaHttp.WithUploadAsync(request, options, async z =>
                {
                    var wynik = await dispatcher.Send(new RozpoznajPlikWymiany(z.Encja, z.Format, z.Plik, z.ProfilId, z.Opcje), ct);
                    return wynik.IsSuccess ? Results.Ok(wynik.Value) : WymianaHttp.Odrzucenie(wynik.Error);
                }, ct))
            .Accepts<PrzeslijPlikWymianyFormularz>("multipart/form-data")
            .Produces<RozpoznanyPlikDto>()
            .WithMetadata(new RequestSizeLimitAttribute(WymianaHttp.BodyLimit(app)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("wymiana.import");
}

public sealed class PreviewExchangeImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wymiana/import/podglad", (HttpRequest request, IOptions<WymianaOptions> options, IDispatcher dispatcher, CancellationToken ct) =>
                WymianaHttp.WithUploadAsync(request, options, async z =>
                {
                    var wynik = await dispatcher.Send(new PodgladImportuWymiany(z), ct);
                    return wynik.IsSuccess ? Results.Ok(wynik.Value) : WymianaHttp.Odrzucenie(wynik.Error);
                }, ct))
            .Accepts<PrzeslijPlikWymianyFormularz>("multipart/form-data")
            .Produces<RaportImportuDto>()
            .WithMetadata(new RequestSizeLimitAttribute(WymianaHttp.BodyLimit(app)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("wymiana.import");
}

public sealed class CommitExchangeImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wymiana/import", (HttpRequest request, [FromHeader(Name = "Idempotency-Key")] string? key, IOptions<WymianaOptions> options, IDispatcher dispatcher, CancellationToken ct) =>
                WymianaHttp.WithUploadAsync(request, options, async z =>
                {
                    var wynik = await dispatcher.Send(new ZatwierdzImportWymiany(z) { IdempotencyKey = key }, ct);
                    if (wynik.IsFailure)
                    {
                        return WymianaHttp.Odrzucenie(wynik.Error);
                    }

                    return wynik.Value.Powtorzony ? Results.Ok(wynik.Value) : Results.Created($"/api/v1/wymiana/importy/{wynik.Value.Import.Id}", wynik.Value);
                }, ct))
            .Accepts<PrzeslijPlikWymianyFormularz>("multipart/form-data")
            .Produces<ZatwierdzonyImportWymianyDto>(StatusCodes.Status201Created)
            .Produces<ZatwierdzonyImportWymianyDto>()
            .WithMetadata(new RequestSizeLimitAttribute(WymianaHttp.BodyLimit(app)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("wymiana.import");
}

public sealed class ListExchangeImportsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/importy", async (int? limit, string? kursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaImportowWymiany(limit, kursor), ct)).ToHttpResult())
            .RequirePermission("wymiana.odczyt");
}

public sealed class GetExchangeImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/importy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzImportWymiany(id), ct)).ToHttpResult())
            .RequirePermission("wymiana.odczyt");
}

public sealed class ExportExchangeEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wymiana/eksport", async (KryteriaEksportu body, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new EksportujWymiane(body), ct);
                return wynik.IsFailure ? wynik.ToHttpResult() : WymianaHttp.Plik(http, wynik.Value);
            })
            .Produces<byte[]>(StatusCodes.Status200OK, "application/octet-stream")
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("wymiana.eksport");
}

public sealed class CreateExportJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wymiana/eksport/zadania", async (KryteriaEksportu body, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new ZlecEksportWymiany(body), ct);
                return wynik.IsFailure ? wynik.ToHttpResult() : Results.Accepted($"/api/v1/wymiana/eksport/zadania/{wynik.Value.Id}", wynik.Value);
            })
            .Produces<ZadanieEksportuDto>(StatusCodes.Status202Accepted)
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("wymiana.eksport");
}

public sealed class ListExportJobsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/eksport/zadania", async (int? limit, string? kursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaZadanEksportu(limit, kursor), ct)).ToHttpResult())
            .RequirePermission("wymiana.eksport");
}

public sealed class GetExportJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/eksport/zadania/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzZadanieEksportu(id), ct)).ToHttpResult())
            .RequirePermission("wymiana.eksport");
}

public sealed class DownloadExportJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wymiana/eksport/zadania/{id:guid}/plik", async (Guid id, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPlikZadaniaEksportu(id), ct);
                return wynik.IsFailure ? wynik.ToHttpResult() : WymianaHttp.Plik(http, wynik.Value);
            })
            .Produces<byte[]>(StatusCodes.Status200OK, "application/octet-stream")
            .RequirePermission("wymiana.eksport");
}

public sealed class DeleteExportJobEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("wymiana/eksport/zadania/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunZadanieEksportu(id), ct)).ToHttpResult())
            .RequirePermission("wymiana.eksport");
}
