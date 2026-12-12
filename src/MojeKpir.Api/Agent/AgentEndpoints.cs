using System.Text.Json;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Agent;
using MojeKpir.Mcp.Api;

namespace MojeKpir.Api.Agent;

public sealed record UtworzSesjeAgentaRequest(string? Tytul);

public sealed record WiadomoscAgentaRequest(string Tekst);

public sealed record EdycjaKrokuAgentaRequest(string PlanHash, JsonElement Argumenty);

public sealed record ZatwierdzeniePlanuAgentaRequest(string PlanHash, IReadOnlyList<int> Kroki);

/// <summary>Stan wykonania do odpytywania (postęp kroków zapisywany po każdym kroku).</summary>
public sealed record AgentWykonanieDto(string Status, AgentPlanDto? Plan);

public static class AgentApiExtensions
{
    public static IServiceCollection AddAgentApi(this IServiceCollection services, Microsoft.Extensions.Configuration.IConfiguration configuration, MojeKpir.Application.Abstractions.Modules.ModuleCatalog catalog)
    {
        services.AddAgentModule(configuration, catalog.Assemblies);
        services.AddHttpContextAccessor();
        services.AddSingleton<AgentToolCatalog>();
        services.AddSingleton<IAgentApiTransport, LoopbackAgentApiTransport>();
        services.AddScoped<IMojeKpirApi, AgentRestClient>();
        services.AddScoped<IAgentToolbox, AgentToolbox>();
        return services;
    }
}

public sealed class AgentStatusEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("agent/status", async (IAgentService agent, CancellationToken ct) => (await agent.StatusAsync(ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class CreateAgentSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("agent/sesje", async (UtworzSesjeAgentaRequest? body, IAgentService agent, CancellationToken ct) =>
                (await agent.UtworzAsync(body?.Tytul, ct)).ToCreatedResult(s => $"/api/v1/agent/sesje/{s.Id}"))
            .RequirePermission("agent.uzywaj");
}

public sealed class ListAgentSessionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("agent/sesje", async (int? limit, IAgentService agent, CancellationToken ct) => (await agent.ListaAsync(limit ?? 50, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class GetAgentSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("agent/sesje/{id:guid}", async (Guid id, IAgentService agent, CancellationToken ct) => (await agent.PobierzAsync(id, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class DeleteAgentSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("agent/sesje/{id:guid}", async (Guid id, IAgentService agent, CancellationToken ct) => (await agent.UsunAsync(id, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class SendAgentMessageEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("agent/sesje/{id:guid}/wiadomosci", async (Guid id, WiadomoscAgentaRequest body, IAgentService agent, CancellationToken ct) =>
                (await agent.WyslijAsync(id, body.Tekst, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class EditAgentPlanStepEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("agent/sesje/{id:guid}/plan/kroki/{n:int}", async (Guid id, int n, EdycjaKrokuAgentaRequest body, IAgentService agent, CancellationToken ct) =>
                (await agent.EdytujKrokAsync(id, body.PlanHash, n, body.Argumenty, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class ApproveAgentPlanEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("agent/sesje/{id:guid}/zatwierdz", async (Guid id, ZatwierdzeniePlanuAgentaRequest body, IAgentService agent, CancellationToken ct) =>
                (await agent.ZatwierdzAsync(id, body.PlanHash, body.Kroki, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class ExecuteAgentPlanEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("agent/sesje/{id:guid}/wykonaj", async (Guid id, IAgentService agent, CancellationToken ct) => (await agent.WykonajAsync(id, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class AgentExecutionStatusEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("agent/sesje/{id:guid}/wykonanie", async (Guid id, IAgentService agent, CancellationToken ct) =>
                (await agent.PobierzAsync(id, ct)).ToHttpResult(s => Results.Ok(new AgentWykonanieDto(s.Status, s.Plan))))
            .RequirePermission("agent.uzywaj");
}

public sealed class ConfirmAgentSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("agent/sesje/{id:guid}/potwierdz", async (Guid id, IAgentService agent, CancellationToken ct) => (await agent.PotwierdzAsync(id, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class RejectAgentSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("agent/sesje/{id:guid}/odrzuc", async (Guid id, IAgentService agent, CancellationToken ct) => (await agent.OdrzucAsync(id, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}

public sealed class CancelAgentSessionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("agent/sesje/{id:guid}/anuluj", async (Guid id, IAgentService agent, CancellationToken ct) => (await agent.AnulujAsync(id, ct)).ToHttpResult())
            .RequirePermission("agent.uzywaj");
}
