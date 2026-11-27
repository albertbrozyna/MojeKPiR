using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.SliceModule;

namespace MojeKpir.Api.SliceModule;

/// <summary>Endpoint wygenerowany szablonem mojekpir-slice (jedna klasa = jeden endpoint, SPEC §9.1).</summary>
public sealed class SliceActionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
//#if (IsGet)
        app.MapGet("slice/route", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
//#endif
//#if (IsPost)
        app.MapPost("slice/route", async (Guid id,
//#if (IdemPost)
            [Microsoft.AspNetCore.Mvc.FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
//#endif
            IDispatcher dispatcher, CancellationToken ct) =>
//#endif
//#if (IsPut)
        app.MapPut("slice/route", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
//#endif
//#if (IsPatch)
        app.MapPatch("slice/route", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
//#endif
//#if (IsDelete)
        app.MapDelete("slice/route", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
//#endif
//#if (IdemPost)
                (await dispatcher.Send(new SliceAction(id) { IdempotencyKey = idempotencyKey }, ct)).ToHttpResult())
//#else
                (await dispatcher.Send(new SliceAction(id), ct)).ToHttpResult())
//#endif
            .RequirePermission("slice.permission");
}
