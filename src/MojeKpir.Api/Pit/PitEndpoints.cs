using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Pit;

namespace MojeKpir.Api.Pit;

public sealed class ListPitAdvancesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/zaliczki", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ZaliczkiPitRoku(rok), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitAdvancesListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/zaliczki/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyZaliczekPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitAdvanceFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/zaliczki/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneZaliczkiPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitAdvanceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/zaliczki/{okres}", async (string okres, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzZaliczkePit(okres), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class ApprovePitAdvanceEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pit/zaliczki/{okres}/zatwierdz", async (
                string okres, ZatwierdzenieZaliczkiPitDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzZaliczkePit(okres, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("pit.zatwierdz");
}

public sealed class GetPitAnnualSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/rozliczenie-roczne", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new RozliczenieRocznePit(rok), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class ListPitDeductionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/odliczenia", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaOdliczenPit(rok), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitDeductionsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/odliczenia/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyOdliczenPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitDeductionFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/odliczenia/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneOdliczeniaPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class AddPitDeductionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pit/odliczenia", async (OdliczeniePitDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajOdliczeniePit(body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("pit.edycja");
}

public sealed class DeletePitDeductionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("pit/odliczenia/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunOdliczeniePit(id), ct)).ToHttpResult())
            .RequirePermission("pit.edycja");
}

public sealed class ListPitLossesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/straty", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaStratPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitLossesListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/straty/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyStratPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class ListPitPaymentsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/wplaty", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaWplatPit(rok), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitPaymentsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/wplaty/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyWplatPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class GetPitPaymentFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pit/wplaty/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneWplatyPit(), ct)).ToHttpResult())
            .RequirePermission("pit.odczyt");
}

public sealed class RegisterPitPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pit/wplaty", async (WplataPitDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZarejestrujWplatePit(body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("pit.edycja");
}

public sealed class DeletePitPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("pit/wplaty/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunWplatePit(id), ct)).ToHttpResult())
            .RequirePermission("pit.edycja");
}
