# Testy E2E (Playwright + axe)

Testy `web/e2e/stack-*.spec.ts` działają na prawdziwym stacku (API + SPA z tego samego originu + PostgreSQL + poczta), `web/e2e/start.spec.ts` na mockach. Bez `E2E_BASE_URL`/`E2E_USER` specyfikacje `stack-*` są pomijane.

## Pokryte przepływy
Rejestracja → link z e-maila → logowanie → profil firmy (NIP z sumą kontrolną) · kontrahent CRUD z polem własnym · załącznik (upload/pobranie/usunięcie z potwierdzeniem) · raport + CSV · personalizacja akcji (ukryj/zmień nazwę/przywróć) · webhooki · dzwonek powiadomień (przypomnienie z kalendarza) · import wyciągu z syntetycznego CSV (podgląd) · własny termin w kalendarzu · axe (WCAG 2.1 A/AA), jedno `h1`, tytuł strony, brak przewijania poziomego i błędów konsoli na 24 trasach przy 1280 i 360 px · klawiatura (skip link, okno potwierdzenia, Esc) · formaty pl-PL.

## Lokalnie, bez Dockera
Wymagane: .NET 10 SDK, Node 22, PostgreSQL (własny klaster lub serwer lokalny z rolą superużytkownika), chromium dla Playwrighta.

```bash
# 1. stack: baza, role (losowe hasła), build API+SPA, migracje, seed-demo, API na :8080, odbiornik SMTP (Mailpit-API)
E2E_PG_PORT=5432 scripts/e2e-local.sh up      # zmienne: patrz nagłówek skryptu
# 2. testy (zmienne z $E2E_DIR/env: E2E_BASE_URL, E2E_USER, E2E_PASSWORD, E2E_MAIL_API)
set -a; . /tmp/mojekpir-e2e/env; set +a
cd web && npm ci && npx playwright install chromium && npm run e2e
# 3. sprzątanie (zabija tylko API i odbiornik SMTP uruchomione przez skrypt)
scripts/e2e-local.sh down
```

Uwagi:
- Adres to `http://localhost:PORT`, **nie** `127.0.0.1` (ciasteczko `__Host-mkp_session` jest Secure; Chromium zapisuje je przez HTTP tylko dla `localhost`).
- Skrypt ustawia wyłącznie na czas E2E: `Security__RequireMfaForPrivilegedRoles=false` (konto demo bez MFA), `Security__TreatRequestsAsHttps=true`, wysokie limity `RateLimiting__*` (testy logują się wielokrotnie), `Kalendarz__PrzypomnieniaCron` co 10 s i jeden dozwolony host webhooka. Nie używaj tych ustawień w produkcji.
- Inna wersja Chromium niż oczekuje Playwright: `E2E_CHROMIUM_PATH=/ścieżka/do/chrome` (czytane w `playwright.config.ts`). Śladów nie zapisujemy: `--trace off`.
- Testy używają unikalnych danych (sufiks) i można je powtarzać na tej samej bazie; jeden worker (testy współdzielą stan firmy).
- Dane syntetyczne: NIP z prefiksem 000 i poprawną sumą, IBAN z poprawną sumą mod-97; hasła i klucze generowane per uruchomienie, tylko w `$E2E_DIR/env` (chmod 600).

## CI
Job `e2e` w `.github/workflows/web.yml` uruchamia ten sam scenariusz na `docker compose` + Mailpit (`E2E_MAIL_API=http://localhost:8025`). **Niezweryfikowany** — napisany bez dostępu do Dockera; pierwsze uruchomienie w CI może wymagać poprawek (nazwy zmiennych/portów).
