using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;

namespace MojeKpir.Api.Kpir;

public sealed record ZatwierdzenieSpisuBody(DateOnly DataZakonczenia, DateOnly DataWyceny);

public sealed record ZamkniecieRokuBody(bool BezSpisu, decimal? WynagrodzeniaWNaturze);

/// <summary>Spisy z natury roku (§ 20 rozporządzenia): lista z wartością i statusem.</summary>
public sealed class ListaSpisowZNaturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/spisy", async (int rok, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaSpisowZNatury(rok), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class UtworzSpisZNaturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/spisy", async (DaneSpisuZNaturyDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzSpisZNatury(body), ct)).ToCreatedResult(s => $"/api/v1/kpir/spisy/{s.Id}"))
            .RequirePermission("kpir.spis");
}

/// <summary>Metody wyceny pozycji spisu (§ 22) obowiązujące w danym dniu — słownik formularza.</summary>
public sealed class MetodyWycenySpisuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/spisy/metody-wyceny", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetodyWycenySpisuKpir(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class PobierzSpisZNaturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/spisy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzSpisZNatury(id), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class ZmienSpisZNaturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("kpir/spisy/{id:guid}", async (Guid id, DaneSpisuZNaturyDto body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienSpisZNatury(id, body), ct)).ToHttpResult())
            .RequirePermission("kpir.spis");
}

public sealed class UsunSpisZNaturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("kpir/spisy/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunSpisZNatury(id), ct)).ToHttpResult())
            .RequirePermission("kpir.spis");
}

public sealed class ZatwierdzSpisZNaturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/spisy/{id:guid}/zatwierdz", async (Guid id, ZatwierdzenieSpisuBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZatwierdzSpisZNatury(id, body.DataZakonczenia, body.DataWyceny), ct)).ToHttpResult())
            .RequirePermission("kpir.spis");
}

public sealed class OtworzSpisZNaturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/spisy/{id:guid}/otworz", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new OtworzSpisZNatury(id), ct)).ToHttpResult())
            .RequirePermission("kpir.spis");
}

/// <summary>Wpisanie wartości zatwierdzonego spisu do księgi (zapis w buforze) — § 22 ust. 6.</summary>
public sealed class WpiszSpisDoKsiegiEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/spisy/{id:guid}/wpisz-do-ksiegi", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WpiszSpisDoKsiegi(id), ct)).ToCreatedResult(w => $"/api/v1/kpir/wpisy/{w.Id}"))
            .RequirePermission("kpir.spis");
}

/// <summary>Dochód roczny wg objaśnienia 22 wzoru księgi.</summary>
public sealed class DochodRocznyKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/dochod", async (int rok, decimal? wynagrodzeniaWNaturze, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DochodRocznyKpirQuery(rok, wynagrodzeniaWNaturze), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Wskaźnik kosztów ubocznych zakupu wg objaśnienia 21 wzoru księgi.</summary>
public sealed class WskaznikKosztowUbocznychKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/wskaznik-kosztow-ubocznych", async (int rok, int? doMiesiaca, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new WskaznikKosztowUbocznychKpir(rok, doMiesiaca), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

public sealed class ZamknijRokKpirEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("kpir/lata/{rok:int}/zamknij", async (int rok, ZamkniecieRokuBody body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZamknijRokKpir(rok, body.BezSpisu, body.WynagrodzeniaWNaturze), ct)).ToHttpResult())
            .RequirePermission("kpir.okresy");
}
