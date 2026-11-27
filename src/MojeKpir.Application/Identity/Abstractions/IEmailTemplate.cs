namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Szablon wiadomości; rejestr po nazwie — nowy szablon = nowa klasa (OCP).</summary>
public interface IEmailTemplate
{
    string Name { get; }

    EmailMessage Render(string address, string? token, string? data, string publicBaseUrl);
}
