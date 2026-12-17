using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;

namespace MojeKpir.Api.Kpir;

/// <summary>Metadane formularza roku podatkowego (obliczenie dochodu i zamknięcie roku) z układem (ADR-044, ADR-062).</summary>
public sealed class RokZamkniecieMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/rok/metadane-zamkniecia", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneZamknieciaRokuKpir(), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Metadane wyniku dochodu rocznego (formularz tylko do odczytu) z układem.</summary>
public sealed class RokDochodMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/rok/metadane-dochodu", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneDochoduRocznegoKpir(), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}
