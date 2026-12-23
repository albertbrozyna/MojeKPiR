using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Pit;

// ---------- Odliczenia ----------

public sealed record OdliczeniePitDto(Guid Id, int Rok, string Rodzaj, decimal Kwota, int? OdMiesiaca, int? RokStraty, string? Opis)
{
    internal static OdliczeniePitDto Z(OdliczeniePit o) => new(o.Id.Value, o.Rok, o.Rodzaj, o.Kwota, o.OdMiesiaca, o.RokStraty, o.Opis);
}

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record ListaOdliczenPit(int? Rok) : IQuery<CursorPage<OdliczeniePitDto>>, ITenantScoped;

internal sealed class ListaOdliczenPitHandler(IPitRepository pit) : IRequestHandler<ListaOdliczenPit, Result<CursorPage<OdliczeniePitDto>>>
{
    public async Task<Result<CursorPage<OdliczeniePitDto>>> Handle(ListaOdliczenPit request, CancellationToken cancellationToken) =>
        new CursorPage<OdliczeniePitDto>(
            [.. (await pit.OdliczeniaAsync(cancellationToken).ConfigureAwait(false)).Where(o => request.Rok is null || o.Rok == request.Rok).Reverse().Select(OdliczeniePitDto.Z)], null);
}

/// <summary>Strata z lat ubiegłych; <see cref="LimitWRoku"/> — ile wolno jeszcze odliczyć w bieżącym roku.</summary>
public sealed record StrataPitDto(int Rok, decimal Kwota, decimal Odliczono, decimal Pozostalo, decimal LimitWRoku, int OstatniRok);

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record ListaStratPit : IQuery<CursorPage<StrataPitDto>>, ITenantScoped;

internal sealed class ListaStratPitHandler(LiczeniePit liczenie, IRuleSetResolver reguly, IBusinessCalendar kalendarz) : IRequestHandler<ListaStratPit, Result<CursorPage<StrataPitDto>>>
{
    public async Task<Result<CursorPage<StrataPitDto>>> Handle(ListaStratPit request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var zasady = (await reguly.ForAsync(dzis, cancellationToken).ConfigureAwait(false)).Get(PitRuleKeys.Straty);
        var straty = await liczenie.StratyAsync(dzis.Year, cancellationToken).ConfigureAwait(false);
        if (zasady.IsFailure || straty.IsFailure)
        {
            return zasady.IsFailure ? zasady.Error : straty.Error;
        }

        return new CursorPage<StrataPitDto>(
            [
                .. straty.Value.Reverse().Select(s => new StrataPitDto(
                    s.Rok, s.Kwota, s.Kwota - s.Pozostalo, s.Pozostalo, s.LimitRoku(dzis.Year, zasady.Value) - Math.Min(s.Odliczono.GetValueOrDefault(dzis.Year), s.LimitRoku(dzis.Year, zasady.Value)),
                    s.Rok + zasady.Value.Lata)),
            ],
            null);
    }
}

/// <summary>Odliczenie w roku. <paramref name="OdMiesiaca"/> puste — dopiero w rozliczeniu rocznym.</summary>
public sealed record OdliczeniePitDane(int Rok, string Rodzaj, decimal Kwota, int? OdMiesiaca = null, int? RokStraty = null, string? Opis = null);

[RequiresPermission("pit.edycja")]
[AllowApiKey]
public sealed record DodajOdliczeniePit(OdliczeniePitDane Dane) : ICommand<OdliczeniePitDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => "pit-odliczenie";

    string IAuditSubject.ResourceId => $"{Dane.Rok}/{Dane.Rodzaj}";
}

public sealed class DodajOdliczeniePitValidator : AbstractValidator<DodajOdliczeniePit>
{
    public DodajOdliczeniePitValidator(IEnumerable<IRodzajOdliczeniaPit> rodzaje)
    {
        RuleFor(x => x.Dane.Rok).InclusiveBetween(2000, 2200).OverridePropertyName("rok");
        RuleFor(x => x.Dane.Rodzaj).Must(r => rodzaje.Any(x => x.Kod == r)).OverridePropertyName("rodzaj").WithMessage("Nieznany rodzaj odliczenia.");
    }
}

internal sealed class DodajOdliczeniePitHandler(
    IPitRepository pit, LiczeniePit liczenie, IRuleSetResolver reguly, IEnumerable<IRodzajOdliczeniaPit> rodzaje, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<DodajOdliczeniePit, Result<OdliczeniePitDto>>
{
    public async Task<Result<OdliczeniePitDto>> Handle(DodajOdliczeniePit request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        if (await liczenie.FormaAsync(d.Rok, cancellationToken).ConfigureAwait(false) is not { } forma)
        {
            return LiczeniePit.BrakFormy;
        }

        var rodzaj = rodzaje.First(r => r.Kod == d.Rodzaj);
        decimal? limit = null;
        if (rodzaj.DotyczyStraty)
        {
            var zasady = (await reguly.ForAsync(new DateOnly(d.Rok, 12, 31), cancellationToken).ConfigureAwait(false)).Get(PitRuleKeys.Straty);
            var straty = await liczenie.StratyAsync(d.Rok, cancellationToken).ConfigureAwait(false);
            if (zasady.IsFailure || straty.IsFailure)
            {
                return zasady.IsFailure ? zasady.Error : straty.Error;
            }

            if (straty.Value.FirstOrDefault(s => s.Rok == d.RokStraty) is { } strata)
            {
                limit = strata.LimitRoku(d.Rok, zasady.Value) - strata.Odliczono.GetValueOrDefault(d.Rok);
            }
        }

        var o = OdliczeniePit.Utworz(new OdliczeniePitId(ids.NewId()), tenantId, d.Rok, rodzaj, forma, d.Kwota, d.OdMiesiaca, d.RokStraty, limit, d.Opis);
        if (o.IsFailure)
        {
            return o.Error;
        }

        pit.Add(o.Value);
        return OdliczeniePitDto.Z(o.Value);
    }
}

[RequiresPermission("pit.edycja")]
public sealed record UsunOdliczeniePit(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "pit-odliczenie";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunOdliczeniePitHandler(IPitRepository pit) : IRequestHandler<UsunOdliczeniePit, Result>
{
    public async Task<Result> Handle(UsunOdliczeniePit request, CancellationToken cancellationToken)
    {
        if ((await pit.OdliczeniaAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(o => o.Id.Value == request.Id) is not { } o)
        {
            return Error.NotFound("pit.odliczenie_nie_istnieje", "Odliczenie nie istnieje.");
        }

        pit.Remove(o);
        return Result.Success();
    }
}

// ---------- Wpłaty ----------

public sealed record WplataPitDto(Guid Id, DateOnly Data, string Okres, decimal Kwota, string? Opis)
{
    internal static WplataPitDto Z(WplataPit w) => new(w.Id.Value, w.Data, w.Okres, w.Kwota, w.Opis);
}

/// <summary>Wpłaty wg roku podatkowego, którego dotyczą.</summary>
[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record ListaWplatPit(int? Rok) : IQuery<CursorPage<WplataPitDto>>, ITenantScoped;

internal sealed class ListaWplatPitHandler(IPitRepository pit) : IRequestHandler<ListaWplatPit, Result<CursorPage<WplataPitDto>>>
{
    public async Task<Result<CursorPage<WplataPitDto>>> Handle(ListaWplatPit request, CancellationToken cancellationToken) =>
        new CursorPage<WplataPitDto>(
            [.. (await pit.WplatyAsync(cancellationToken).ConfigureAwait(false)).Where(w => request.Rok is null || w.Rok == request.Rok).Reverse().Select(WplataPitDto.Z)], null);
}

/// <summary><paramref name="Okres"/>: <c>RRRR-MM</c> lub <c>RRRR-Qn</c> (zaliczka) albo <c>RRRR</c> (dopłata z zeznania).</summary>
public sealed record WplataPitDane(DateOnly Data, string Okres, decimal Kwota, string? Opis = null);

[RequiresPermission("pit.edycja")]
[AllowApiKey]
public sealed record ZarejestrujWplatePit(WplataPitDane Dane) : ICommand<WplataPitDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => "pit-wplata";

    string IAuditSubject.ResourceId => Dane.Okres;
}

public sealed class ZarejestrujWplatePitValidator : AbstractValidator<ZarejestrujWplatePit>
{
    public ZarejestrujWplatePitValidator()
    {
        RuleFor(x => x.Dane.Okres).Must(o => LiczeniePit.Parsuj(o) is not null).OverridePropertyName("okres").WithMessage("Okres w postaci RRRR-MM, RRRR-Qn albo RRRR.");
        RuleFor(x => x.Dane.Data).Must(d => d.Year is >= 2000 and <= 2200).OverridePropertyName("data").WithMessage("Podaj datę z lat 2000–2200.");
    }
}

internal sealed class ZarejestrujWplatePitHandler(IPitRepository pit, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZarejestrujWplatePit, Result<WplataPitDto>>
{
    public Task<Result<WplataPitDto>> Handle(ZarejestrujWplatePit request, CancellationToken cancellationToken) => Task.FromResult(Zapisz(request.Dane));

    private Result<WplataPitDto> Zapisz(WplataPitDane d)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var w = WplataPit.Utworz(new WplataPitId(ids.NewId()), tenantId, d.Data, LiczeniePit.Parsuj(d.Okres)!.Value, d.Kwota, d.Opis, kalendarz.Today(), time.GetUtcNow());
        if (w.IsFailure)
        {
            return w.Error;
        }

        pit.Add(w.Value);
        return WplataPitDto.Z(w.Value);
    }
}

[RequiresPermission("pit.edycja")]
public sealed record UsunWplatePit(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "pit-wplata";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunWplatePitHandler(IPitRepository pit) : IRequestHandler<UsunWplatePit, Result>
{
    public async Task<Result> Handle(UsunWplatePit request, CancellationToken cancellationToken)
    {
        if ((await pit.WplatyAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault(w => w.Id.Value == request.Id) is not { } w)
        {
            return Error.NotFound("pit.wplata_nie_istnieje", "Wpłata nie istnieje.");
        }

        pit.Remove(w);
        return Result.Success();
    }
}
