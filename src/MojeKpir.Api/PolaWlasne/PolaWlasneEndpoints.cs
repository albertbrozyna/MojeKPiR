using Microsoft.AspNetCore.Mvc;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.PolaWlasne;

namespace MojeKpir.Api.PolaWlasne;

public sealed record PrzestawDefinicjeRequest(string TypEncji, IReadOnlyList<Guid> Ids);

/// <summary>Wyciąga filtry pól własnych z query stringa: <c>polaWlasne.klucz=wartość</c> lub <c>polaWlasne.klucz.operator=wartość</c>.</summary>
public static class CustomFieldQueryParser
{
    public const string Prefix = "polaWlasne.";

    public static IReadOnlyDictionary<string, string>? Parse(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in query)
        {
            if (name.StartsWith(Prefix, StringComparison.Ordinal) && name.Length > Prefix.Length)
            {
                result[name[Prefix.Length..]] = value.ToString();
            }
        }

        return result.Count == 0 ? null : result;
    }
}

public sealed class ListDefinicjePolEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pola-wlasne/definicje", async (string? typEncji, bool? zarchiwizowane, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaDefinicjiPol(typEncji, zarchiwizowane ?? false), ct)).ToHttpResult())
            .RequirePermission("pola-wlasne.odczyt");
}

public sealed class GetDefinicjaPolaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pola-wlasne/definicje/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzDefinicjePola(id), ct)).ToHttpResult())
            .RequirePermission("pola-wlasne.odczyt");
}

public sealed class CreateDefinicjaPolaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pola-wlasne/definicje", async (DefinicjaPolaDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzDefinicjePola(body) { IdempotencyKey = key }, ct)).ToCreatedResult(d => $"/api/v1/pola-wlasne/definicje/{d.Id}"))
            .RequirePermission("pola-wlasne.zarzadzanie");
}

public sealed class UpdateDefinicjaPolaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("pola-wlasne/definicje/{id:guid}", async (Guid id, DefinicjaPolaZmiana body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienDefinicjePola(id, body), ct)).ToHttpResult())
            .RequirePermission("pola-wlasne.zarzadzanie");
}

public sealed class ArchiveDefinicjaPolaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pola-wlasne/definicje/{id:guid}/archiwizuj", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ArchiwizujDefinicjePola(id), ct)).ToHttpResult())
            .RequirePermission("pola-wlasne.zarzadzanie");
}

public sealed class RestoreDefinicjaPolaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pola-wlasne/definicje/{id:guid}/przywroc", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocDefinicjePola(id), ct)).ToHttpResult())
            .RequirePermission("pola-wlasne.zarzadzanie");
}

public sealed class ReorderDefinicjePolEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("pola-wlasne/definicje/kolejnosc", async (PrzestawDefinicjeRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzestawDefinicjePol(body.TypEncji, body.Ids ?? []), ct)).ToHttpResult())
            .RequirePermission("pola-wlasne.zarzadzanie");
}

public sealed class KatalogTypowPolEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pola-wlasne/typy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KatalogTypowPol(), ct)).ToHttpResult())
            .RequirePermission("pola-wlasne.odczyt");
}
