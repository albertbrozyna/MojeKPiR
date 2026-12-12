using MojeKpir.Application.Abstractions.Persistence;
using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Bff;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Domain.Biuro;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Biuro;

public sealed record WpisDostepuDto(string PodmiotTyp, Guid PodmiotId, Guid RolaId);

public sealed record MacierzKlientaDto(PowiazanieDto Powiazanie, IReadOnlyList<WpisDostepuDto> Wpisy) : IAuditSubject
{
    string IAuditSubject.ResourceType => "macierz-dostepu";

    string IAuditSubject.ResourceId => Powiazanie.Id.ToString();
}

/// <summary>Cała macierz biuro→klient→rola: aktywne powiązania z wpisami dla grup i osób.</summary>
[RequiresOfficePermission(BiuroUprawnienia.KlienciOdczyt)]
public sealed record PobierzMacierzBiura(Guid BiuroId) : IQuery<IReadOnlyList<MacierzKlientaDto>>, IBiuroScoped;

internal sealed class PobierzMacierzBiuraHandler(IPowiazanieRepository links, IDostepKlientaRepository grants)
    : IRequestHandler<PobierzMacierzBiura, Result<IReadOnlyList<MacierzKlientaDto>>>
{
    public async Task<Result<IReadOnlyList<MacierzKlientaDto>>> Handle(PobierzMacierzBiura request, CancellationToken cancellationToken)
    {
        var biuro = new BiuroId(request.BiuroId);
        var all = await grants.ListByBiuroAsync(biuro, cancellationToken).ConfigureAwait(false);
        var list = (await links.ListByBiuroAsync(biuro, cancellationToken).ConfigureAwait(false))
            .Where(p => p.JestAktywne)
            .Select(p => new MacierzKlientaDto(
                PowiazanieDto.Z(p),
                [.. all.Where(d => d.PowiazanieId == p.Id).Select(d => new WpisDostepuDto(d.PodmiotTyp.ToString(), d.PodmiotId, d.RolaId))]))
            .ToList();
        return Result<IReadOnlyList<MacierzKlientaDto>>.Success(list);
    }
}

/// <summary>Zastępuje wpisy macierzy dla jednego klienta; role muszą mieścić się w sufitie ról ustalonym przez właściciela firmy, a podmioty istnieć w biurze.</summary>
[RequiresOfficePermission(BiuroUprawnienia.KlienciDostep)]
public sealed record UstawDostepKlienta(Guid BiuroId, Guid TenantId, IReadOnlyList<WpisDostepuDto> Wpisy) : ICommand<MacierzKlientaDto>, IBiuroScoped;

public sealed class UstawDostepKlientaValidator : AbstractValidator<UstawDostepKlienta>
{
    public UstawDostepKlientaValidator()
    {
        RuleFor(x => x.Wpisy).NotNull().Must(w => w is null || w.Count <= 200).WithMessage("Najwyżej 200 wpisów.");
        RuleForEach(x => x.Wpisy).ChildRules(w =>
        {
            w.RuleFor(x => x.PodmiotTyp).Must(t => Enum.TryParse<TypPodmiotuDostepu>(t, true, out var v) && Enum.IsDefined(v)).WithMessage("Typ podmiotu: Grupa albo Osoba.");
            w.RuleFor(x => x.PodmiotId).NotEmpty();
            w.RuleFor(x => x.RolaId).NotEmpty();
        });
    }
}

internal sealed class UstawDostepKlientaHandler(
    IPowiazanieRepository links, IDostepKlientaRepository grants, IGrupaBiuraRepository groups, ICzlonekBiuraRepository members, ICurrentUser user, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UstawDostepKlienta, Result<MacierzKlientaDto>>
{
    public async Task<Result<MacierzKlientaDto>> Handle(UstawDostepKlienta request, CancellationToken cancellationToken)
    {
        var biuro = new BiuroId(request.BiuroId);
        var p = await links.FindOpenAsync(biuro, new TenantId(request.TenantId), cancellationToken).ConfigureAwait(false);
        if (p is not { JestAktywne: true })
        {
            return BiuroErrors.KlientNieZnaleziony;
        }

        var sufit = p.DozwoloneRole.Select(r => r.RolaId).ToHashSet();
        var grupy = (await groups.ListAsync(biuro, cancellationToken).ConfigureAwait(false)).Select(g => g.Id.Value).ToHashSet();
        var osoby = (await members.ListAsync(biuro, cancellationToken).ConfigureAwait(false)).Select(m => m.UserId.Value).ToHashSet();
        var wpisy = request.Wpisy.Select(w => (Typ: Enum.Parse<TypPodmiotuDostepu>(w.PodmiotTyp, true), w.PodmiotId, w.RolaId)).Distinct().ToList();
        foreach (var (typ, podmiot, rola) in wpisy)
        {
            if (!sufit.Contains(rola))
            {
                return Error.Validation("macierz.rola_poza_sufitem", "Rola nie mieści się w zakresie ról dopuszczonych przez właściciela firmy.");
            }

            if (!(typ == TypPodmiotuDostepu.Grupa ? grupy : osoby).Contains(podmiot))
            {
                return Error.Validation("macierz.podmiot_nieznany", "Grupa lub operator nie należy do biura.");
            }
        }

        foreach (var stary in await grants.ListByPowiazanieAsync(p.Id, cancellationToken).ConfigureAwait(false))
        {
            grants.Remove(stary);
        }

        var now = time.GetUtcNow();
        foreach (var (typ, podmiot, rola) in wpisy)
        {
            grants.Add(DostepKlienta.Utworz(new DostepKlientaId(ids.NewId()), p, typ, podmiot, rola, user.UserId!.Value, now));
        }

        return new MacierzKlientaDto(PowiazanieDto.Z(p), [.. request.Wpisy]);
    }
}

// ---------- Przełączenie na klienta ----------

internal static class DostepOperatora
{
    /// <summary>Role firmy klienta dostępne operatorowi (macierz ∩ sufit); pusty zbiór = brak dostępu.</summary>
    public static async Task<IReadOnlySet<Guid>> RoleAsync(
        CzlonekBiura member, TenantId tenant, IPowiazanieRepository links, IDostepKlientaRepository grants, CancellationToken ct)
    {
        var p = await links.FindOpenAsync(member.BiuroId, tenant, ct).ConfigureAwait(false);
        return p is not { JestAktywne: true }
            ? new HashSet<Guid>()
            : MacierzDostepu.RoleOperatora(member, p, await grants.ListByPowiazanieAsync(p.Id, ct).ConfigureAwait(false));
    }
}

/// <summary>Przełączenie operatora na firmę klienta: token z <c>tid</c> tylko przy aktywnym powiązaniu i przynajmniej jednej roli z macierzy (każde kolejne żądanie jest weryfikowane od nowa).</summary>
[RequiresOfficePermission(BiuroUprawnienia.KlienciPrzelacz)]
public sealed record PrzelaczNaKlienta(Guid BiuroId, Guid TenantId) : ICommand<AccessTokenDto>, IBiuroScoped;

internal sealed class PrzelaczNaKlientaHandler(
    ICurrentUser user, IBiuroCaller caller, IPowiazanieRepository links, IDostepKlientaRepository grants, ITokenIssuer tokens, TimeProvider time)
    : IRequestHandler<PrzelaczNaKlienta, Result<AccessTokenDto>>
{
    public async Task<Result<AccessTokenDto>> Handle(PrzelaczNaKlienta request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || user.SessionId is not { } sessionId)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        var roles = await DostepOperatora.RoleAsync(caller.Member!, new TenantId(request.TenantId), links, grants, cancellationToken).ConfigureAwait(false);
        if (roles.Count == 0)
        {
            return BiuroErrors.KlientNieZnaleziony;
        }

        var now = time.GetUtcNow();
        var token = tokens.Issue(userId, sessionId, now, new TenantId(request.TenantId), new TokenAuthContext(user.AuthenticationMethods.ToArray(), user.AuthTime ?? now));
        return new AccessTokenDto(token.Token, token.ExpiresAt, request.TenantId);
    }
}

/// <summary>Wariant dla SPA (BFF, sesja cookie): zapisuje aktywnego tenanta w sesji po tych samych sprawdzeniach.</summary>
[RequiresOfficePermission(BiuroUprawnienia.KlienciPrzelacz)]
public sealed record BffPrzelaczNaKlienta(Guid BiuroId, Guid TenantId) : ICommand<BffSessionOutcome>, IBiuroScoped;

internal sealed class BffPrzelaczNaKlientaHandler(
    ICurrentUser user, IBiuroCaller caller, IPowiazanieRepository links, IDostepKlientaRepository grants, ISesjaRepository sessions, SessionIssuer issuer)
    : IRequestHandler<BffPrzelaczNaKlienta, Result<BffSessionOutcome>>
{
    public async Task<Result<BffSessionOutcome>> Handle(BffPrzelaczNaKlienta request, CancellationToken cancellationToken)
    {
        if (user.SessionId is not { } sessionId || user.IsApiKey
            || await sessions.GetAsync(sessionId, cancellationToken).ConfigureAwait(false) is not { Kanal: KanalSesji.Cookie } session)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        var roles = await DostepOperatora.RoleAsync(caller.Member!, new TenantId(request.TenantId), links, grants, cancellationToken).ConfigureAwait(false);
        if (roles.Count == 0)
        {
            return BiuroErrors.KlientNieZnaleziony;
        }

        session.UstawTenant(request.TenantId);
        return new BffSessionOutcome(issuer.RotateCookie(session), null, request.TenantId);
    }
}
