using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Firmy;
using MojeKpir.Domain.Firmy;

namespace MojeKpir.Api.Firmy;

public sealed record UstawienieRequest(DateOnly OdDnia, string? Wartosc);

public sealed class GetFirmaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma", async (IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new PobierzFirme(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class PutFirmaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPut("firma", async (UzupelnijDaneFirmyDane body, IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new UzupelnijDaneFirmy(body), ct)).ToHttpResult())
            .RequirePermission("firma.edycja");
}

public sealed class GetUstawieniaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/ustawienia-podatkowe", async (DateOnly? naDzien, IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new UstawieniaNaDzien(naDzien), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class GetUstawieniaHistoriaEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/ustawienia-podatkowe/historia", async (RodzajUstawienia? rodzaj, IDispatcher dispatcher, CancellationToken ct) =>
            (await dispatcher.Send(new HistoriaUstawien(rodzaj), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

/// <summary>Jedna klasa rejestruje trasy zmiany ustawień (każda = jeden rodzaj osi czasu).</summary>
public sealed class SetUstawienieEndpoints : IEndpoint
{
    private static readonly (string Trasa, RodzajUstawienia Rodzaj)[] Trasy =
    [
        ("forma-opodatkowania", RodzajUstawienia.FormaOpodatkowania),
        ("status-vat", RodzajUstawienia.StatusVat),
        ("okres-vat", RodzajUstawienia.OkresVat),
        ("kasowy-vat", RodzajUstawienia.KasowyVat),
        ("okres-zaliczek-pit", RodzajUstawienia.OkresZaliczekPit),
        ("metoda-kosztow", RodzajUstawienia.MetodaKosztow),
        ("stawka-ryczaltu", RodzajUstawienia.StawkaRyczaltu),
        ("rejestracja-vat-ue", RodzajUstawienia.RejestracjaVatUe),
    ];

    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        foreach (var (trasa, rodzaj) in Trasy)
        {
            app.MapPost($"firma/ustawienia-podatkowe/{trasa}", async (UstawienieRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UstawUstawienieFirmy(rodzaj, body.OdDnia, body.Wartosc), ct)).ToHttpResult())
                .RequirePermission("firma.ustawienia-podatkowe");
        }
    }
}

public sealed class GetFirmaFormMetadataEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/metadane-formularza", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MetadaneFormularzaFirmyZapytanie(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}

public sealed class GetUstawieniaSlownikEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapGet("firma/ustawienia-podatkowe/slownik", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SlownikUstawien(), ct)).ToHttpResult())
            .RequirePermission("firma.odczyt");
}
