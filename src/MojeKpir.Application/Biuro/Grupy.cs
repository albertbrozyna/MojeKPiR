using MojeKpir.Application.Abstractions.Persistence;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Biuro;

public sealed record GrupaBiuraDto(Guid Id, string Nazwa, string? Opis, IReadOnlyList<Guid> Czlonkowie) : IAuditSubject
{
    string IAuditSubject.ResourceType => "grupa-biura";

    string IAuditSubject.ResourceId => Id.ToString();
}

[RequiresOfficePermission(BiuroUprawnienia.GrupyOdczyt)]
public sealed record ListaGrupBiura(Guid BiuroId) : IQuery<IReadOnlyList<GrupaBiuraDto>>, IBiuroScoped;

internal sealed class ListaGrupBiuraHandler(IGrupaBiuraRepository groups, ICzlonekBiuraRepository members)
    : IRequestHandler<ListaGrupBiura, Result<IReadOnlyList<GrupaBiuraDto>>>
{
    public async Task<Result<IReadOnlyList<GrupaBiuraDto>>> Handle(ListaGrupBiura request, CancellationToken cancellationToken)
    {
        var biuro = new BiuroId(request.BiuroId);
        var all = await members.ListAsync(biuro, cancellationToken).ConfigureAwait(false);
        var list = (await groups.ListAsync(biuro, cancellationToken).ConfigureAwait(false))
            .Select(g => new GrupaBiuraDto(g.Id.Value, g.Nazwa, g.Opis, [.. all.Where(m => m.Grupy.Contains(g.Id.Value)).Select(m => m.UserId.Value)]))
            .ToList();
        return Result<IReadOnlyList<GrupaBiuraDto>>.Success(list);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.GrupyZarzadzaj)]
public sealed record UtworzGrupeBiura(Guid BiuroId, string Nazwa, string? Opis) : ICommand<GrupaBiuraDto>, IBiuroScoped;

public sealed class UtworzGrupeBiuraValidator : AbstractValidator<UtworzGrupeBiura>
{
    public UtworzGrupeBiuraValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(GrupaBiura.MaksymalnaDlugoscNazwy);
        RuleFor(x => x.Opis).MaximumLength(500);
    }
}

internal sealed class UtworzGrupeBiuraHandler(IGrupaBiuraRepository groups, IIdGenerator ids) : IRequestHandler<UtworzGrupeBiura, Result<GrupaBiuraDto>>
{
    public async Task<Result<GrupaBiuraDto>> Handle(UtworzGrupeBiura request, CancellationToken cancellationToken)
    {
        var biuro = new BiuroId(request.BiuroId);
        if ((await groups.ListAsync(biuro, cancellationToken).ConfigureAwait(false)).Any(g => string.Equals(g.Nazwa, request.Nazwa.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict("grupa.nazwa_zajeta", "Grupa o takiej nazwie już istnieje.");
        }

        var grupa = GrupaBiura.Utworz(new GrupaBiuraId(ids.NewId()), biuro, request.Nazwa, request.Opis);
        if (grupa.IsFailure)
        {
            return grupa.Error;
        }

        groups.Add(grupa.Value);
        return new GrupaBiuraDto(grupa.Value.Id.Value, grupa.Value.Nazwa, grupa.Value.Opis, []);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.GrupyZarzadzaj)]
public sealed record ZmienGrupeBiura(Guid BiuroId, Guid GrupaId, string Nazwa, string? Opis) : ICommand<GrupaBiuraDto>, IBiuroScoped;

public sealed class ZmienGrupeBiuraValidator : AbstractValidator<ZmienGrupeBiura>
{
    public ZmienGrupeBiuraValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(GrupaBiura.MaksymalnaDlugoscNazwy);
        RuleFor(x => x.Opis).MaximumLength(500);
    }
}

internal sealed class ZmienGrupeBiuraHandler(IGrupaBiuraRepository groups) : IRequestHandler<ZmienGrupeBiura, Result<GrupaBiuraDto>>
{
    public async Task<Result<GrupaBiuraDto>> Handle(ZmienGrupeBiura request, CancellationToken cancellationToken)
    {
        var grupa = await groups.GetAsync(new BiuroId(request.BiuroId), new GrupaBiuraId(request.GrupaId), cancellationToken).ConfigureAwait(false);
        if (grupa is null)
        {
            return BiuroErrors.GrupaNieZnaleziona;
        }

        var result = grupa.Zmien(request.Nazwa, request.Opis);
        return result.IsFailure ? result.Error : new GrupaBiuraDto(grupa.Id.Value, grupa.Nazwa, grupa.Opis, []);
    }
}

/// <summary>Usunięcie grupy odbiera jej wpisy w macierzy dostępu (dostęp grupy wygasa natychmiast) i usuwa ją z członków.</summary>
[RequiresOfficePermission(BiuroUprawnienia.GrupyZarzadzaj)]
public sealed record UsunGrupeBiura(Guid BiuroId, Guid GrupaId) : ICommand, IBiuroScoped;

internal sealed class UsunGrupeBiuraHandler(IGrupaBiuraRepository groups, ICzlonekBiuraRepository members, IDostepKlientaRepository grants) : IRequestHandler<UsunGrupeBiura, Result>
{
    public async Task<Result> Handle(UsunGrupeBiura request, CancellationToken cancellationToken)
    {
        var biuro = new BiuroId(request.BiuroId);
        var grupa = await groups.GetAsync(biuro, new GrupaBiuraId(request.GrupaId), cancellationToken).ConfigureAwait(false);
        if (grupa is null)
        {
            return BiuroErrors.GrupaNieZnaleziona;
        }

        foreach (var m in (await members.ListAsync(biuro, cancellationToken).ConfigureAwait(false)).Where(m => m.Grupy.Contains(grupa.Id.Value)))
        {
            m.UsunZGrupy(grupa.Id);
        }

        foreach (var d in (await grants.ListByBiuroAsync(biuro, cancellationToken).ConfigureAwait(false)).Where(d => d.PodmiotTyp == TypPodmiotuDostepu.Grupa && d.PodmiotId == grupa.Id.Value))
        {
            grants.Remove(d);
        }

        groups.Remove(grupa);
        return Result.Success();
    }
}

/// <summary>Ustawia pełny skład grupy (zmiana ról w grupie przez macierz działa od razu na wszystkich jej członków).</summary>
[RequiresOfficePermission(BiuroUprawnienia.GrupyZarzadzaj)]
public sealed record UstawCzlonkowGrupyBiura(Guid BiuroId, Guid GrupaId, IReadOnlyList<Guid> UserIds) : ICommand<GrupaBiuraDto>, IBiuroScoped;

public sealed class UstawCzlonkowGrupyBiuraValidator : AbstractValidator<UstawCzlonkowGrupyBiura>
{
    public UstawCzlonkowGrupyBiuraValidator() => RuleFor(x => x.UserIds).NotNull().Must(l => l is null || l.Count <= 200).WithMessage("Najwyżej 200 członków grupy.");
}

internal sealed class UstawCzlonkowGrupyBiuraHandler(IGrupaBiuraRepository groups, ICzlonekBiuraRepository members)
    : IRequestHandler<UstawCzlonkowGrupyBiura, Result<GrupaBiuraDto>>
{
    public async Task<Result<GrupaBiuraDto>> Handle(UstawCzlonkowGrupyBiura request, CancellationToken cancellationToken)
    {
        var biuro = new BiuroId(request.BiuroId);
        var grupa = await groups.GetAsync(biuro, new GrupaBiuraId(request.GrupaId), cancellationToken).ConfigureAwait(false);
        if (grupa is null)
        {
            return BiuroErrors.GrupaNieZnaleziona;
        }

        var all = await members.ListAsync(biuro, cancellationToken).ConfigureAwait(false);
        var wanted = request.UserIds.Distinct().ToHashSet();
        if (!wanted.All(u => all.Any(m => m.UserId.Value == u)))
        {
            return BiuroErrors.CzlonekNieZnaleziony;
        }

        foreach (var m in all)
        {
            var inGroup = m.Grupy.Contains(grupa.Id.Value);
            if (wanted.Contains(m.UserId.Value) && !inGroup)
            {
                m.UstawGrupy([.. m.Grupy.Select(g => new GrupaBiuraId(g)), grupa.Id]);
            }
            else if (!wanted.Contains(m.UserId.Value) && inGroup)
            {
                m.UsunZGrupy(grupa.Id);
            }
        }

        return new GrupaBiuraDto(grupa.Id.Value, grupa.Nazwa, grupa.Opis, [.. wanted]);
    }
}
