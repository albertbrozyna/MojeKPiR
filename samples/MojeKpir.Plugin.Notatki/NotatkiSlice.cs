using System.Text.Json;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using MojeKpir.Api.Endpoints;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Extensions.Data;

namespace MojeKpir.Plugin.Notatki;

public static class NotatkiLimity
{
    public const int Tytul = 120;
    public const int Tresc = 4000;
    public static readonly string[] Priorytety = ["niski", "normalny", "wysoki"];
}

/// <summary>Dane notatki zapisywane w magazynie dodatków (dokument JSON — bez migracji bazy).</summary>
public sealed record NotatkiDane(string Tytul, string? Tresc, string Priorytet, DateOnly? Termin, bool Wazna);

/// <summary>Notatka w API: dane płasko + identyfikator i wersja (formularz odsyła wersję przy zapisie — optymistyczna współbieżność).</summary>
public sealed record NotatkiDto(Guid Id, int Wersja, string Tytul, string? Tresc, string Priorytet, DateOnly? Termin, bool Wazna, DateTimeOffset Utworzono);

public sealed record NotatkiStrona(IReadOnlyList<NotatkiDto> Items, string? NextCursor);

internal static class NotatkiMagazyn
{
    public const string Kolekcja = "notatki";

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static IAddonRecords Rekordy(this IAddonDataStore store) => store.Collection(NotatkiModule.Id, Kolekcja);

    public static NotatkiDto Dto(AddonRecord r)
    {
        var d = r.Data.Deserialize<NotatkiDane>(Json)!;
        return new NotatkiDto(r.Id, r.Version, d.Tytul, d.Tresc, d.Priorytet, d.Termin, d.Wazna, r.CreatedAt);
    }

    public static JsonElement Element(NotatkiDane dane) => JsonSerializer.SerializeToElement(dane, Json);

    public static readonly Error NieZnaleziono = Error.NotFound("notatki.nie_znaleziono", "Notatka nie istnieje.");
}

// Żądania dodatku przechodzą przez te same behaviory co rdzeń: kontekst firmy (ITenantScoped), uprawnienie, walidacja, transakcja i audyt (komendy).
[RequiresPermission("notatki.odczyt")]
public sealed record ListaNotatek(string? Cursor) : IQuery<NotatkiStrona>, ITenantScoped;

[RequiresPermission("notatki.odczyt")]
public sealed record PobierzNotatke(Guid Id) : IQuery<NotatkiDto>, ITenantScoped;

[RequiresPermission("notatki.edytuj")]
public sealed record UtworzNotatke(NotatkiDane Dane) : ICommand<NotatkiDto>, ITenantScoped;

[RequiresPermission("notatki.edytuj")]
public sealed record ZmienNotatke(Guid Id, int Wersja, NotatkiDane Dane) : ICommand<NotatkiDto>, ITenantScoped, IAuditSubject
{
    public string ResourceType => "notatki";

    public string ResourceId => Id.ToString();
}

[RequiresPermission("notatki.edytuj")]
public sealed record UsunNotatke(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    public string ResourceType => "notatki";

    public string ResourceId => Id.ToString();
}

public sealed class NotatkiDaneValidator : AbstractValidator<NotatkiDane>
{
    public NotatkiDaneValidator()
    {
        RuleFor(x => x.Tytul).NotEmpty().MaximumLength(NotatkiLimity.Tytul);
        RuleFor(x => x.Tresc).MaximumLength(NotatkiLimity.Tresc);
        RuleFor(x => x.Priorytet).Must(p => NotatkiLimity.Priorytety.Contains(p)).WithErrorCode("notatki.priorytet");
    }
}

public sealed class UtworzNotatkeValidator : AbstractValidator<UtworzNotatke>
{
    public UtworzNotatkeValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new NotatkiDaneValidator());
}

public sealed class ZmienNotatkeValidator : AbstractValidator<ZmienNotatke>
{
    public ZmienNotatkeValidator()
    {
        RuleFor(x => x.Wersja).GreaterThan(0);
        RuleFor(x => x.Dane).NotNull().SetValidator(new NotatkiDaneValidator());
    }
}

internal sealed class ListaNotatekHandler(IAddonDataStore store) : IRequestHandler<ListaNotatek, Result<NotatkiStrona>>
{
    public async Task<Result<NotatkiStrona>> Handle(ListaNotatek request, CancellationToken cancellationToken)
    {
        var strona = await store.Rekordy().ListAsync(50, request.Cursor, cancellationToken).ConfigureAwait(false);
        return new NotatkiStrona([.. strona.Items.Select(NotatkiMagazyn.Dto)], strona.NextCursor);
    }
}

internal sealed class PobierzNotatkeHandler(IAddonDataStore store) : IRequestHandler<PobierzNotatke, Result<NotatkiDto>>
{
    public async Task<Result<NotatkiDto>> Handle(PobierzNotatke request, CancellationToken cancellationToken) =>
        await store.Rekordy().GetAsync(request.Id, cancellationToken).ConfigureAwait(false) is { } r ? NotatkiMagazyn.Dto(r) : NotatkiMagazyn.NieZnaleziono;
}

internal sealed class UtworzNotatkeHandler(IAddonDataStore store) : IRequestHandler<UtworzNotatke, Result<NotatkiDto>>
{
    public Task<Result<NotatkiDto>> Handle(UtworzNotatke request, CancellationToken cancellationToken) =>
        Task.FromResult<Result<NotatkiDto>>(NotatkiMagazyn.Dto(store.Rekordy().Add(NotatkiMagazyn.Element(request.Dane))));
}

internal sealed class ZmienNotatkeHandler(IAddonDataStore store) : IRequestHandler<ZmienNotatke, Result<NotatkiDto>>
{
    public async Task<Result<NotatkiDto>> Handle(ZmienNotatke request, CancellationToken cancellationToken)
    {
        var (status, rekord) = await store.Rekordy().UpdateAsync(request.Id, request.Wersja, NotatkiMagazyn.Element(request.Dane), cancellationToken).ConfigureAwait(false);
        return status switch
        {
            AddonWriteStatus.Ok => NotatkiMagazyn.Dto(rekord!),
            AddonWriteStatus.Conflict => Error.Conflict("notatki.konflikt_wersji", "Notatkę zmienił ktoś inny — odśwież i spróbuj ponownie."),
            _ => NotatkiMagazyn.NieZnaleziono,
        };
    }
}

internal sealed class UsunNotatkeHandler(IAddonDataStore store) : IRequestHandler<UsunNotatke, Result>
{
    public async Task<Result> Handle(UsunNotatke request, CancellationToken cancellationToken) =>
        await store.Rekordy().RemoveAsync(request.Id, cancellationToken).ConfigureAwait(false) == AddonWriteStatus.Ok
            ? Result.Success()
            : NotatkiMagazyn.NieZnaleziono;
}

/// <summary>Treść żądania zapisu: pola formularza + wersja (przy zmianie).</summary>
public sealed record NotatkiRequest(string Tytul, string? Tresc, string? Priorytet, DateOnly? Termin, bool? Wazna, int? Wersja)
{
    public NotatkiDane Dane() => new(Tytul, Tresc, Priorytet ?? "normalny", Termin, Wazna ?? false);
}

public sealed class NotatkiEndpoints : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("notatki", async (string? cursor, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ListaNotatek(cursor), ct)).ToHttpResult())
            .RequirePermission("notatki.odczyt");
        app.MapGet("notatki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new PobierzNotatke(id), ct)).ToHttpResult())
            .RequirePermission("notatki.odczyt");
        app.MapPost("notatki", async (NotatkiRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UtworzNotatke(body.Dane()), ct)).ToCreatedResult(n => $"/api/v1/notatki/{n.Id}"))
            .RequirePermission("notatki.edytuj");
        app.MapPut("notatki/{id:guid}", async (Guid id, NotatkiRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ZmienNotatke(id, body.Wersja ?? 0, body.Dane()), ct)).ToHttpResult())
            .RequirePermission("notatki.edytuj");
        app.MapDelete("notatki/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new UsunNotatke(id), ct)).ToHttpResult(StatusCodes.Status204NoContent))
            .RequirePermission("notatki.edytuj");
    }
}
