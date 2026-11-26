# ADR-010: Konwencje API

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-26
- **Etap:** 01b

## Kontekst

Każdy endpoint musi zachowywać się jednakowo: błędy, wersjonowanie, JSON, paginacja. SPEC §9.1, §9.8.

## Decyzja

- Wersjonowanie w ścieżce: `/api/v{version}/...` (Asp.Versioning.Http), wersja 1.
- Endpointy to osobne klasy `IEndpoint` (nowy endpoint = nowy plik), rejestrowane skanowaniem assembly z `ModuleCatalog`.
- Błędy jako ProblemDetails z polem `code`. Mapowanie `ErrorType`: Validation 400 (z `errors`), Unauthorized 401, Forbidden 403, NotFound 404, Conflict 409, BusinessRule 422, Failure 500 (bez szczegółów).
- JSON: camelCase, enumy jako stringi, `DateOnly` w ISO, kwoty jako string z kropką, nieznane pola odrzucane (`UnmappedMemberHandling.Disallow`: ochrona przed mass assignment).
- Paginacja kursorem (`limit` 1–100, domyślnie 25), sortowanie `sort=a,-b` względem whitelisty; kursor podpisany HMAC.
- Zasoby niosą `_actions` (katalog akcji z powodem blokady).

## Konsekwencje

Zmiana kontraktu = zmiana snapshotu OpenAPI w tym samym PR.
