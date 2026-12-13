using System.Net;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Identity.Emails;

public static class EmailTemplateNames
{
    public const string ConfirmEmail = "potwierdz-email";
    public const string AccountExists = "account-exists";
    public const string PasswordReset = "password-reset";
    public const string EmailChangeConfirm = "email-change-confirm";
    public const string EmailChangeNotice = "email-change-notice";
    public const string RefreshReuseAlert = "refresh-reuse-alert";
}

internal static class EmailLinks
{
    public static string Build(string baseUrl, string path, string address, string? token) =>
        $"{baseUrl.TrimEnd('/')}/{path}?email={WebUtility.UrlEncode(address)}&token={WebUtility.UrlEncode(token ?? string.Empty)}";
}

internal sealed class ConfirmEmailTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.ConfirmEmail;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) => new(
        address,
        translator.T("email.confirm-email.subject"),
        translator.T("email.confirm-email.body", new Dictionary<string, object?> { ["link"] = EmailLinks.Build(publicBaseUrl, "potwierdz-email", address, token) }));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}

internal sealed class AccountExistsTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.AccountExists;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) => new(
        address,
        translator.T("email.account-exists.subject"),
        translator.T("email.account-exists.body", new Dictionary<string, object?> { ["link"] = $"{publicBaseUrl.TrimEnd('/')}/forgot-password" }));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}

internal sealed class PasswordResetTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.PasswordReset;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) => new(
        address,
        translator.T("email.password-reset.subject"),
        translator.T("email.password-reset.body", new Dictionary<string, object?> { ["link"] = EmailLinks.Build(publicBaseUrl, "reset-hasla", address, token) }));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}

internal sealed class EmailChangeConfirmTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.EmailChangeConfirm;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) => new(
        address,
        translator.T("email.email-change-confirm.subject"),
        translator.T("email.email-change-confirm.body", new Dictionary<string, object?> { ["link"] = EmailLinks.Build(publicBaseUrl, "konto/potwierdz-email", address, token) }));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}

internal sealed class EmailChangeNoticeTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.EmailChangeNotice;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) => new(
        address,
        translator.T("email.email-change-notice.subject"),
        translator.T("email.email-change-notice.body", new Dictionary<string, object?> { ["adres"] = data }));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}

internal sealed class RefreshReuseAlertTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.RefreshReuseAlert;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) => new(
        address,
        translator.T("email.refresh-reuse-alert.subject"),
        translator.T("email.refresh-reuse-alert.body", new Dictionary<string, object?>()));

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) =>
        throw new NotSupportedException("Szablon wielojęzyczny (ADR-064): użyj Render z ITranslator.");
}
