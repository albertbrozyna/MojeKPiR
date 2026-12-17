using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dodatki;

namespace MojeKpir.Api.Dodatki;

/// <summary>Rejestr ekranów dodatków dostępnych w bieżącej firmie (ADR-069); filtr uprawnień ekranów w handlerze.</summary>
public sealed class ListEkranyDodatkowEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("dodatki/ekrany", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new EkranyDodatkow(), ct)).ToHttpResult())
            .RequirePermission("dodatki.odczyt");
}

public sealed class MetadaneListyDodatkuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("dodatki/ekrany/{dodatek}/{ekran}/metadane-listy", async (string dodatek, string ekran, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyDodatku(dodatek, ekran), ct)).ToHttpResult())
            .RequirePermission("dodatki.odczyt");
}

public sealed class MetadaneFormularzaDodatkuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("dodatki/ekrany/{dodatek}/{ekran}/metadane-formularza", async (string dodatek, string ekran, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaDodatku(dodatek, ekran), ct)).ToHttpResult())
            .RequirePermission("dodatki.odczyt");
}

/// <summary>Lista dodatków instancji — wyłącznie administrator instancji (flaga sprawdzana w handlerze), bez kontekstu firmy.</summary>
public sealed class ListDodatkiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("dodatki", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaDodatkow(), ct)).ToHttpResult())
            .RequireAuthorization()
            .WithMetadata(new RequireInstanceAdminMetadata());
}
