using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Kpir;

/// <summary>Ewidencje sprzedaży roku (zestawienie sprzedaży § 17, raporty fiskalne § 12), opcjonalnie jednego rodzaju.</summary>
public sealed class ListaEwidencjiSprzedazyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/ewidencje", async (int rok, string? rodzaj, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaEwidencjiSprzedazy(rok, rodzaj), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class UtworzEwidencjeSprzedazyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/ewidencje", async (DaneEwidencjiSprzedazyDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzEwidencjeSprzedazy(body), ct)).ToCreatedResult(e => $"/api/v1/kpir/ewidencje/{e.Id}"))
            .RequirePermission("kpir.ewidencje");
}

/// <summary>Rodzaje pozycji ewidencji sprzedaży obowiązujące w dniu — słownik z danych reguł.</summary>
public sealed class RodzajePozycjiEwidencjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/ewidencje/rodzaje-pozycji", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RodzajePozycjiEwidencjiSprzedazy(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class EwidencjaFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/ewidencje/metadane-formularza", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaEwidencjiSprzedazy(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class EwidencjeListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/ewidencje/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyEwidencjiSprzedazy(), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class PobierzEwidencjeSprzedazyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/ewidencje/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzEwidencjeSprzedazy(id), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class AkcjeEwidencjiSprzedazyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/ewidencje/{id:guid}/akcje", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzEwidencjeSprzedazy(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                return Results.Ok(new ResourceResponse<EwidencjaSprzedazyDto>(
                    wynik.Value, await actions.ForAsync(wynik.Value, new ActionContext(efektywne?.Codes ?? new HashSet<string>()), ct)));
            })
            .RequirePermission("kpir.odczyt");
}

public sealed class ZmienEwidencjeSprzedazyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kpir/ewidencje/{id:guid}", async (Guid id, DaneEwidencjiSprzedazyDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienEwidencjeSprzedazy(id, body), ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}

public sealed class UsunEwidencjeSprzedazyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kpir/ewidencje/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunEwidencjeSprzedazy(id), ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}

/// <summary>Wpis ewidencji do księgi (zapisy w buforze): zestawienie — jedną pozycją na koniec miesiąca, raporty i korekty — każdy osobno.</summary>
public sealed class WpiszEwidencjeDoKsiegiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/ewidencje/{id:guid}/wpisz-do-ksiegi", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WpiszEwidencjeDoKsiegi(id), ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}

/// <summary>Ewidencja faktur kasowych (art. 24a ust. 1da ustawy o PIT) — faktury wystawione w roku.</summary>
public sealed class ListaFakturKasowychEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/faktury-kasowe", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaFakturKasowych(rok), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class UtworzFaktureKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/faktury-kasowe", async (DaneFakturyKasowejDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzFaktureKasowa(body), ct)).ToCreatedResult(f => $"/api/v1/kpir/faktury-kasowe/{f.Id}"))
            .RequirePermission("kpir.ewidencje");
}

public sealed class FakturyKasoweFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/faktury-kasowe/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaFakturKasowych(), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class FakturyKasoweListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/faktury-kasowe/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyFakturKasowych(), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class PobierzFaktureKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/faktury-kasowe/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzFaktureKasowa(id), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class AkcjeFakturyKasowejEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/faktury-kasowe/{id:guid}/akcje", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzFaktureKasowa(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                return Results.Ok(new ResourceResponse<FakturaKasowaDto>(
                    wynik.Value, await actions.ForAsync(wynik.Value, new ActionContext(efektywne?.Codes ?? new HashSet<string>()), ct)));
            })
            .RequirePermission("kpir.odczyt");
}

public sealed class ZmienFaktureKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kpir/faktury-kasowe/{id:guid}", async (Guid id, DaneFakturyKasowejDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienFaktureKasowa(id, body), ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}

public sealed class UsunFaktureKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kpir/faktury-kasowe/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunFaktureKasowa(id), ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}

/// <summary>Znacznik metody kasowej PIT roku (art. 14c) z warunkami z reguły — stan (także gdy niezadeklarowana).</summary>
public sealed class PobierzMetodeKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/metoda-kasowa/{rok:int}", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzMetodeKasowa(rok), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class UstawMetodeKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kpir/metoda-kasowa/{rok:int}", async (int rok, DaneMetodyKasowejDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawMetodeKasowa(rok, body), ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}

public sealed class UsunMetodeKasowaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kpir/metoda-kasowa/{rok:int}", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunMetodeKasowa(rok), ct)).ToHttpResult())
            .RequirePermission("kpir.ewidencje");
}
