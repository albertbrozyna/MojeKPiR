using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;

namespace MojeKpir.Api.Kpir;

/// <summary>Metadane formularza zapisu do bufora wg wzoru na dzień (ADR-044); odpowiedź zawiera układ interfejsu (ADR-062).</summary>
public sealed class KpirFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/metadane-formularza", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaKpir(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Metadane listy zapisów (kolumny wg wzoru na dzień, filtry, układ).</summary>
public sealed class KpirListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/metadane-listy", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyKpir(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}
