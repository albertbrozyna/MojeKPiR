using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Firmy;
using MojeKpir.Domain.Firmy;

namespace MojeKpir.Api.Firmy;

public sealed record RachunekRequest(string Iban, string? NazwaBanku, string? Waluta, bool Domyslny, bool RachunekVat);

public sealed record ZmienRachunekRequest(string? NazwaBanku, bool Domyslny, bool RachunekVat);

public sealed record UlgaRequest(string Rodzaj, DateOnly Od, DateOnly? Do);

public sealed record ZakonczUlgeRequest(DateOnly Do);

public sealed record StanPoczatkowyRequest(int Rok, WartosciStanuPoczatkowego Wartosci);

public sealed record KorektaStanuRequest(int Rok, WartosciStanuPoczatkowego Wartosci, string? Powod);

public sealed class ListRachunkiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/rachunki", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaRachunkowFirmy(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class AddRachunekEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firma/rachunki", async (RachunekRequest body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, HttpContext http, CancellationToken ct) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                return (await dispatcher.Send(new DodajRachunekFirmy(body.Iban, body.NazwaBanku, body.Waluta, body.Domyslny, body.RachunekVat) { IdempotencyKey = key }, ct))
                    .ToCreatedResult(r => $"/api/v1/firma/rachunki/{r.Id}");
            })
            .RequirePermission("firma.edycja");
}

public sealed class UpdateRachunekEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("firma/rachunki/{id:guid}", async (Guid id, ZmienRachunekRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienRachunekFirmy(id, body.NazwaBanku, body.Domyslny, body.RachunekVat), ct)).ToHttpResult())
            .RequirePermission("firma.edycja");
}

public sealed class DeleteRachunekEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("firma/rachunki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunRachunekFirmy(id), ct)).ToHttpResult())
            .RequirePermission("firma.edycja");
}

public sealed class ListUlgiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/ulgi", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaUlg(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class AddUlgaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firma/ulgi", async (UlgaRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajUlge(body.Rodzaj, body.Od, body.Do), ct)).ToCreatedResult(u => $"/api/v1/firma/ulgi/{u.Id}"))
            .RequirePermission("firma.ustawienia-podatkowe");
}

public sealed class EndUlgaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firma/ulgi/{id:guid}/zakoncz", async (Guid id, ZakonczUlgeRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZakonczUlge(id, body.Do), ct)).ToHttpResult())
            .RequirePermission("firma.ustawienia-podatkowe");
}

public sealed class GetStanPoczatkowyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/stan-poczatkowy", async (int? rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzStanPoczatkowy(rok), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class PutStanPoczatkowyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("firma/stan-poczatkowy", async (StanPoczatkowyRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszStanPoczatkowy(body.Rok, body.Wartosci), ct)).ToHttpResult())
            .RequirePermission("firma.stan-poczatkowy");
}

public sealed class ApproveStanPoczatkowyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firma/stan-poczatkowy/zatwierdz", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzStanPoczatkowy(rok), ct)).ToHttpResult())
            .RequirePermission("firma.stan-poczatkowy");
}

public sealed class CorrectStanPoczatkowyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("firma/stan-poczatkowy/korekta", async (KorektaStanuRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KorygujStanPoczatkowy(body.Rok, body.Wartosci, body.Powod), ct)).ToHttpResult())
            .RequirePermission("firma.stan-poczatkowy");
}
