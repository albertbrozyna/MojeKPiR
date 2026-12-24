using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Identity;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kontrahenci.Weryfikacje;

namespace MojeKpir.Api.Kontrahenci;

/// <summary>Dzień, na który sprawdzić wykaz; bez daty — dziś.</summary>
public sealed record WeryfikacjaRequest(DateOnly? Data = null);

/// <summary>Sprawdza status kontrahenta w wykazie podatników VAT i zapisuje dowód.</summary>
public sealed class ZweryfikujBialaListaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kontrahenci/{id:guid}/weryfikacje/biala-lista", async (Guid id, WeryfikacjaRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZweryfikujKontrahentaBialaLista(id, body?.Data), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.weryfikuj")
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy);
}

/// <summary>Sprawdza numer VAT UE kontrahenta w VIES i zapisuje dowód.</summary>
public sealed class ZweryfikujViesEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kontrahenci/{id:guid}/weryfikacje/vies", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZweryfikujVies(id), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.weryfikuj")
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy);
}

/// <summary>Sprawdza, czy rachunek kontrahenta jest w wykazie, i zapisuje dowód.</summary>
public sealed class ZweryfikujRachunekEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kontrahenci/{id:guid}/rachunki/{rachunekId:guid}/weryfikuj", async (Guid id, Guid rachunekId, WeryfikacjaRequest? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZweryfikujRachunek(id, rachunekId, body?.Data), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.weryfikuj")
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy);
}

public sealed class HistoriaWeryfikacjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci/{id:guid}/weryfikacje", async (Guid id, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new HistoriaWeryfikacji(id, limit), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.odczyt");
}

/// <summary>Kolumny historii sprawdzeń z zastosowanym układem.</summary>
public sealed class MetadaneWeryfikacjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kontrahenci/weryfikacje/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneWeryfikacji(), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.odczyt");
}

/// <summary>Podpowiedź danych kontrahenta z wykazu podatników VAT; niczego nie zapisuje.</summary>
public sealed class SprawdzPodmiotEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("weryfikacje/podmiot", async (string? nip, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SprawdzPodmiot(nip), ct)).ToHttpResult())
            .RequirePermission("kontrahenci.weryfikuj")
            .RequireRateLimiting(IdentityApiExtensions.HeavyPolicy);
}
