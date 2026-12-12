# ADR-042: BFF — uwierzytelnianie przeglądarki sesją cookie

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02f

## Decyzja

- **BFF w procesie API** (`/bff/*`): przeglądarka dostaje wyłącznie ciasteczko sesji `__Host-mkp_session` (`HttpOnly; Secure; SameSite=Strict; Path=/`, bez `Domain`), wartością jest losowy uchwyt (256 bit); w bazie `sesje_uzytkownikow.uchwyt_hash` (SHA-256). **Żadna odpowiedź nie zawiera tokenów ani uchwytu** — uchwyt trafia tylko do `Set-Cookie`. Sesja cookie to ta sama `SesjaUzytkownika` (kanał `Cookie`) z tymi samymi regułami odwołania, MFA i step-upu; bez refresh tokenów.
- **Stan po stronie serwera:** aktywna firma (`aktywny_tenant`), `amr`, `auth_time`. Limity: bezczynność `Identity:CookieIdleTimeout` (30 min; aktywność odnotowywana co ≤ 1 min), absolutny `Identity:SessionLifetime`.
- **Rotacja uchwytu** (session fixation) po logowaniu (nowa sesja), MFA, step-upie i zmianie firmy — poprzedni uchwyt natychmiast przestaje działać.
- **Wybór schematu:** `Authorization: ApiKey`/`X-Api-Key` → klucz API; inny nagłówek `Authorization` → Bearer; brak nagłówka + ciasteczko sesji → `Session`; inaczej Bearer.
- **CSRF:** żądania zmieniające stan uwierzytelnione sesją cookie wymagają nagłówka `X-CSRF` z tokenem antiforgery (`GET /bff/csrf` ustawia ciasteczko `__Host-mkp_csrf` i zwraca token; double-submit, token związany z tożsamością — po logowaniu pobrać ponownie). Bearer/ApiKey nie podlegają CSRF. Logowanie (anonimowe) nie wymaga tokenu.
- **Hosting SPA:** pliki z `wwwroot` + fallback `index.html` dla ścieżek innych niż `/api`, `/bff`, `/health`, `/openapi`, `/scalar` (te zwracają 404). `index.html` dostaje CSP z **nonce per odpowiedź** (placeholder `{{CSP_NONCE}}` → `ngCspNonce`) i `Cache-Control: no-store`; zasoby z hashem w nazwie — `public, max-age=31536000, immutable`, pozostałe `no-cache`. Gdy brak `index.html` (frontend niezbudowany) fallback nie jest rejestrowany.
- **CSP:** `default-src 'self'; script-src 'self' 'nonce-…'; style-src 'self' 'nonce-…'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'self'; form-action 'self'; require-trusted-types-for 'script'` (wartości do potwierdzenia z Angular w F0/F13).

## Konsekwencje / odstępstwa

- `MapStaticAssets()` (manifest build-time) nie jest użyte — `UseStaticFiles` z nagłówkami cache; do rewizji przy F0. Etap Dockerfile `node` odłożony do F0 (katalog `web/` pusty).
- Sesja cookie nie przenosi tokenu przeglądarce, więc XSS nie wykrada tokenów; skradziony uchwyt (np. malware) działa do odwołania/wygaśnięcia — odwołanie w „Moje sesje”.
