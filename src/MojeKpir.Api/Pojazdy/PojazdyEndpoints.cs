using FromHeaderAttribute = Microsoft.AspNetCore.Mvc.FromHeaderAttribute;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Pojazdy;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Api.Pojazdy;

/// <summary>Pojazdy firmy z bieżącym odliczeniem VAT i częścią będącą kosztem; <c>uzywane</c> bez wartości — także wycofane.</summary>
public sealed class ListaPojazdowEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy", async (bool? uzywane, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaPojazdow(uzywane), ct)).ToHttpResult())
            .RequirePermission("pojazdy.odczyt");
}

public sealed class DodajPojazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy", async (PojazdDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajPojazd(body) { IdempotencyKey = key }, ct)).ToCreatedResult(p => $"/api/v1/pojazdy/{p.Id}"))
            .RequirePermission("pojazdy.edycja");
}

/// <summary>Karta pojazdu: sposób używania, zamknięcia ewidencji, rozliczenie wydatków na dziś i akcje (<c>_actions</c>).</summary>
public sealed class PobierzPojazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzPojazd(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                return Results.Ok(new ResourceResponse<PojazdDto>(wynik.Value, await actions.ForAsync(wynik.Value, new ActionContext(efektywne?.Codes ?? new HashSet<string>()), ct)));
            })
            .RequirePermission("pojazdy.odczyt");
}

public sealed class ZmienPojazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("pojazdy/{id:guid}", async (Guid id, PojazdDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienPojazd(id, body), ct)).ToHttpResult())
            .RequirePermission("pojazdy.edycja");
}

public sealed class UsunPojazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("pojazdy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunPojazd(id), ct)).ToHttpResult())
            .RequirePermission("pojazdy.edycja");
}

/// <summary>Zmiana sposobu używania od wskazanego dnia (mieszany albo wyłącznie w działalności, z podstawą).</summary>
public sealed class UstawSposobUzytkowaniaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy/{id:guid}/sposob", async (Guid id, ZmianaSposobuDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawSposobUzytkowania(id, body), ct)).ToHttpResult())
            .RequirePermission("pojazdy.edycja");
}

/// <summary>Odnotowuje dzień złożenia informacji VAT-26 (<c>null</c> cofa wpis).</summary>
public sealed class ZapiszVat26Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("pojazdy/{id:guid}/vat-26", async (Guid id, Vat26Dane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszVat26(id, body.Data), ct)).ToHttpResult())
            .RequirePermission("pojazdy.edycja");
}

public sealed class WycofajPojazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy/{id:guid}/wycofaj", async (Guid id, WycofanieDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WycofajPojazd(id, body.Data, body.Licznik), ct)).ToHttpResult())
            .RequirePermission("pojazdy.edycja");
}

public sealed class PrzywrocPojazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy/{id:guid}/przywroc", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzywrocPojazd(id), ct)).ToHttpResult())
            .RequirePermission("pojazdy.edycja");
}

/// <summary>Zatwierdzone wydatki i odpisy roku z podziałem na koszt i część ograniczoną przepisami.</summary>
public sealed class RozliczeniePojazduEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/{id:guid}/rozliczenie", async (Guid id, int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RozliczeniePojazdu(id, rok), ct)).ToHttpResult())
            .RequirePermission("pojazdy.odczyt");
}

/// <summary>Wpisy ewidencji przebiegu z okresu (najwyżej rok). Wydruk: raport <c>pojazdy.przebieg</c>.</summary>
public sealed class EwidencjaPrzebieguEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/{id:guid}/przebieg", async (Guid id, DateOnly dataOd, DateOnly dataDo, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new EwidencjaPrzebiegu(id, dataOd, dataDo), ct)).ToHttpResult())
            .RequirePermission("pojazdy.odczyt");
}

public sealed class DodajPrzejazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy/{id:guid}/przebieg", async (Guid id, PrzejazdDane body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DodajPrzejazd(id, body) { IdempotencyKey = key }, ct)).ToCreatedResult(w => $"/api/v1/pojazdy/{id}/przebieg/{w.Id}"))
            .RequirePermission("pojazdy.przebieg");
}

public sealed class ZmienPrzejazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("pojazdy/{id:guid}/przebieg/{wpisId:guid}", async (Guid id, Guid wpisId, PrzejazdDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienPrzejazd(id, wpisId, body), ct)).ToHttpResult())
            .RequirePermission("pojazdy.przebieg");
}

public sealed class UsunPrzejazdEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("pojazdy/{id:guid}/przebieg/{wpisId:guid}", async (Guid id, Guid wpisId, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunPrzejazd(id, wpisId), ct)).ToHttpResult())
            .RequirePermission("pojazdy.przebieg");
}

/// <summary>Zamyka kolejny miesiąc ewidencji stanem licznika; suma wpisów musi się z nim zgadzać.</summary>
public sealed class ZamknijPrzebiegEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy/{id:guid}/przebieg/zamknij", async (Guid id, ZamknieciePrzebieguDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZamknijPrzebieg(id, body.Rok, body.Miesiac, body.Licznik), ct)).ToHttpResult())
            .RequirePermission("pojazdy.przebieg");
}

/// <summary>Otwiera ostatnio zamknięty miesiąc ewidencji; powód trafia do zdarzenia i dziennika audytu.</summary>
public sealed class OtworzPrzebiegEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy/{id:guid}/przebieg/otworz", async (Guid id, OtwarciePrzebieguDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OtworzPrzebieg(id, body.Powod), ct)).ToHttpResult())
            .RequirePermission("pojazdy.przebieg");
}

public sealed class MetadaneFormularzyPojazduEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/metadane", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzyPojazdu(), ct)).ToHttpResult())
            .RequirePermission("pojazdy.odczyt");
}

public sealed class MetadaneListyPojazdowEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyPojazdow(), ct)).ToHttpResult())
            .RequirePermission("pojazdy.odczyt");
}

/// <summary>Kolumny ewidencji przebiegu z zastosowanym układem.</summary>
public sealed class MetadanePrzebieguEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/przebieg/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadanePrzebiegu(), ct)).ToHttpResult())
            .RequirePermission("pojazdy.odczyt");
}

/// <summary>Korekty VAT od zakupu samochodu po zmianie sposobu używania albo sprzedaży (art. 90b ustawy o VAT): kwota, część ujęta i do ujęcia.</summary>
public sealed class KorektyVatPojazduEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("pojazdy/{id:guid}/korekty-vat", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzKorektyVatPojazdu(id), ct)).ToHttpResult())
            .Produces<KorektyVatPojazduDto>()
            .RequirePermission("pojazdy.odczyt");
}

/// <summary>Dopisuje korektę miesiąca do ewidencji zakupu VAT (pole K_44).</summary>
public sealed class UjmijKorekteVatPojazduEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("pojazdy/{id:guid}/korekty-vat", async (Guid id, KorektaVatPojazduDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UjmijKorekteVatPojazdu(id, body.Miesiac), ct)).ToHttpResult())
            .Produces<KorektyVatPojazduDto>()
            .RequirePermission("vat.edycja");
}
