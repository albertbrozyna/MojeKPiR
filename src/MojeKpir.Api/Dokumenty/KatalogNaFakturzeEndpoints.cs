using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Dokumenty;

namespace MojeKpir.Api.Dokumenty;

/// <summary>Pozycje katalogu gotowe do wstawienia na fakturę; bez <c>q</c> — najczęściej używane.</summary>
public sealed class KatalogDoFakturyEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("katalog/na-fakture", async (
                string? q, string? metodaLiczenia, string? waluta, DateOnly? naDzien, int? limit, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new KatalogDoFaktury(q, metodaLiczenia, waluta, naDzien, limit), ct)).ToHttpResult())
            .RequirePermission("katalog.odczyt");
}

/// <summary>Wartości formularza katalogu z pozycji faktury (bez zapisu).</summary>
public sealed class SzkicPozycjiKataloguEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("katalog/z-pozycji-faktury", async (PozycjaDoKatalogu body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SzkicPozycjiKatalogu(body), ct)).ToHttpResult())
            .RequirePermission("katalog.edycja");
}
