using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Api.Zalaczniki;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Wyciagi;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Api.Wyciagi;

/// <summary>Opis formularza importu wyłącznie dla dokumentacji OpenAPI (pola tekstowe muszą poprzedzać plik — odczyt strumieniowy).</summary>
public sealed record PrzeslijWyciagFormularz(Guid RachunekId, string? Parser, Guid? ProfilId, bool? PotwierdzOstrzezenia, IFormFile Plik);

internal static class WyciagiHttp
{
    public static DaneWyciagu Dane(IReadOnlyDictionary<string, string> pola, string? nazwa, Stream? plik)
    {
        var rachunek = pola.TryGetValue("rachunekId", out var r) && Guid.TryParse(r, CultureInfo.InvariantCulture, out var g) ? g : Guid.Empty;
        Guid? profil = pola.TryGetValue("profilId", out var p) && Guid.TryParse(p, CultureInfo.InvariantCulture, out var pg) ? pg : null;
        pola.TryGetValue("parser", out var parser);
        var potwierdz = pola.TryGetValue("potwierdzOstrzezenia", out var po) && bool.TryParse(po, out var b) && b;
        return new DaneWyciagu(rachunek, string.IsNullOrWhiteSpace(parser) ? null : parser, profil, nazwa, plik, potwierdz);
    }

    public static IResult Odrzucenie(Error error) => error.Code == "wyciagi.za_duzy"
        ? Results.Problem(statusCode: StatusCodes.Status413PayloadTooLarge, title: error.Message, extensions: new Dictionary<string, object?> { ["code"] = error.Code })
        : error.ToProblem();

    public static long BodyLimit(IEndpointRouteBuilder app) =>
        app.ServiceProvider.GetRequiredService<IOptions<WyciagiOptions>>().Value.MaksRozmiarBajtow + (1024 * 1024);
}

public sealed class PreviewStatementImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wyciagi/podglad", (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                MultipartUpload.WithFileAsync(request, async (pola, nazwa, plik) =>
                {
                    var wynik = await dispatcher.Send(new PodgladImportuWyciagu(WyciagiHttp.Dane(pola, nazwa, plik)), ct);
                    return wynik.IsSuccess ? Results.Ok(wynik.Value) : WyciagiHttp.Odrzucenie(wynik.Error);
                }, ct))
            .Accepts<PrzeslijWyciagFormularz>("multipart/form-data")
            .Produces<PodgladImportuDto>()
            .WithMetadata(new RequestSizeLimitAttribute(WyciagiHttp.BodyLimit(app)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("wyciagi.import");
}

public sealed class CommitStatementImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wyciagi", (HttpRequest request, IDispatcher dispatcher, CancellationToken ct) =>
                MultipartUpload.WithFileAsync(request, async (pola, nazwa, plik) =>
                {
                    var wynik = await dispatcher.Send(new ZatwierdzImportWyciagu(WyciagiHttp.Dane(pola, nazwa, plik)), ct);
                    if (wynik.IsFailure)
                    {
                        return WyciagiHttp.Odrzucenie(wynik.Error);
                    }

                    return wynik.Value.Powtorzony ? Results.Ok(wynik.Value) : Results.Created($"/api/v1/wyciagi/{wynik.Value.Import.Id}", wynik.Value);
                }, ct))
            .Accepts<PrzeslijWyciagFormularz>("multipart/form-data")
            .Produces<ZatwierdzonyImportDto>(StatusCodes.Status201Created)
            .Produces<ZatwierdzonyImportDto>()
            .WithMetadata(new RequestSizeLimitAttribute(WyciagiHttp.BodyLimit(app)))
            .RequireRateLimiting(MojeKpir.Api.Identity.IdentityApiExtensions.HeavyPolicy)
            .RequirePermission("wyciagi.import");
}

public sealed class ListStatementParsersEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/parsery", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaParserowWyciagow(), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class ListStatementImportsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi", async (Guid? rachunekId, int? limit, string? kursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaImportowWyciagow(rachunekId, limit, kursor), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class GetStatementImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzImportWyciagu(id), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class WithdrawStatementImportEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("wyciagi/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WycofajImportWyciagu(id), ct)).ToHttpResult())
            .RequirePermission("wyciagi.import");
}

public sealed class ListImportTransactionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/{id:guid}/transakcje", async (
                Guid id, DateOnly? dataOd, DateOnly? dataDo, decimal? kwotaOd, decimal? kwotaDo, string? kierunek, string? q, string? iban, int? limit, string? kursor, string? stan, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new TransakcjeBankowe(id, null, dataOd, dataDo, kwotaOd, kwotaDo, kierunek, q, iban, limit, kursor, stan), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class ListBankTransactionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/transakcje", async (
                Guid? rachunekId, DateOnly? dataOd, DateOnly? dataDo, decimal? kwotaOd, decimal? kwotaDo, string? kierunek, string? q, string? iban, int? limit, string? kursor, string? stan, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new TransakcjeBankowe(null, rachunekId, dataOd, dataDo, kwotaOd, kwotaDo, kierunek, q, iban, limit, kursor, stan), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class ListCsvProfilesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/profile-csv", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaProfiliCsv(), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class GetCsvProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/profile-csv/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzProfilCsv(id), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class CreateCsvProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wyciagi/profile-csv", async (ProfilCsvDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzProfilCsv(body), ct)).ToCreatedResult(p => $"/api/v1/wyciagi/profile-csv/{p.Id}"))
            .RequirePermission("wyciagi.import");
}

public sealed class UpdateCsvProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("wyciagi/profile-csv/{id:guid}", async (Guid id, ProfilCsvDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienProfilCsv(id, body), ct)).ToHttpResult())
            .RequirePermission("wyciagi.import");
}

public sealed class DeleteCsvProfileEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("wyciagi/profile-csv/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunProfilCsv(id), ct)).ToHttpResult())
            .RequirePermission("wyciagi.import");
}
