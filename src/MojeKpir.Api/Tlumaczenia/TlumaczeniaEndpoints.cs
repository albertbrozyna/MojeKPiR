using Microsoft.Net.Http.Headers;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Api.Tlumaczenia;

/// <summary>Języki dostępne w katalogach modułów i pluginów (publiczne: potrzebne ekranowi logowania).</summary>
public sealed class ListTranslationLanguagesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("tlumaczenia/jezyki", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaJezykowTlumaczen(), ct)).ToHttpResult())
            .AllowAnonymous();
}

/// <summary>Scalony katalog dla frontendu (moduły + pluginy + nadpisania firmy zalogowanego członka) z ETag.</summary>
public sealed class GetTranslationCatalogEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("tlumaczenia/{jezyk}", async (string jezyk, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new PobierzKatalogTlumaczen(jezyk), ct);
                if (result.IsFailure)
                {
                    return result.ToHttpResult();
                }

                var etag = $"\"{result.Value.Wersja}\"";
                http.Response.Headers.ETag = etag;
                http.Response.Headers.CacheControl = "private, no-cache";
                http.Response.Headers.Append("Vary", "Authorization");
                return http.Request.Headers.IfNoneMatch.ToString().Split(',', StringSplitOptions.TrimEntries).Contains(etag, StringComparer.Ordinal)
                    ? Results.StatusCode(StatusCodes.Status304NotModified)
                    : Results.Ok(result.Value);
            })
            .AllowAnonymous();
}

public sealed class GetLanguageSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("tlumaczenia/ustawienia", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzUstawieniaJezyka(), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class SetUserLanguageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("tlumaczenia/ustawienia/uzytkownik", async (JezykBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawJezykUzytkownika(body.Jezyk), ct)).ToHttpResult())
            .RequireAuthorization();
}

public sealed class SetCompanyLanguageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("tlumaczenia/ustawienia/firma", async (JezykBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawJezykFirmy(body.Jezyk), ct)).ToHttpResult())
            .RequirePermission("tlumaczenia.zarzadzanie");
}

public sealed class ListTranslationOverridesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("tlumaczenia/nadpisania", async (string? jezyk, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaNadpisanTlumaczen(jezyk), ct)).ToHttpResult())
            .RequirePermission("tlumaczenia.odczyt");
}

public sealed class SetTranslationOverrideEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("tlumaczenia/nadpisania", async (NadpisanieBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawNadpisanieTlumaczenia(body), ct)).ToHttpResult())
            .RequirePermission("tlumaczenia.zarzadzanie");
}

public sealed class DeleteTranslationOverrideEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("tlumaczenia/nadpisania", async (string jezyk, string klucz, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunNadpisanieTlumaczenia(jezyk, klucz), ct)).ToHttpResult())
            .RequirePermission("tlumaczenia.zarzadzanie");
}

/// <summary>Eksport JSON: <c>zakres=nadpisania</c> (domyślnie; do ponownego importu) lub <c>zakres=katalog</c> (komunikaty języka z modułów — baza do tłumaczenia).</summary>
public sealed class ExportTranslationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("tlumaczenia/eksport", async (string jezyk, string? zakres, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                var result = await dispatcher.Send(new EksportujTlumaczenia(jezyk, string.Equals(zakres, "katalog", StringComparison.OrdinalIgnoreCase)), ct);
                if (result.IsSuccess)
                {
                    http.Response.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = $"tlumaczenia-{result.Value.Language}.json" }.ToString();
                }

                return result.ToHttpResult();
            })
            .RequirePermission("tlumaczenia.odczyt");
}

public sealed class ImportTranslationsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("tlumaczenia/nadpisania/import", async (ImportNadpisanBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ImportujNadpisaniaTlumaczen(body), ct)).ToHttpResult())
            .RequirePermission("tlumaczenia.zarzadzanie");
}
