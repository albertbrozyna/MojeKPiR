using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Wyciagi.Parowanie;

namespace MojeKpir.Api.Wyciagi;

public sealed class GetBankTransactionListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/transakcje/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyTransakcji(), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class GetBankTransactionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/transakcje/{id:guid}", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzTransakcjeBankowa(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var context = new ActionContext((await permissions.GetAsync(ct))?.Codes ?? new HashSet<string>());
                return Results.Ok(new ResourceResponse<TransakcjaParowaniaDto>(wynik.Value, await actions.ForAsync(wynik.Value, context, ct)));
            })
            .RequirePermission("wyciagi.odczyt");
}

public sealed class GetMatchProposalsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/transakcje/{id:guid}/propozycje", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PropozycjeDopasowania(id), ct)).ToHttpResult())
            .RequirePermission("wyciagi.dopasuj");
}

public sealed record AkceptacjaPropozycji(string? Klucz);

public sealed class AcceptMatchProposalEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wyciagi/transakcje/{id:guid}/akceptuj", async (Guid id, AkceptacjaPropozycji body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZaakceptujDopasowanie(id, body.Klucz), ct)).ToHttpResult())
            .RequirePermission("wyciagi.dopasuj");
}

public sealed class MatchTransactionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wyciagi/transakcje/{id:guid}/dopasuj", async (Guid id, DopasowanieDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DopasujRecznie(id, body), ct)).ToHttpResult())
            .RequirePermission("wyciagi.dopasuj");
}

public sealed record PominiecieTransakcji(string? Powod);

public sealed class IgnoreTransactionEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wyciagi/transakcje/{id:guid}/ignoruj", async (Guid id, PominiecieTransakcji body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZignorujTransakcje(id, body.Powod), ct)).ToHttpResult())
            .RequirePermission("wyciagi.dopasuj");
}

public sealed class UndoTransactionMatchEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapDelete("wyciagi/transakcje/{id:guid}/dopasowanie", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CofnijDopasowanie(id), ct)).ToHttpResult())
            .RequirePermission("wyciagi.dopasuj");
}

public sealed class MatchUnambiguousTransactionsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("wyciagi/parowanie/jednoznaczne", async (DopasujJednoznaczne body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(body, ct)).ToHttpResult())
            .RequirePermission("wyciagi.dopasuj");
}

public sealed class GetMatchFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/parowanie/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneDopasowania(), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class GetMatchSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/parowanie/ustawienia", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzUstawieniaParowania(), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class GetMatchSettingsFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("wyciagi/parowanie/ustawienia/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneUstawienParowania(), ct)).ToHttpResult())
            .RequirePermission("wyciagi.odczyt");
}

public sealed class SaveMatchSettingsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("wyciagi/parowanie/ustawienia", async (UstawieniaParowaniaDane body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZapiszUstawieniaParowania(body), ct)).ToHttpResult())
            .RequirePermission("wyciagi.dopasuj");
}
