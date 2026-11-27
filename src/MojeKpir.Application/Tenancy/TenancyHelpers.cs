using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Application.Tenancy;

internal static class TenancyErrors
{
    public static readonly Error NoTenant = Error.Forbidden("tenant.brak_dostepu", "Brak dostępu do firmy.");

    public static readonly Error RoleNotFound = Error.NotFound("rola.nie_znaleziono", "Nie znaleziono roli.");

    public static readonly Error MemberNotFound = Error.NotFound("czlonek.nie_znaleziono", "Nie znaleziono członka.");

    public static readonly Error LastOwner = Error.BusinessRule("czlonek.ostatni_wlasciciel", "Firma musi mieć co najmniej jednego aktywnego właściciela.");

    public static readonly Error PermissionEscalation = Error.Forbidden("rola.eskalacja_uprawnien", "Nie możesz nadać uprawnień, których sam nie posiadasz.");
}

internal static class OwnerGuard
{
    /// <summary>Czy odebranie członkowi statusu aktywnego właściciela zostawiłoby firmę bez właściciela.</summary>
    public static async Task<bool> IsLastOwnerAsync(Czlonkostwo member, IRolaRepository roles, ICzlonkostwoRepository members, CancellationToken ct)
    {
        var owner = await roles.GetByTemplateAsync(SystemRoles.Owner, ct).ConfigureAwait(false);
        return owner is not null
            && member.JestAktywne
            && member.MaRole(owner.Id)
            && await members.CountActiveWithRoleAsync(owner.Id, ct).ConfigureAwait(false) <= 1;
    }
}

internal static class TenancyExtensions
{
    public static TenantId RequireTenant(this ITenantContext context) =>
        context.Current ?? throw new InvalidOperationException("Brak kontekstu tenanta (naruszenie potoku).");

    public static bool Covers(this EffectivePermissions actor, IEnumerable<string> codes) => codes.All(actor.Has);
}
