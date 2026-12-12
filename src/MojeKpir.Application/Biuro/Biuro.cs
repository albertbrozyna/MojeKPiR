using MojeKpir.Application.Abstractions.Persistence;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Biuro;

public sealed record BiuroDto(Guid Id, string Nazwa, string Rola, DateTimeOffset UtworzonoO) : IAuditSubject
{
    string IAuditSubject.ResourceType => "biuro";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal static class BiuroMfa
{
    /// <summary>Reguła Accountant (ADR-020): operator biura musi mieć MFA także przy tworzeniu biura (jeszcze bez członkostwa).</summary>
    public static Error? Wymagaj(ICurrentUser user, SecurityOptions options) =>
        options.RequireMfaForPrivilegedRoles && !user.IsApiKey && !user.AuthenticationMethods.Contains("mfa")
            ? Error.Forbidden("mfa_wymagane", "Operator biura musi uwierzytelnić się z uwierzytelnianiem dwuskładnikowym.")
            : null;
}

/// <summary>Tworzy biuro; twórca zostaje jego właścicielem. Limit biur na konto chroni przed nadużyciem.</summary>
public sealed record UtworzBiuro(string Nazwa) : ICommand<BiuroDto>;

public sealed class UtworzBiuroValidator : AbstractValidator<UtworzBiuro>
{
    public UtworzBiuroValidator() => RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(Domain.Biuro.Biuro.MaksymalnaDlugoscNazwy);
}

internal sealed class UtworzBiuroHandler(
    ICurrentUser user, IBiuroRepository offices, ICzlonekBiuraRepository members, IBiuroRlsContext rls, IIdGenerator ids, TimeProvider time, IOptions<SecurityOptions> options)
    : IRequestHandler<UtworzBiuro, Result<BiuroDto>>
{
    public const int MaksBiurNaKonto = 5;

    public async Task<Result<BiuroDto>> Handle(UtworzBiuro request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        if (BiuroMfa.Wymagaj(user, options.Value) is { } mfa)
        {
            return mfa;
        }

        if (await offices.CountCreatedByAsync(userId, cancellationToken).ConfigureAwait(false) >= MaksBiurNaKonto)
        {
            return Error.BusinessRule("biuro.limit_biur", "Osiągnięto limit liczby biur na konto.");
        }

        var now = time.GetUtcNow();
        var biuro = Domain.Biuro.Biuro.Utworz(new BiuroId(ids.NewId()), request.Nazwa, userId, now);
        if (biuro.IsFailure)
        {
            return biuro.Error;
        }

        await rls.AnnounceNewOfficeAsync(biuro.Value.Id, cancellationToken).ConfigureAwait(false);
        offices.Add(biuro.Value);
        members.Add(CzlonekBiura.Utworz(new CzlonekBiuraId(ids.NewId()), biuro.Value.Id, userId, RolaBiura.Wlasciciel, [], now));
        return new BiuroDto(biuro.Value.Id.Value, biuro.Value.Nazwa, RolaBiura.Wlasciciel.ToString(), now);
    }
}

/// <summary>Biura bieżącego użytkownika (RLS: wyłącznie biura z jego aktywnym członkostwem).</summary>
public sealed record MojeBiura : IQuery<IReadOnlyList<BiuroDto>>;

internal sealed class MojeBiuraHandler(ICurrentUser user, IBiuroRepository offices, ICzlonekBiuraRepository members)
    : IRequestHandler<MojeBiura, Result<IReadOnlyList<BiuroDto>>>
{
    public async Task<Result<IReadOnlyList<BiuroDto>>> Handle(MojeBiura request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        var mine = (await members.ListForUserAsync(userId, cancellationToken).ConfigureAwait(false)).Where(m => m.JestAktywny).ToDictionary(m => m.BiuroId);
        var list = (await offices.ListAsync(cancellationToken).ConfigureAwait(false))
            .Where(b => mine.ContainsKey(b.Id))
            .Select(b => new BiuroDto(b.Id.Value, b.Nazwa, mine[b.Id].Rola.ToString(), b.UtworzonoO))
            .ToList();
        return Result<IReadOnlyList<BiuroDto>>.Success(list);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.Odczyt)]
public sealed record PobierzBiuro(Guid BiuroId) : IQuery<BiuroDto>, IBiuroScoped;

internal sealed class PobierzBiuroHandler(IBiuroRepository offices, IBiuroCaller caller) : IRequestHandler<PobierzBiuro, Result<BiuroDto>>
{
    public async Task<Result<BiuroDto>> Handle(PobierzBiuro request, CancellationToken cancellationToken)
    {
        var biuro = await offices.GetAsync(new BiuroId(request.BiuroId), cancellationToken).ConfigureAwait(false);
        return biuro is null ? BiuroErrors.NieZnaleziono : new BiuroDto(biuro.Id.Value, biuro.Nazwa, caller.Member!.Rola.ToString(), biuro.UtworzonoO);
    }
}

[RequiresOfficePermission(BiuroUprawnienia.Zarzadzaj)]
public sealed record ZmienNazweBiura(Guid BiuroId, string Nazwa) : ICommand<BiuroDto>, IBiuroScoped;

public sealed class ZmienNazweBiuraValidator : AbstractValidator<ZmienNazweBiura>
{
    public ZmienNazweBiuraValidator() => RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(Domain.Biuro.Biuro.MaksymalnaDlugoscNazwy);
}

internal sealed class ZmienNazweBiuraHandler(IBiuroRepository offices, IBiuroCaller caller) : IRequestHandler<ZmienNazweBiura, Result<BiuroDto>>
{
    public async Task<Result<BiuroDto>> Handle(ZmienNazweBiura request, CancellationToken cancellationToken)
    {
        var biuro = await offices.GetAsync(new BiuroId(request.BiuroId), cancellationToken).ConfigureAwait(false);
        if (biuro is null)
        {
            return BiuroErrors.NieZnaleziono;
        }

        var result = biuro.ZmienNazwe(request.Nazwa);
        return result.IsFailure ? result.Error : new BiuroDto(biuro.Id.Value, biuro.Nazwa, caller.Member!.Rola.ToString(), biuro.UtworzonoO);
    }
}
