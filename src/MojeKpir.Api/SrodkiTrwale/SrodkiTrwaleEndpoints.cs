using FromHeaderAttribute = Microsoft.AspNetCore.Mvc.FromHeaderAttribute;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Api.SrodkiTrwale;

/// <summary>Ewidencja środków trwałych oraz WNiP (art. 22n) z filtrem statusu.</summary>
public sealed class EwidencjaSrodkowTrwalychEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale", async (StatusSrodkaTrwalego? status, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new EwidencjaSrodkowTrwalych(status), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.odczyt");
}

public sealed class PrzyjmijSrodekTrwalyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("srodki-trwale", async (DaneSrodkaTrwalegoDto body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzyjmijSrodekTrwaly(body) { IdempotencyKey = key }, ct)).ToCreatedResult(s => $"/api/v1/srodki-trwale/{s.Id}"))
            .RequirePermission("srodki-trwale.edycja");
}

/// <summary>Karta środka z planem, odpisami, zmianami wartości, polami własnymi i akcjami (<c>_actions</c> z rejestru).</summary>
public sealed class PobierzSrodekTrwalyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzSrodekTrwaly(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                return Results.Ok(new ResourceResponse<SrodekTrwalyDto>(wynik.Value, await actions.ForAsync(wynik.Value, new ActionContext(efektywne?.Codes ?? new HashSet<string>()), ct)));
            })
            .RequirePermission("srodki-trwale.odczyt");
}

public sealed class ZmienSrodekTrwalyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("srodki-trwale/{id:guid}", async (Guid id, DaneSrodkaTrwalegoDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienSrodekTrwaly(id, body), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.edycja");
}

public sealed class UsunSrodekTrwalyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("srodki-trwale/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunSrodekTrwaly(id), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.edycja");
}

/// <summary>Plan amortyzacji środka (miesięcznie, z miesiącem księgowania i znacznikiem zaksięgowania).</summary>
public sealed class PlanSrodkaTrwalegoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale/{id:guid}/plan", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzSrodekTrwaly(id), ct);
                return wynik.IsFailure ? wynik.ToHttpResult() : Results.Ok(wynik.Value.Plan);
            })
            .RequirePermission("srodki-trwale.odczyt");
}

public sealed class ZwiekszWartoscSrodkaTrwalegoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("srodki-trwale/{id:guid}/zwieksz-wartosc", async (Guid id, ZwiekszenieWartosciDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZwiekszWartoscSrodkaTrwalego(id, body.Data, body.Kwota, body.Opis), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.edycja");
}

public sealed class LikwidacjaSrodkaTrwalegoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("srodki-trwale/{id:guid}/likwidacja", async (Guid id, ZbycieSrodkaDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZbyjSrodekTrwaly(id, body.Data, false, body.Opis, body.Przyczyna, body.NumerKsef), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.edycja");
}

public sealed class SprzedazSrodkaTrwalegoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("srodki-trwale/{id:guid}/sprzedaz", async (Guid id, ZbycieSrodkaDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZbyjSrodekTrwaly(id, body.Data, true, body.Opis, body.Przyczyna, body.NumerKsef), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.edycja");
}

/// <summary>Niezamortyzowana wartość zbytego środka jako koszt w księdze (bufor); ponowne wywołanie nie tworzy drugiego zapisu.</summary>
public sealed class KosztZbyciaSrodkaTrwalegoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("srodki-trwale/{id:guid}/koszt-zbycia", async (Guid id, KosztZbyciaDane? body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZaksiegujKosztZbycia(id, body?.PotwierdzamWarunki == true), ct)).ToHttpResult())
            .Produces<SrodekTrwalyDto>()
            .RequirePermission("srodki-trwale.edycja");
}

/// <summary>Naliczenie odpisów za miesiąc z zapisem zbiorczym w księdze (bufor); Idempotency-Key.</summary>
public sealed class NaliczOdpisyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("srodki-trwale/odpisy", async (NaliczenieOdpisowDto body, [FromHeader(Name = "Idempotency-Key")] string? key, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new NaliczOdpisyAmortyzacyjne(body.Rok, body.Miesiac) { IdempotencyKey = key }, ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.amortyzacja");
}

public sealed class PlanAmortyzacjiRokuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale/plan-amortyzacji", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PlanAmortyzacjiRoku(rok), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.odczyt");
}

/// <summary>Metody amortyzacji (warianty, oświadczenia, progi) obowiązujące w danym dniu.</summary>
public sealed class MetodyAmortyzacjiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale/metody", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetodyAmortyzacji(naDzien), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.odczyt");
}

public sealed class MetadaneSrodkaTrwalegoEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale/metadane", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaSrodkaTrwalego(naDzien), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.odczyt");
}

public sealed class MetadaneEwidencjiSrodkowEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("srodki-trwale/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneEwidencjiSrodkowTrwalych(), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.odczyt");
}

/// <summary>Wyszukiwanie w KŚT ze stawkami z Wykazu.</summary>
public sealed class SzukajKstEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kst", async (string? q, DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzukajKst(q, naDzien), ct)).ToHttpResult())
            .RequirePermission("srodki-trwale.odczyt");
}
