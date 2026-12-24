using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Przelewy;

namespace MojeKpir.Api.Przelewy;

public sealed class ListTransferFormatsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("formaty-paczek", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new ListaFormatowPaczek(), ct)).ToHttpResult())
            .RequirePermission("przelewy.odczyt");
}

public sealed class GetTransferBatchListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadaneListyPaczek(), ct)).ToHttpResult())
            .RequirePermission("przelewy.odczyt");
}

public sealed class GetTransferBatchFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadanePaczki(), ct)).ToHttpResult())
            .RequirePermission("przelewy.odczyt");
}

public sealed class GetTransferFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow/metadane-pozycji", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new MetadanePozycjiPaczki(), ct)).ToHttpResult())
            .RequirePermission("przelewy.odczyt");
}

public sealed class GetTransferSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow/ustawienia", async (IDispatcher dispatcher, CancellationToken ct) => (await dispatcher.Send(new PobierzUstawieniaPrzelewow(), ct)).ToHttpResult())
            .RequirePermission("przelewy.odczyt");
}

public sealed class GetTransferSettingsMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("paczki-przelewow/ustawienia/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneUstawienPrzelewow(), ct)).ToHttpResult())
            .RequirePermission("przelewy.odczyt");
}

public sealed class SaveTransferSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("paczki-przelewow/ustawienia", async (UstawieniaPrzelewowDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszUstawieniaPrzelewow(body), ct)).ToHttpResult())
            .RequirePermission("przelewy.ustawienia");
}
