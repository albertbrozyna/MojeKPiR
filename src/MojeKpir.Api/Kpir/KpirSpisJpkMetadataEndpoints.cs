using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Application.Tenancy.Abstractions;
using ActionContext = MojeKpir.Application.Abstractions.Actions.ActionContext;

namespace MojeKpir.Api.Kpir;

/// <summary>Metadane formularza spisu z natury (nagłówek + pozycja) wg słowników na dzień spisu, z układami interfejsu (ADR-044, ADR-062).</summary>
public sealed class SpisFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/spisy/metadane-formularza", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaSpisuKpir(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Metadane listy spisów roku z układem.</summary>
public sealed class SpisyListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/spisy/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListySpisowKpir(), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Przyczyny sporządzenia spisu (§ 20) obowiązujące w dniu — słownik z danych reguł.</summary>
public sealed class PrzyczynySpisuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/spisy/przyczyny", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PrzyczynySpisuKpir(naDzien), ct)).ToHttpResult())
            .RequirePermission("kpir.odczyt");
}

/// <summary>Metadane formularza generowania JPK_PKPIR z układem.</summary>
public sealed class JpkGenerowanieMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/jpk/metadane-generowania", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneGenerowaniaJpkPkpir(), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}

/// <summary>Metadane listy plików JPK z układem.</summary>
public sealed class JpkListMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/jpk/metadane-listy", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneListyPlikowJpk(), ct)).ToHttpResult())
            .RequirePermission("jpk.odczyt");
}

/// <summary>Akcje dostępne dla spisu wg stanu i uprawnień (<c>_actions</c> z rejestru — konfigurowalne, ADR-047); odpowiedź <c>GET kpir/spisy/{id}</c> pozostaje bez zmian.</summary>
public sealed class AkcjeSpisuEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/spisy/{id:guid}/akcje", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new PobierzSpisZNatury(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                return Results.Ok(new ResourceResponse<SpisZNaturyDto>(wynik.Value, await actions.ForAsync(wynik.Value, new ActionContext(efektywne?.Codes ?? new HashSet<string>()), ct)));
            })
            .RequirePermission("kpir.odczyt");
}

/// <summary>Akcje dostępne dla pliku JPK wg stanu i uprawnień.</summary>
public sealed class AkcjePlikuJpkEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("kpir/jpk/{id:guid}/akcje", async (Guid id, IDispatcher dispatcher, IActionCatalog actions, ICurrentPermissions permissions, CancellationToken ct) =>
            {
                var wynik = await dispatcher.Send(new MojeKpir.Application.Jpk.PobierzPlikJpk(id), ct);
                if (wynik.IsFailure)
                {
                    return wynik.ToHttpResult();
                }

                var efektywne = await permissions.GetAsync(ct);
                return Results.Ok(new ResourceResponse<MojeKpir.Application.Jpk.PlikJpkDto>(
                    wynik.Value, await actions.ForAsync(wynik.Value, new ActionContext(efektywne?.Codes ?? new HashSet<string>()), ct)));
            })
            .RequirePermission("jpk.odczyt");
}
