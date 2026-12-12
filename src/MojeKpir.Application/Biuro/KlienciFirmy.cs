using MojeKpir.Domain.Identity;
using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Tenancy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Application.Abstractions.Persistence;

namespace MojeKpir.Application.Biuro;

/// <summary>
/// Zaproszenie użytkownika-klienta (osoby zewnętrznej, np. klienta firmy) do JEDNEJ firmy z rolą „Klient” — tylko odczyt wybranych zasobów.
/// Wykorzystuje istniejący mechanizm zaproszeń (token związany z e-mailem, akceptacja po zalogowaniu); rola jest tworzona z szablonu, jeśli firma jej jeszcze nie ma.
/// </summary>
[RequiresPermission("klienci-firmy.zapros")]
public sealed record ZaprosKlientaFirmy(string Email) : ICommand<ZaproszenieDto>, ITenantScoped;

public sealed class ZaprosKlientaFirmyValidator : AbstractValidator<ZaprosKlientaFirmy>
{
    public ZaprosKlientaFirmyValidator() => RuleFor(x => x.Email).ValidEmail();
}

internal sealed class ZaprosKlientaFirmyHandler(
    ITenantContext tenant,
    ICurrentUser user,
    IRolaRepository roles,
    IZaproszenieRepository invitations,
    ITenantRepository tenants,
    PermissionCatalog catalog,
    IEnumerable<IRoleTemplate> templates,
    IEventPublisher publisher,
    IIdGenerator ids,
    TimeProvider time,
    IOptions<TenancyOptions> options) : IRequestHandler<ZaprosKlientaFirmy, Result<ZaproszenieDto>>
{
    public async Task<Result<ZaproszenieDto>> Handle(ZaprosKlientaFirmy request, CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequireTenant();
        var role = await roles.GetByTemplateAsync(BiuroRoles.Klient, cancellationToken).ConfigureAwait(false);
        if (role is null)
        {
            var template = templates.First(t => t.Kod == BiuroRoles.Klient);
            var created = Rola.Utworz(new RolaId(ids.NewId()), tenantId, template.Nazwa, template.Opis, template.Kod, template.Select(catalog));
            if (created.IsFailure)
            {
                return created.Error;
            }

            roles.Add(created.Value);
            role = created.Value;
        }

        var token = $"{tenantId.Value:N}.{RefreshTokenSecret.Generate()}";
        var now = time.GetUtcNow();
        var invitation = Zaproszenie.Utworz(
            new ZaproszenieId(ids.NewId()), tenantId, request.Email, role.Id, RefreshTokenSecret.Hash(token), user.UserId!.Value, now, options.Value.InvitationLifetime);
        invitations.Add(invitation);
        var firm = await tenants.GetAsync(tenantId, cancellationToken).ConfigureAwait(false);
        publisher.Publish(new ZazadanoWyslaniaEmaila(request.Email.Trim(), TenancyEmailTemplates.Invitation, token, firm?.Nazwa));
        return new ZaproszenieDto(invitation.Id.Value, request.Email.Trim(), role.Id.Value, invitation.Status, invitation.WygasaO);
    }
}
