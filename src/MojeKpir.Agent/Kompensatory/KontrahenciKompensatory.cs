using System.Text.Json.Nodes;

namespace MojeKpir.Agent.Kompensatory;

/// <summary>Wspólne pomocnicze funkcje kompensatorów (identyfikatory zawsze jako GUID — ścieżki odwrotne nie mogą zawierać obcych znaków).</summary>
internal static class KompensatorSupport
{
    public static Guid? Guid(JsonNode? node) => node is JsonValue v && v.TryGetValue<string>(out var s) && System.Guid.TryParse(s, out var g) ? g : null;

    public static JsonNode? Klucz(JsonNode? node, string name) =>
        node is JsonObject o ? o.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value : null;
}

/// <summary>Cofnięcie utworzenia kontrahenta: archiwizacja (księgowość jest append-only — rekord nie jest usuwany, znika z list).</summary>
internal sealed class UtworzKontrahentaKompensator : IAgentCompensator
{
    public string Operacja => "POST /kontrahenci";

    public Task<JsonNode?> CaptureAsync(JsonObject arguments, IAgentRestApi api, CancellationToken cancellationToken) => Task.FromResult<JsonNode?>(null);

    public KompensacjaKroku? Plan(JsonObject arguments, JsonNode? obrazPrzed, JsonNode? odpowiedz) =>
        KompensatorSupport.Guid(KompensatorSupport.Klucz(odpowiedz, "id")) is { } id
            ? new KompensacjaKroku { Metoda = "POST", Sciezka = $"/kontrahenci/{id}/archiwizuj", Opis = "Archiwizacja utworzonego kontrahenta." }
            : null;
}

/// <summary>Cofnięcie zmiany kontrahenta: przywrócenie zapamiętanych wartości (pełny PUT ze stanu sprzed zapisu).</summary>
internal sealed class ZmienKontrahentaKompensator : IAgentCompensator
{
    private static readonly string[] Pola =
    [
        "rodzaj", "rodzajIdentyfikatora", "identyfikator", "krajIdentyfikatora", "nazwa", "adres", "kraj", "email", "telefon",
        "dostawca", "odbiorca", "domyslnyTerminPlatnosciDni", "notatki", "polaWlasne",
    ];

    public string Operacja => "PUT /kontrahenci/{id}";

    public bool WymagaObrazuPrzed => true;

    public async Task<JsonNode?> CaptureAsync(JsonObject arguments, IAgentRestApi api, CancellationToken cancellationToken)
    {
        if (KompensatorSupport.Guid(arguments["id"]) is not { } id)
        {
            return null;
        }

        var response = await api.SendAsync("GET", $"/kontrahenci/{id}", null, null, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccess || JsonNode.Parse(response.Text) is not JsonObject root
            || KompensatorSupport.Klucz(KompensatorSupport.Klucz(root, "data"), "kontrahent") is not JsonObject kontrahent)
        {
            return null;
        }

        var body = new JsonObject();
        foreach (var pole in Pola)
        {
            if (KompensatorSupport.Klucz(kontrahent, pole) is { } value)
            {
                body[pole] = value.DeepClone();
            }
        }

        return body;
    }

    public KompensacjaKroku? Plan(JsonObject arguments, JsonNode? obrazPrzed, JsonNode? odpowiedz) =>
        obrazPrzed is JsonObject body && KompensatorSupport.Guid(arguments["id"]) is { } id
            ? new KompensacjaKroku { Metoda = "PUT", Sciezka = $"/kontrahenci/{id}", Body = body.DeepClone(), Opis = "Przywrócenie poprzednich danych kontrahenta." }
            : null;
}

/// <summary>Cofnięcie przywrócenia kontrahenta: ponowna archiwizacja.</summary>
internal sealed class PrzywrocKontrahentaKompensator : IAgentCompensator
{
    public string Operacja => "POST /kontrahenci/{id}/przywroc";

    public Task<JsonNode?> CaptureAsync(JsonObject arguments, IAgentRestApi api, CancellationToken cancellationToken) => Task.FromResult<JsonNode?>(null);

    public KompensacjaKroku? Plan(JsonObject arguments, JsonNode? obrazPrzed, JsonNode? odpowiedz) =>
        KompensatorSupport.Guid(arguments["id"]) is { } id
            ? new KompensacjaKroku { Metoda = "POST", Sciezka = $"/kontrahenci/{id}/archiwizuj", Opis = "Ponowna archiwizacja kontrahenta." }
            : null;
}

/// <summary>Cofnięcie dodania rachunku kontrahenta: usunięcie dodanego rachunku.</summary>
internal sealed class DodajRachunekKontrahentaKompensator : IAgentCompensator
{
    public string Operacja => "POST /kontrahenci/{id}/rachunki";

    public Task<JsonNode?> CaptureAsync(JsonObject arguments, IAgentRestApi api, CancellationToken cancellationToken) => Task.FromResult<JsonNode?>(null);

    public KompensacjaKroku? Plan(JsonObject arguments, JsonNode? obrazPrzed, JsonNode? odpowiedz) =>
        KompensatorSupport.Guid(arguments["id"]) is { } id && KompensatorSupport.Guid(KompensatorSupport.Klucz(odpowiedz, "id")) is { } rachunek
            ? new KompensacjaKroku { Metoda = "DELETE", Sciezka = $"/kontrahenci/{id}/rachunki/{rachunek}", Opis = "Usunięcie dodanego rachunku." }
            : null;
}
