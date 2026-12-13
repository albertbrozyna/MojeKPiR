using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Tenancy;

internal sealed class InvitationTemplate : IEmailTemplate
{
    public string Name => TenancyEmailTemplates.Invitation;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) => new(
        address,
        translator.T("email.tenant-invitation.subject"),
        translator.T("email.tenant-invitation.body", new Dictionary<string, object?>
        {
            ["firma"] = data,
            ["link"] = $"{publicBaseUrl.TrimEnd('/')}/accept-invitation?token={System.Net.WebUtility.UrlEncode(token ?? string.Empty)}",
        }));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}
