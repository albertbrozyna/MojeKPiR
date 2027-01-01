using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Zalaczniki;

public sealed record RetencjaZalacznikaRequest(DateOnly? RetencjaDo);

/// <summary>Zastąpienie tagów i opisu załącznika (PUT = pełna zamiana; brak opisu czyści opis).</summary>
public sealed record TagiZalacznikaRequest(IReadOnlyList<string>? Tagi, string? Opis);

/// <summary>Opis formularza uploadu wyłącznie dla dokumentacji OpenAPI (pola tekstowe muszą poprzedzać plik — odczyt strumieniowy).</summary>
public sealed record PrzeslijZalacznikFormularz(string WlascicielTyp, Guid WlascicielId, IFormFile Plik);

/// <summary>Opis formularza nowej wersji wyłącznie dla dokumentacji OpenAPI.</summary>
public sealed record PrzeslijWersjeFormularz(IFormFile Plik);

/// <summary>
/// Strumieniowy odczyt <c>multipart/form-data</c>: pola tekstowe (przed plikiem) i pierwszy plik jako strumień prosto z żądania — treść
/// nie jest buforowana na dysku przez framework (plik jawny nie trafia do plików tymczasowych serwera).
/// </summary>
internal static class MultipartUpload
{
    private const int MaxFieldBytes = 1024;
    private const int MaxFields = 8;

    public static async Task<IResult> WithFileAsync(
        HttpRequest request, Func<IReadOnlyDictionary<string, string>, string?, Stream?, Task<IResult>> onUpload, CancellationToken cancellationToken)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var media) || !media.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase))
        {
            return await onUpload(fields, null, null).ConfigureAwait(false);
        }

        var boundary = HeaderUtilities.RemoveQuotes(media.Boundary).Value;
        if (string.IsNullOrEmpty(boundary) || boundary.Length > 200)
        {
            return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Niepoprawny nagłówek multipart.", extensions: new Dictionary<string, object?> { ["code"] = "zalaczniki.multipart" });
        }

        var reader = new MultipartReader(boundary, request.Body) { HeadersCountLimit = 16, HeadersLengthLimit = 16 * 1024 };
        while (true)
        {
            MultipartSection? section;
            try
            {
                section = await reader.ReadNextSectionAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception e) when (e is InvalidDataException || (e is IOException and not BadHttpRequestException))
            {
                // Urwane lub uszkodzone żądanie klienta, a nie błąd serwera; przekroczony limit treści (BadHttpRequestException) ma własną odpowiedź.
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Niepoprawna treść multipart.", extensions: new Dictionary<string, object?> { ["code"] = "zalaczniki.multipart" });
            }

            if (section is null)
            {
                break;
            }

            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) || !disposition.DispositionType.Equals("form-data", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (disposition.FileName.HasValue || disposition.FileNameStar.HasValue)
            {
                var name = (disposition.FileNameStar.HasValue ? disposition.FileNameStar.Value : disposition.FileName.Value)?.Trim('"');
                return await onUpload(fields, name, section.Body).ConfigureAwait(false);
            }

            if (fields.Count >= MaxFields)
            {
                return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Zbyt wiele pól formularza.", extensions: new Dictionary<string, object?> { ["code"] = "zalaczniki.multipart" });
            }

            using var buffer = new MemoryStream();
            var chunk = new byte[256];
            int n;
            while ((n = await section.Body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + n > MaxFieldBytes)
                {
                    return Results.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Pole formularza jest zbyt długie.", extensions: new Dictionary<string, object?> { ["code"] = "zalaczniki.multipart" });
                }

                buffer.Write(chunk, 0, n);
            }

            fields[HeaderUtilities.RemoveQuotes(disposition.Name).Value ?? string.Empty] = System.Text.Encoding.UTF8.GetString(buffer.ToArray());
        }

        return await onUpload(fields, null, null).ConfigureAwait(false);
    }

    /// <summary>Rozmiar treści żądania z zapasem na nagłówki multipart; limit logiczny egzekwuje potok (413), to jest zabezpieczenie Kestrela.</summary>
    public static long BodyLimit(IEndpointRouteBuilder app) =>
        app.ServiceProvider.GetRequiredService<IOptions<ZalacznikiOptions>>().Value.MaksRozmiarBajtow + (1024 * 1024);
}

internal static class ZalacznikiHttp
{
    /// <summary>Wynik uploadu: 201 + Location; błędy rozmiaru i typu mapowane na 413/415 (reszta wg ADR-010).</summary>
    public static IResult Upload(Result<ZalacznikDto> wynik) => wynik.IsSuccess
        ? Results.Created($"/api/v1/zalaczniki/{wynik.Value.Id}", wynik.Value)
        : Odrzucenie(wynik.Error);

    /// <summary>Odpowiedź z treścią: treść nigdy nie jest interpretowana przez przeglądarkę (attachment + nosniff + brak cache); strumień weryfikuje SHA-256.</summary>
    public static IResult Tresc(HttpContext http, Result<TrescZalacznikaDto> wynik)
    {
        if (wynik.IsFailure)
        {
            return wynik.ToHttpResult();
        }

        // CSP `default-src 'none'; frame-ancestors 'none'` nakłada globalna polityka nagłówków (SecurityExtensions) na każdą odpowiedź API.
        var t = wynik.Value;
        http.Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        http.Response.Headers[HeaderNames.CacheControl] = "private, no-store";
        http.Response.Headers["X-Content-SHA256"] = t.Sha256;
        http.Response.Headers[HeaderNames.ContentLength] = t.Rozmiar.ToString(CultureInfo.InvariantCulture);
        return Results.File(t.Tresc, t.TypTresci, t.Nazwa, enableRangeProcessing: false);
    }

    public static IResult Odrzucenie(Error error) => error.Code switch
    {
        "zalaczniki.za_duzy" => Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: error.Message, extensions: new Dictionary<string, object?> { ["code"] = error.Code }),
        "zalaczniki.niedozwolony_typ" => Results.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType, title: error.Message, extensions: new Dictionary<string, object?> { ["code"] = error.Code }),
        _ => error.ToProblem(),
    };
}

public sealed class UploadZalacznikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zalaczniki", (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                MultipartUpload.WithFileAsync(request, async (pola, nazwa, plik) =>
                {
                    pola.TryGetValue("wlascicielTyp", out var typ);
                    var id = pola.TryGetValue("wlascicielId", out var idText) && Guid.TryParse(idText, CultureInfo.InvariantCulture, out var g) ? g : Guid.Empty;
                    return ZalacznikiHttp.Upload(await dispatcher.Send(new DodajZalacznik(typ, id, nazwa, plik), ct));
                }, ct))
            .Accepts<PrzeslijZalacznikFormularz>("multipart/form-data")
            .Produces<ZalacznikDto>(StatusCodes.Status201Created)
            .WithMetadata(new RequestSizeLimitAttribute(MultipartUpload.BodyLimit(app)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("zalaczniki.dodaj");
}

public sealed class UploadWersjaZalacznikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zalaczniki/{id:guid}/wersje", (Guid id, HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                MultipartUpload.WithFileAsync(request, async (_, nazwa, plik) =>
                    ZalacznikiHttp.Upload(await dispatcher.Send(new DodajWersjeZalacznika(id, nazwa, plik), ct)), ct))
            .Accepts<PrzeslijWersjeFormularz>("multipart/form-data")
            .Produces<ZalacznikDto>(StatusCodes.Status201Created)
            .WithMetadata(new RequestSizeLimitAttribute(MultipartUpload.BodyLimit(app)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("zalaczniki.dodaj");
}

public sealed class ListZalacznikiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki", async (
                string? wlascicielTyp, Guid? wlascicielId, string? q, string? typTresci, bool? usuniete, int? limit, string? kursor, string? tag, Guid? dokumentId, bool? kwarantanna, string? cursor,
                IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaZalacznikow(wlascicielTyp, wlascicielId, q, typTresci, usuniete ?? false, limit, kursor ?? cursor, tag, dokumentId, kwarantanna ?? false), ct)).ToHttpResult())
            .Produces<CursorPage<ZalacznikDto>>()
            .RequirePermission("zalaczniki.odczyt");
}

public sealed class GetZalacznikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzZalacznik(id), ct)).ToHttpResult())
            .Produces<ZalacznikDto>()
            .RequirePermission("zalaczniki.odczyt");
}

public sealed class DownloadZalacznikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zalaczniki/{id:guid}/tresc", async (Guid id, int? wersja, HttpContext http, IDispatcher dispatcher, CancellationToken ct) =>
            {
                return ZalacznikiHttp.Tresc(http, await dispatcher.Send(new PobierzTrescZalacznika(id, wersja), ct));
            })
            .RequirePermission("zalaczniki.odczyt");
}

public sealed class DeleteZalacznikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("zalaczniki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunZalacznik(id), ct)).ToHttpResult())
            .RequirePermission("zalaczniki.usun");
}

public sealed class RestoreZalacznikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zalaczniki/{id:guid}/przywroc", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocZalacznik(id), ct)).ToHttpResult())
            .RequirePermission("zalaczniki.usun");
}

public sealed class SetRetencjaZalacznikaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("zalaczniki/{id:guid}/retencja", async (Guid id, RetencjaZalacznikaRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawRetencjeZalacznika(id, body.RetencjaDo), ct)).ToHttpResult())
            .RequirePermission("zalaczniki.retencja");
}
