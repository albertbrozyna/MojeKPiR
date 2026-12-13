using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Szablon wiadomości; rejestr po nazwie — nowy szablon = nowa klasa (OCP).</summary>
public interface IEmailTemplate
{
    string Name { get; }

    EmailMessage Render(string address, string? token, string? data, string publicBaseUrl);

    /// <summary>
    /// Renderowanie w języku odbiorcy (ADR-064): <paramref name="translator"/> jest związany z jego językiem. Domyślnie wywołuje wersję bez tłumacza,
    /// więc istniejące szablony (także z pluginów) nadal działają; szablon wielojęzyczny nadpisuje tę metodę i czyta teksty z kluczy <c>email.*</c>.
    /// </summary>
    EmailMessage Render(string address, string? token, string? data, string publicBaseUrl, ITranslator translator) =>
        Render(address, token, data, publicBaseUrl);
}
