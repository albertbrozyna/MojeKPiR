using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Application.Tenancy;

internal sealed class InvitationTemplate : IEmailTemplate
{
    public string Name => TenancyEmailTemplates.Invitation;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — zaproszenie do firmy",
        $"Zaproszono Cię do firmy {data}. Zaloguj się na konto z tym adresem e-mail i zaakceptuj zaproszenie:\n{publicBaseUrl.TrimEnd('/')}/accept-invitation?token={System.Net.WebUtility.UrlEncode(token ?? string.Empty)}\n\nJeśli to nie Ty, zignoruj tę wiadomość.");
}
