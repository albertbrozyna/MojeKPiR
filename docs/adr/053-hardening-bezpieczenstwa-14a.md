# ADR-053: Hardening bezpieczeństwa (14a) — przegląd nowych powierzchni i decyzje

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 14a (część niewymagająca źródeł przepisów)
- **Decydujący:** właściciel projektu

## Kontekst

Od etapu 28a przybyło powierzchni ataku: pluginy ładowane z DLL, filtry po polach własnych (JSONB + SQL), akcje własne z webhookami (SSRF), upload i magazyn załączników, eksport raportów (CSV/XLSX) i serwer MCP. Przegląd zrobiono względem `docs/THREAT-MODEL.md`; każde realne znalezisko dostało test regresji napisany przed poprawką.

## Decyzje

1. **Limity.** `UseAuthentication` przed `UseRateLimiter`: dotąd limiter widział zawsze anonimowego użytkownika, więc „limit per użytkownik” był wspólnym limitem na adres IP (współdzielone NAT-y blokowały się nawzajem). Dodano politykę `heavy` (domyślnie 30 żądań/min na użytkownika lub IP, `RateLimiting:HeavyPermitPerMinute`) dla uploadu (2 trasy), `raporty/{kod}/wykonaj` i `/eksport` oraz `akcje/wlasne/{id}/uruchom`. Cena: uwierzytelnienie (walidacja JWT/odczyt sesji) wykonuje się przed limiterem; endpointy `auth/*` są anonimowe, więc nie ma dodatkowego kosztu bazy.
2. **Tekst niezapisywalny w PostgreSQL** (NUL, samotne surogaty) to błąd klienta: walidacja w polach własnych i filtrach plus globalny `IExceptionHandler` mapujący 22021/22P05 i `EncoderFallbackException` na 400. Zamiast kosztownego skanowania każdego żądania obrona jest warstwowa (walidacja domenowa + siatka bezpieczeństwa).
3. **Nazwy plików** są wyłącznie etykietą (klucz obiektu = skrót treści), ale sanityzator odrzuca teraz samotne surogaty, separatory linii Unicode, końcowe kropki/spacje i nazwy zarezerwowane Windows (`CON` → `_CON`), a obcięcie nie rozcina par surogatów.
4. **Pluginy** ładowane są z bajtów zweryfikowanych sumą SHA-256 (`LoadFromStream`), nie ponownie ze ścieżki. Skutek uboczny: `Assembly.Location` pluginu jest pusty (kod pluginu nie powinien na nim polegać; dokumentacja EXTENDING).
5. **MCP:** ścieżki uploadu rozwiązują dowiązania symboliczne na każdym segmencie, a niepoprawne typy argumentów to błąd narzędzia (nie wyjątek).
6. **Nagłówki:** dodano `Cross-Origin-Opener-Policy` i `Cross-Origin-Resource-Policy` = `same-origin`. CORS pozostaje wyłączony (brak middleware = brak nagłówków `Access-Control-*`); test regresji pilnuje, by obcy origin nie dostawał zgody.
7. **Zależności:** `dotnet list package --vulnerable --include-transitive` bez wyników; `npm audit` z 1 krytyczną (cross-spawn) i 8 umiarkowanymi (narzędzia lint, css-what, minimatch) do 0 po `npm audit fix` i podniesieniu `typescript-eslint` do 8.75.0 (tylko devDependencies). Reguły gitleaks rozszerzono o klucz API `mkp_…` i materiał KEK/podpisu w konfiguracji.
8. **Fuzzing:** deterministyczne testy własności (ziarno stałe, bez nowych zależności): sanityzator nazw plików (20 tys. wejść), planowanie filtrów wszystkich typów pól, walidator URL webhooka, filtry i wartości pól przez API na PostgreSQL. FsCheck/SharpFuzz nadal opcjonalne (BACKLOG D-01a-1).

## Poza zakresem tej części 14a (BACKLOG O-14a-*)

Checklista ASVS L2 (`docs/SECURITY-ASVS.md`), workflow DAST (ZAP), test RLS dla wszystkich tabel i ETag/czasy odpowiedzi dla obcych zasobów, E2E rotacji kluczy (KEK/DEK/JWT/Data Protection), strumień logów bezpieczeństwa z metrykami i alertami, SBOM/licencje i przegląd `.trivyignore` w CI, fuzzing parserów XML FA(3)/MT940 (parsery jeszcze nie istnieją), limity paginacji per endpoint. Wymagają Dockera/ZAP lub etapów, których jeszcze nie ma.

## Konsekwencje

- Klienci masowo wywołujący eksport/upload dostają 429 po 30 żądaniach/min na użytkownika (konfigurowalne).
- Zmiana kolejności middleware wpływa na kolejność: uwierzytelnienie, limiter, autoryzacja, CSRF.
