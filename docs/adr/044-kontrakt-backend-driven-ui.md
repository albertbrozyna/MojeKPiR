# ADR-044: Kontrakt backend-driven UI (nawigacja i kontekst)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02f

## Decyzja

- **Nawigacja:** moduły deklarują pozycje menu przez `INavigationProvider` (kod stabilny, etykieta, ścieżka SPA, ikona, wymagane uprawnienie lub `null`, kolejność, grupa); `NavigationCatalog` składa je ze wszystkich assembly modułów (nowy moduł = nowa klasa, bez edycji SPA ani rdzenia). `GET /api/v1/me/nawigacja` zwraca pozycje przefiltrowane **efektywnymi uprawnieniami** w bieżącej firmie (Viewer nie widzi pozycji wymagających uprawnień edycyjnych/właścicielskich).
- **Kontekst:** `GET /api/v1/me/kontekst` — użytkownik, e-mail, kanał (`session`/`apikey`), `amr`, `auth_time`, aktywna firma, lista aktywnych firm, `mfaEnabled`/`mfaRequired`, menu, flagi funkcji (na razie puste), `contractVersion` (`"1"`). SPA nie zgaduje uprawnień — pyta serwer; autoryzacja i tak jest egzekwowana po stronie API.
- Wersja kontraktu zmienia się przy niekompatybilnych zmianach pól; dodawanie pól jest zgodne wstecz.
