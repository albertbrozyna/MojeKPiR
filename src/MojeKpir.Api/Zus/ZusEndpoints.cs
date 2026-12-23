using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Zus;

namespace MojeKpir.Api.Zus;

public sealed class ListZusContributionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/skladki", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new SkladkiZusRoku(rok), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class GetZusContributionsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/skladki/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListySkladekZus(), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class GetZusContributionsFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/skladki/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneSkladekZus(), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class GetZusContributionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/skladki/{miesiac}", async (string miesiac, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzSkladkiZus(miesiac), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class ApproveZusContributionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zus/skladki/{miesiac}/zatwierdz", async (
                string miesiac, ZatwierdzenieSkladekZusDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzSkladkiZus(miesiac, body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("zus.zatwierdz");
}

public sealed class GetZusHealthAnnualSettlementEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/zdrowotna/rozliczenie-roczne", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new RozliczenieRoczneZdrowotnej(rok), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class ListZusSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/ustawienia", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaUstawienZus(), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class GetZusSettingsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/ustawienia/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyUstawienZus(), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class GetZusSettingsFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/ustawienia/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneUstawienZus(), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class SaveZusSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zus/ustawienia", async (UstawieniaZusDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszUstawieniaZus(body), ct)).ToHttpResult())
            .RequirePermission("zus.edycja");
}

public sealed class DeleteZusSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("zus/ustawienia/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunUstawieniaZus(id), ct)).ToHttpResult())
            .RequirePermission("zus.edycja");
}

public sealed class ListZusPaymentsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/platnosci", async (int? rok, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaPlatnosciZus(rok), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class GetZusPaymentsListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/platnosci/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyPlatnosciZus(), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class GetZusPaymentFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("zus/platnosci/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadanePlatnosciZus(), ct)).ToHttpResult())
            .RequirePermission("zus.odczyt");
}

public sealed class RegisterZusPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("zus/platnosci", async (PlatnoscZusDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZarejestrujPlatnoscZus(body) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("zus.edycja");
}

public sealed class DeleteZusPaymentEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("zus/platnosci/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new UsunPlatnoscZus(id), ct)).ToHttpResult())
            .RequirePermission("zus.edycja");
}
