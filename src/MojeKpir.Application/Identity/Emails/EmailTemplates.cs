using System.Net;
using MojeKpir.Application.Identity.Abstractions;

namespace MojeKpir.Application.Identity.Emails;

public static class EmailTemplateNames
{
    public const string ConfirmEmail = "confirm-email";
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

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — potwierdź adres e-mail",
        $"Aby potwierdzić adres e-mail, otwórz link:\n{EmailLinks.Build(publicBaseUrl, "confirm-email", address, token)}\n\nJeśli to nie Ty zakładałeś konto, zignoruj tę wiadomość.");
}

internal sealed class AccountExistsTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.AccountExists;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — konto już istnieje",
        $"Ktoś próbował założyć konto na ten adres, ale konto już istnieje. Jeśli to Ty, zaloguj się lub zresetuj hasło: {publicBaseUrl.TrimEnd('/')}/forgot-password\n\nJeśli to nie Ty, zignoruj tę wiadomość.");
}

internal sealed class PasswordResetTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.PasswordReset;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — reset hasła",
        $"Aby ustawić nowe hasło, otwórz link (ważny krótko):\n{EmailLinks.Build(publicBaseUrl, "reset-password", address, token)}\n\nJeśli to nie Ty prosiłeś o reset, zignoruj tę wiadomość.");
}

internal sealed class EmailChangeConfirmTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.EmailChangeConfirm;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — potwierdź nowy adres e-mail",
        $"Aby potwierdzić zmianę adresu e-mail, otwórz link:\n{EmailLinks.Build(publicBaseUrl, "confirm-email-change", address, token)}");
}

internal sealed class EmailChangeNoticeTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.EmailChangeNotice;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — zażądano zmiany adresu e-mail",
        $"Zażądano zmiany adresu e-mail konta na: {data}. Jeśli to nie Ty, zmień hasło i odwołaj sesje.");
}

internal sealed class RefreshReuseAlertTemplate : IEmailTemplate
{
    public string Name => EmailTemplateNames.RefreshReuseAlert;

    public EmailMessage Render(string address, string? token, string? data, string publicBaseUrl) => new(
        address,
        "MojeKPiR — alarm bezpieczeństwa",
        "Wykryliśmy ponowne użycie tokenu sesji. Dla bezpieczeństwa sesja została zakończona. Jeśli to nie Ty, zmień hasło.");
}
