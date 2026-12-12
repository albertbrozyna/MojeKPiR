using System.Text.Json.Nodes;

namespace MojeKpir.Mcp.Catalog;

/// <summary>Tłumaczy odpowiedź błędu API na wskazówkę naprawczą dla agenta (kody z ProblemDetails <c>code</c>).</summary>
public static class ApiErrorHints
{
    public static string Describe(int status, string body)
    {
        string? code = null;
        try
        {
            code = (string?)(JsonNode.Parse(body) as JsonObject)?["code"];
        }
        catch (System.Text.Json.JsonException)
        {
            // Treść nie jest JSON-em — wskazówka wynika wyłącznie ze statusu.
        }

        var hint = code switch
        {
            "auth.step_up_wymagany" => "Operacja wymaga ponownego potwierdzenia tożsamości (step-up), którego klucz API ani MCP nie mogą wykonać. Poproś użytkownika o wykonanie operacji w aplikacji.",
            "mfa_wymagane" => "Rola użytkownika wymaga włączonego MFA. Poproś użytkownika o skonfigurowanie MFA w aplikacji.",
            "auth.klucz_api_niedozwolony" => "Ta operacja nie jest dostępna dla kluczy API (allowlista). Użyj tokenu użytkownika (Mcp:AccessToken) albo wykonaj operację w aplikacji.",
            "tenant.brak_dostepu" => "Poświadczenie nie ma dostępu do tej firmy. Sprawdź describe_app (aktywna firma) i użyj klucza/tokenu właściwej firmy.",
            "auth.brak_uprawnienia" => "Brak uprawnienia. Sprawdź get_me_uprawnienia i poproś właściciela firmy o nadanie roli.",
            _ => null,
        };

        hint ??= status switch
        {
            400 => "Błąd walidacji: popraw pola wskazane w 'errors' i ponów. Kształt danych: metadane formularza zasobu.",
            401 => "Brak lub niepoprawne poświadczenia (klucz API wygasł? token wygasł?). Użytkownik musi dostarczyć nowe.",
            403 => "Brak dostępu do operacji dla tego poświadczenia.",
            404 => "Nie znaleziono zasobu — albo nie istnieje, albo należy do innej firmy (izolacja tenantów celowo nie rozróżnia tych przypadków).",
            409 => "Konflikt (np. równoległa modyfikacja lub duplikat). Pobierz aktualny stan i spróbuj ponownie.",
            422 => "Naruszona reguła biznesowa. Przeczytaj 'detail' — zwykle opisuje warunek do spełnienia; nie obchodź go.",
            429 => "Limit żądań API. Odczekaj i ponów z mniejszą częstotliwością.",
            >= 500 => "Błąd serwera API. Ponów później; nie powtarzaj w pętli zapisów bez Idempotency-Key.",
            _ => null,
        };

        return hint is null ? string.Empty : "\n[Wskazówka MCP] " + hint;
    }
}
