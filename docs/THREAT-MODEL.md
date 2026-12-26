# Model zagrożeń (STRIDE)

Standardy odniesienia: OWASP ASVS poziom 2, OWASP API Security Top 10, RODO (SPEC §7). Dokument aktualizowany w każdym etapie, który dodaje powierzchnię ataku (PLAN §3.5). Stan: szkielet z etapu 00a; mitygacje oznaczone `Wdrożona` mają testy (kolumna Status), pozostałe są planowane. Ostatni przegląd: 14a (2026-12-12).

## 1. Aktywa

| ID | Aktywo | Wrażliwość | Uwagi |
|---|---|---|---|
| A1 | Dane księgowe (dokumenty, KPiR, VAT, rozliczenia, JPK, UPO) | Wysoka (integralność krytyczna) | Obowiązek przechowywania; manipulacja = ryzyko podatkowe. |
| A2 | Dane osobowe (użytkownicy, kontrahenci — osoby fizyczne, rachunki bankowe) | Wysoka (RODO) | Szyfrowanie pól wrażliwych (ADR-018). |
| A3 | Poświadczenia KSeF (tokeny, certyfikaty) per tenant | Krytyczna | Umożliwiają wystawianie faktur w imieniu firmy. |
| A4 | Klucze kryptograficzne (KEK, DEK, klucze podpisu JWT, Data Protection) | Krytyczna | Utrata KEK = utrata danych; wyciek = odszyfrowanie danych. |
| A5 | Konta i sesje użytkowników (hasła, sekrety TOTP, refresh tokeny, klucze API) | Krytyczna | — |
| A6 | Audit log | Wysoka (integralność) | Łańcuch hashy (ADR-019). |
| A7 | Załączniki (skany, PDF) | Wysoka | Szyfrowane po stronie aplikacji (ADR-027). |
| A8 | Kopie zapasowe tenantów | Krytyczna | Szyfrowane (ADR-036). |

## 2. Granice zaufania

| ID | Granica | Opis |
|---|---|---|
| TB1 | Klient (przeglądarka SPA / klient API) ↔ API | Internet/LAN; jedyny publiczny punkt wejścia. |
| TB2 | API ↔ PostgreSQL | Rola aplikacyjna bez BYPASSRLS; TLS. |
| TB3 | API ↔ KSeF / MF (Biała Lista, bramki JPK) / NBP / VIES | Usługi zewnętrzne; odpowiedzi traktowane jako niezaufane. |
| TB4 | API ↔ storage plików (FS / S3 / MinIO / Blob) | Pliki szyfrowane przed zapisem. |
| TB5 | API ↔ SMTP | Wysyłka e-mail (reset hasła, faktury). |
| TB6 | Joby w tle (Quartz, outbox) ↔ baza | Działają bez użytkownika; kontekst tenanta ustawiany jawnie. |
| TB7 | API ↔ LLM (Ollama/Azure OpenAI, opcjonalnie) | Treść dokumentów niezaufana (prompt injection). |

## 3. Diagram przepływu danych

```mermaid
flowchart LR
    U[Użytkownik / księgowa<br/>przeglądarka SPA] -- "HTTPS, cookie BFF (TB1)" --> API
    C[Klient API / integracja] -- "HTTPS, JWT / klucz API (TB1)" --> API
    subgraph Serwer
        API[MojeKpir.Api<br/>+ joby w tle]
        DB[(PostgreSQL<br/>RLS)]
        FS[(Storage plików)]
    end
    API -- "SQL/TLS (TB2)" --> DB
    API -- "pliki szyfrowane (TB4)" --> FS
    API -- "HTTPS (TB3)" --> KSEF[KSeF API]
    API -- "HTTPS (TB3)" --> MF[Biała Lista / MF]
    API -- "HTTPS (TB3)" --> NBP[API NBP]
    API -- "HTTPS (TB3)" --> VIES[VIES]
    API -- "SMTP/TLS (TB5)" --> SMTP[Serwer SMTP]
    API -. "opcjonalnie (TB7)" .-> LLM[LLM]
```

## 4. Zagrożenia

Status: `Planowana` (mitygacja zaplanowana w etapie), `Wdrożona`, `Zaakceptowane ryzyko`.

| ID | STRIDE | Komponent | Opis | Mitygacja | Etap | Status |
|---|---|---|---|---|---|---|
| T01 | S | Logowanie | Przejęcie konta (credential stuffing, brute force) | Lockout, rate limiting, MFA TOTP obowiązkowe dla Owner/Accountant, HIBP | 02a, 02d | Planowana |
| T02 | S | Refresh token | Kradzież i ponowne użycie refresh tokenu | Rotacja z wykrywaniem reuse (unieważnienie rodziny), hash w bazie | 02a | Planowana |
| T03 | I | Multi-tenancy | Odczyt danych innego tenanta (IDOR / BOLA) | Tenant z tokenu, global query filter + RLS, 404 dla obcych zasobów, manifest bezpieczeństwa | 02b | Planowana |
| T04 | E | Autoryzacja | Wykonanie operacji bez uprawnienia (BFLA) | Deny by default, `AuthorizationBehavior` + polityka endpointu, test kompletności | 02b | Planowana |
| T05 | T | Księga | Modyfikacja zamkniętego okresu / wpisów zaksięgowanych | Append-only, storno, blokady okresów, step-up przy odblokowaniu, audyt | 07a | Planowana |
| T06 | R | Audyt | Zaprzeczenie wykonania operacji / usunięcie śladów | Audit log append-only z łańcuchem hashy, trigger blokujący UPDATE/DELETE | 02c | Planowana |
| T07 | I | Dane w spoczynku | Wyciek kopii bazy ujawnia tokeny KSeF / rachunki | Envelope encryption (KEK/DEK), blind index | 02c | Planowana |
| T08 | I | Logi | Dane wrażliwe w logach technicznych | Maskowanie przy destrukturyzacji, testy maskowania | 02c | Planowana |
| T09 | T | API | Mass assignment, spreparowane dane wejściowe | Osobne modele wejściowe, FluentValidation, limity rozmiarów | 01b | Planowana |
| T10 | T/D | Upload | Złośliwe pliki (polyglot, malware, zip bomb) | Whitelista po sygnaturze, limit rozmiaru, `IMalwareScanner`, `Content-Disposition: attachment` | 05d, 13a | Planowana |
| T11 | D | API | Wyczerpanie zasobów (flood, kosztowne zapytania) | Rate limiting per IP/user/tenant, paginacja kursorowa, limity | 01b, 14a | Planowana |
| T12 | T | Operacje tworzące | Duble faktur/wysyłek przy ponowieniu | Idempotency-Key, `If-Match` | 02b | Planowana |
| T13 | S/T | Integracje (TB3) | Spreparowane odpowiedzi usług zewnętrznych / MITM | TLS, walidacja odpowiedzi i XSD, zapis dowodu weryfikacji | 04b, 06b | Planowana |
| T14 | I | Webhooki | SSRF przez adres webhooka | Blokada adresów prywatnych/link-local/metadata, tylko HTTPS, rozwiązywanie DNS przed połączeniem | 12b | Planowana |
| T15 | S/T | Przeglądarka | XSS → kradzież sesji, CSRF | Sesja cookie `HttpOnly; Secure; SameSite=Strict`, brak tokenów w JS, nagłówek CSRF, CSP + Trusted Types | 02f, F0, F13 | Planowana |
| T16 | E | AI | Prompt injection z treści dokumentu | Model tylko proponuje, whitelista narzędzi, walidacja schematu wyjścia, człowiek zatwierdza | 17a | Planowana |
| T17 | T | Łańcuch dostaw | Złośliwa/podatna zależność, zmiana licencji | ADR-006, SBOM, Dependabot, `--vulnerable`, CodeQL, Trivy, gitleaks | 00a, 00c | Szkic (00c, do weryfikacji CI) |
| T18 | I | Sekrety | Sekret w repozytorium lub obrazie | Zero sekretów w repo, gitleaks w CI, konfiguracja 12-factor | 00c | Szkic (00c, do weryfikacji CI) |
| T19 | D/I | Klucze | Utrata lub wyciek KEK | Procedura backupu KEK, rotacja, Key Vault w chmurze | 02c, 15a | Planowana |
| T20 | E | Joby w tle | Job działający z obejściem RLS | Kontekst tenanta ustawiany jawnie, brak BYPASSRLS, `IgnoreTenantFilter` audytowany | 01c, 02b | Planowana |
| T21 | S/T | Płatności | Podmiana rachunku (BEC) w paczce przelewów | Weryfikacja Biała Lista/MPP, step-up, ostrzeżenia blokujące | 11c | Planowana |
| T22 | I | API — błędy | Wyciek treści wyjątków, stack trace, typów wewnętrznych w odpowiedziach HTTP | `UseExceptionHandler` + ProblemDetails (RFC 9457) bez `detail`/`exception`, tylko `traceId`; `UseStatusCodePages`; testy `ProblemDetailsTests` | 00b | Wdrożona |
| T23 | I | API — metadane | Ujawnienie powierzchni API i wersji serwera (OpenAPI/Scalar, nagłówek `Server`, szczegóły health checków) | OpenAPI/Scalar tylko poza Production i przy `OpenApi:Enabled=true`; `AddServerHeader=false`; `/health/*` bez szczegółów poza Development; testy `SecurityHeadersTests`, `OpenApiTests`, `HealthDisclosureTests` | 00b | Wdrożona |
| T24 | S/T/I | API — przeglądarka | Clickjacking, MIME sniffing, wyciek Referer, nadużycie funkcji przeglądarki, downgrade do HTTP | NetEscapades: `nosniff`, `Referrer-Policy: no-referrer`, `X-Frame-Options: DENY`, restrykcyjna `Permissions-Policy`, CSP `default-src 'none'; frame-ancestors 'none'` (Scalar bez CSP tylko poza produkcją); HSTS + HTTPS redirection poza Development | 00b | Wdrożona |
| T25 | S | Reverse proxy | Podszycie się pod adres IP/schemat przez `X-Forwarded-*` | `ForwardedHeaders` z pustą listą zaufanych proxy/sieci (konfiguracja `ForwardedHeaders:KnownProxies/KnownNetworks`) | 00b | Wdrożona |
| T26 | D | API | Duże ciała żądań | Kestrel `MaxRequestBodySize` = 1 MB globalnie (upload z osobnym limitem od 05d) | 00b | Wdrożona |
| T27 | T | Łańcuch dostaw | Podmieniona zależność/akcja/obraz bazowy, złośliwy pakiet | Lock-files + `--locked-mode`, akcje CI przypięte do SHA, Dependabot, `dotnet list package --vulnerable`, SBOM CycloneDX, Trivy (obraz+config), gitleaks jako binarka z SHA-256, licencje wg ADR-006 | 00c | Wdrożona (CI do potwierdzenia na GitHub) |
| T28 | E | Kontener API | Ucieczka/eskalacja z kontenera | Obraz bez powłoki, non-root (`USER $APP_UID`), `read_only` + tmpfs, `cap_drop: ALL`, `no-new-privileges`, porty tylko `127.0.0.1`; rola DB `mojekpir_app` bez BYPASSRLS | 00c | Wdrożona (uruchomienie do weryfikacji lokalnie) |
| T29 | I | Outbox/inbox | Wyciek danych przez payload zdarzenia lub szczegóły błędu w `last_error` | Payload zdarzenia niesie tylko ID i dane konieczne (`sealed record` z typami prostymi, SharedKernel); `last_error` to stały, ogólny komunikat bez treści wyjątku (`OutboxRunner`); tabele `outbox_messages`/`inbox_consumed` to tabele systemowe bez RLS — decyzja o RLS dla nich do ADR-015 (02b) | 01c | Wdrożona (payload/`last_error`); RLS — decyzja odłożona |
| T30 | E | Migracje | API migrujące bazę samodzielnie (eskalacja uprawnień przez rolę owner) | `Database.Migrate(Async)` zbanowany globalnie (`BannedSymbols.txt`, RS0030) poza harnessem testowym; migracje wyłącznie przez serwis `migrator` (rola `mojekpir_owner`), API łączy się tylko rolą `mojekpir_app` | 01c | Wdrożona |
| T31 | S | Uwierzytelnianie | Credential stuffing / brute force | Lockout (5/15 min), limit per IP (`auth-strict`) i per konto (hash e-maila), opcjonalny HIBP, hash PBKDF2 210k | 02a | Wdrożona (testy `AuthFlowTests`, `RateLimitTests`) |
| T32 | I | Uwierzytelnianie | Enumeracja kont (rejestracja, forgot, resend, login, czas odpowiedzi) | Identyczne odpowiedzi 202/401, hash „atrapy”, ujawnienie „niepotwierdzony” dopiero po poprawnym haśle | 02a | Wdrożona (porównanie status+nagłówki+body) |
| T33 | E | JWT | Algorytm `none`, podmiana `kid`/klucza, HS256 z publicznym kluczem | `ValidAlgorithms=[ES256]`, `RequireSignedTokens`, klucze wyłącznie z `JwtKeyProvider` | 02a | Wdrożona (`AuthenticationSecurityTests`) |
| T34 | T | Refresh token | Kradzież i ponowne użycie tokenu | Jednorazowy, hash SHA-256, rotacja, reuse → odwołanie rodziny + alarm e-mail | 02a | Wdrożona |
| T35 | R | Uwierzytelnianie | Brak śladu zdarzeń logowania | Audyt udanych i nieudanych komend; strumień zdarzeń bezpieczeństwa w logach i metrykach bez danych osobowych (ADR-103) | 02a/02c/14a | Wdrożona (`ZdarzeniaBezpieczenstwaApiTests`) |
| T36 | I | Sekrety | Tokeny e-mail w ładunku outboxa (baza) | Tokeny krótkotrwałe i jednorazowe; ładunek poza logami; szyfrowanie kolumny — do rozważenia w 02c | 02a | Ryzyko zaakceptowane (BACKLOG) |
| T37 | E | Izolacja tenantów | IDOR/BOLA: dostęp do zasobów obcej firmy | Trzy warstwy (token/membership, filtr EF, RLS); obcy zasób = 404; harness testów izolacji (`TenancyFlowTests`, `RowLevelSecurityTests`) | 02b | Wdrożona |
| T38 | T | Izolacja tenantów | Zapis do obcego tenanta / bez kontekstu | `TenantSaveChangesInterceptor` (`CrossTenantWriteException`), RLS `WITH CHECK`, brak BYPASSRLS | 02b | Wdrożona |
| T39 | E | Role własne | Eskalacja uprawnień przez tworzenie/przypisywanie ról | Rola ⊆ uprawnienia wykonującego, role systemowe niezmienialne, ostatni Owner chroniony | 02b | Wdrożona |
| T40 | S | Przełączanie firmy | Token z `tid` firmy bez członkostwa | `switch-tenant` weryfikuje aktywne członkostwo; każde żądanie sprawdza członkostwo i uprawnienia (usunięcie/zawieszenie działa od razu w procesie, ≤30 s między instancjami) | 02b | Wdrożona |
| T41 | I | Pula połączeń | Przeciek kontekstu tenanta między żądaniami | `set_config` przy każdym otwarciu połączenia + reset puli (test) | 02b | Wdrożona |
| T42 | T | Idempotencja | Powtórzenie/wyścig komendy | Klucz per tenant+użytkownik, hash treści, unikalny indeks, 409/422 | 02b | Wdrożona |
| T43 | I | Dane w spoczynku | Odczyt wrażliwych pól z bazy/backupu | AES-256-GCM per tenant z AAD (tenant|cel|rekord), DEK owinięte KEK poza bazą; blind index zamiast jawnego wyszukiwania | 02c | Wdrożona (infrastruktura; konsumenci od 02d) |
| T44 | R | Audyt | Wyparcie się operacji / brak śladu | Audyt wszystkich komend w transakcji + porażki osobno; kto/co/kiedy/IP/wynik | 02c | Wdrożona |
| T45 | T | Audyt | Modyfikacja/usunięcie wpisów audytu | Append-only (brak UPDATE/DELETE dla app, trigger także dla ownera), łańcuch hashy + głowa, weryfikacja endpointem | 02c | Wdrożona (manipulacja ownera wykrywana, nie blokowana) |
| T46 | I | Logi | Hasła, tokeny, rachunki w logach | Polityka destrukturyzacji, brak treści żądań w `LoggingBehavior`, test logów end-to-end | 02c | Wdrożona |
| T47 | D/I | Klucze | Utrata lub wyciek KEK | Kopia osobno od bazy, rotacja KEK bez utraty danych, runbook wycieku (OPERATIONS §4, §6) | 02c, 14a | Wdrożona (`RotacjaKluczyTests`); procedury kopii nie ćwiczono |
| T48 | E | Rotacja kluczy | Pozostawienie danych pod starym DEK | Zadanie `klucze-przeszyfrowanie` i `IReencryptable`; test sprawdza każdą kolumnę z szyfrogramem, a strażnik wykrywa nową bez obsługi. Do 14a-2 zadanie nie było uruchamiane | 02c, 14a | Wdrożona (`RotacjaKluczyTests`, `KontrolaSzyfrogramow`) |
| T49 | S | MFA | Brute force kodów TOTP / kodów odzyskiwania | Lockout 5/15 min, rate limit `auth-strict`, identyczna odpowiedź | 02d | Wdrożona |
| T50 | S | MFA | Powtórzenie przechwyconego kodu TOTP | `OstatniKrok` (kod z użytego kroku odrzucany), kody odzyskiwania jednorazowe | 02d | Wdrożona |
| T51 | E | Role uprzywilejowane | Owner/Accountant bez MFA | `403 mfa_wymagane` dla żądań firmy, zakaz wyłączenia MFA dla ról uprzywilejowanych | 02d | Wdrożona |
| T52 | E | Operacje krytyczne | Użycie skradzionej sesji do operacji wrażliwych | `[RequiresStepUp]` (świeże `auth_time`), klucz API nie spełnia step-upu | 02d | Wdrożona |
| T53 | E | Klucze API | Eskalacja przez klucz / użycie do zarządzania | Zakres ∩ uprawnienia twórcy (przy tworzeniu i użyciu), allowlista `[AllowApiKey]`, wygasanie obowiązkowe | 02d | Wdrożona |
| T54 | I | Klucze API | Wyciek sekretu klucza z bazy/logów | Tylko hash SHA-256 + prefiks, sekret pokazywany raz, `FixedTimeEquals`, maskowanie w logach | 02d | Wdrożona |
| T55 | T | Przeglądarka/BFF | CSRF na sesji cookie | `SameSite=Strict` + token antiforgery w `X-CSRF` dla metod zmieniających stan; Bearer/ApiKey poza zakresem | 02f | Wdrożona |
| T56 | I | Przeglądarka/BFF | Kradzież tokenów przez XSS | Brak tokenów w JS/odpowiedziach; ciasteczko `HttpOnly; Secure; __Host-`; CSP z nonce + Trusted Types | 02f | Wdrożona (CSP do potwierdzenia z Angular) |
| T57 | S | Przeglądarka/BFF | Session fixation | Rotacja uchwytu po logowaniu/MFA/step-upie/zmianie firmy, hash uchwytu w bazie | 02f | Wdrożona |
| T58 | T | SPA | Clickjacking, cache poisoning `index.html` | `frame-ancestors 'none'`, `X-Frame-Options: DENY`, `index.html` `no-store`, nonce per odpowiedź | 02f | Wdrożona |
| T59 | E | Pluginy (DLL) | Podmiana pliku DLL między sprawdzeniem SHA-256 a załadowaniem (TOCTOU), plugin spoza allowlisty, uprawnienia niezadeklarowane w manifeście | Allowlista `Plugins:Allowed`, wersja kontraktu, SHA-256 w manifeście, **ładowanie ze zweryfikowanych bajtów** (`LoadFromStream`), `entryAssembly` bez separatorów i w katalogu pluginu, uprawnienia ⊆ manifest, izolowany `AssemblyLoadContext`; plugin nie omija RLS/authz (testy `PluginIntegrationTests`) | 28a, 14a | Wdrożona |
| T60 | T/I | Pola własne (JSONB) | Wstrzyknięcie SQL przez klucz/wartość filtra, wyrażenie regularne pola (ReDoS), NUL/surogaty w wartości → 500 | Filtr = `FromSqlRaw` z samymi stałymi fragmentami i parametrami (`CustomFieldsQueryExtensions`), max 5 filtrów, wartość ≤ 200 znaków, klucz tylko z definicji przeszukiwalnych, regex `NonBacktracking` + timeout, `IsStorableText` (bez NUL i samotnych surogatów); fuzz `FilterPlanFuzzTests`, `PolaWlasneFuzzTests` | 28b, 14a | Wdrożona |
| T61 | I | Akcje własne — webhook | SSRF: adresy prywatne/link-local/metadane, DNS rebinding, przekierowania, literały IP w alternatywnych notacjach | `WebhookUrlPolicy` (https:443, bez userinfo/fragmentu, nazwa DNS, allowlista hostów — domyślnie pusta), `SafeWebhookTransport` (jedno rozwiązanie DNS, wszystkie adresy publiczne, połączenie z konkretnym IP, bez przekierowań i proxy), HMAC-SHA256 z znacznikiem czasu; fuzz `WebhookPolicyFuzzTests`; limit `heavy` na uruchamianie | 28c, 14a | Wdrożona |
| T125 | T/R/D | Załączniki — złośliwa treść wykryta po wgraniu, usuwanie dowodów, wyszukiwanie | Ponowny skan (`POST /zalaczniki/{id}/skanuj`) przenosi zainfekowaną wersję (i każdą o tej samej treści) do kwarantanny: treść nie jest serwowana nikomu, hash SHA-256 weryfikowany przy każdym odczycie; usunięcie przed końcem retencji odrzuca reguła domeny (retencja liczona z polityki także w chwili usuwania, tylko wydłużana), po retencji usuwa wyłącznie właściciel firmy (`zalaczniki.usun-po-retencji`), job retencji tylko raportuje i zapisuje w audycie; wyszukiwanie przez zapytania parametryzowane (tokeny tylko litery i cyfry), RLS + jawny `tenant_id`, limit wyników i długości frazy; zmiany tagów/opisu/skanu audytowane | 13a | Wdrożona (ClamAV z prawdziwym demonem do sprawdzenia lokalnie, O-13a-13) |
| T62 | T/D | Załączniki — upload | Plik polyglot/złośliwy, path traversal w nazwie, nazwy zarezerwowane Windows, RTL override, samotne surogaty (500 przy zapisie), zbyt duży upload | Strumieniowy multipart z limitami pól, typ po sygnaturze, `NazwaPliku.Sanityzuj` (ostatni segment, bez znaków sterujących/formatujących/separatorów linii, bez samotnych surogatów, obcięcie bez rozcinania par, bez końcowych kropek, prefiks `_` dla CON/NUL/…), nazwa tylko do wyświetlania (klucz obiektu = skrót treści), `Content-Disposition: attachment` + `nosniff` + `no-store`, skaner AV, limit rozmiaru, limit `heavy` per użytkownik; fuzz `NazwaPlikuFuzzTests` | 13a, 14a | Wdrożona |
| T63 | T | Raporty — eksport | Wstrzyknięcie formuł (CSV/XLSX injection), wstrzyknięcie nagłówków przez nazwę pliku, nadmierny eksport | CSV: apostrof przed `= + - @ TAB CR`; XLSX: zawsze `inlineStr`, znaki sterujące usuwane; nazwa pliku = kod raportu + znacznik czasu; limit wierszy; uprawnienie `raporty.eksport`; audyt; limit `heavy` | 12a, 14a | Wdrożona |
| T64 | E/I | Serwer MCP | Ucieczka z `Mcp:UploadRoots` przez dowiązanie katalogu, niepoprawne typy argumentów (wyjątek zamiast błędu), prompt injection z danych | Rozwiązywanie dowiązań **na każdym segmencie** ścieżki (także korzenia), błąd narzędzia dla niepoprawnych typów, tryb odczytu domyślnie, `confirm` dla destrukcyjnych, redakcja sekretów, dane jako `<untrusted-data>`, MCP tylko przez REST API (brak własnych uprawnień) | 17c, 14a | Wdrożona |
| T65 | D | Limity żądań | Globalny limit „per użytkownik” faktycznie liczony per IP (limiter przed uwierzytelnieniem), brak osobnych limitów dla kosztownych operacji (upload, eksport/uruchomienie raportu, uruchomienie akcji/webhooka) | `UseAuthentication` przed `UseRateLimiter` (partycja `user:{sub}`), polityka `heavy` (`RateLimiting:HeavyPermitPerMinute`, domyślnie 30/min) na uploadach, `raporty/*/wykonaj|eksport`, `akcje/wlasne/*/uruchom`; testy `HardeningRateLimitTests` | 01b, 14a | Wdrożona |
| T66 | D/I | Walidacja wejścia | Znak NUL / niepoprawny Unicode w polach tekstowych lub parametrach zapytań → błąd 500 (wyciek istnienia ścieżki, DoS logów) | `InvalidTextExceptionHandler`: `PostgresException` 22021/22P05 i `EncoderFallbackException` → 400 `zadanie.niepoprawny_tekst`, bez treści wyjątku; walidacja pól własnych; testy `NieprawidlowyTekstTests` | 14a | Wdrożona |
| T67 | S/T | Przeglądarka — izolacja | Ataki cross-origin (Spectre, `window.opener`, osadzanie zasobów API przez obcą stronę), CORS | `Cross-Origin-Opener-Policy: same-origin`, `Cross-Origin-Resource-Policy: same-origin`; brak middleware CORS (obcy origin nie dostaje `Access-Control-*`, preflight odrzucony) — test; whitelista origin dopiero gdy pojawi się realna potrzeba (BACKLOG) | 14a | Wdrożona |
| T68 | I/T | Powiadomienia i kalendarz | Odczyt lub zmiana cudzej skrzynki (inny użytkownik tej samej firmy lub inna firma); link w powiadomieniu prowadzący poza aplikację (open redirect, `javascript:`) | Każde zapytanie skrzynki filtruje po `ICurrentUser.UserId` (cudze → 404), RLS po tenancie, klucz API bez użytkownika → 403; link walidowany w domenie jako ścieżka względna (`/…`, bez `//`, `\`, schematu); testy izolacji `PowiadomieniaIsolation`, `KalendarzTests` | 12b | Wdrożona |
| T69 | T/D | Przypomnienia i e-mail | Wstrzyknięcie nagłówków/struktury ładunku e-mail przez tytuł terminu; zalew skrzynki duplikatami lub bez końca; błędny termin podatkowy przedstawiony jako przepis | Treść czyszczona ze znaków sterujących, e-mail tylko przez outbox i `IEmailSender`; klucz deduplikacji z unikalnym indeksem, limity (terminy, przypomnienia, retencja przeczytanych); źródła terminów mają `Status`, niezweryfikowane są oznaczane w API/UI, a wbudowany katalog podatkowy jest pusty (V-12b-1) | 12b | Wdrożona |
| T70 | T/E/D | Układy interfejsu (ADR-062) | JSON układu jako wektor DoS (rozmiar, głębokość, liczba elementów); XSS przez etykiety, podpowiedzi i nazwy układów; ukrycie pola wymaganego w celu ominięcia walidacji; podniesienie uprawnień przez układ (dostęp do pola); zapis układu firmy bez uprawnień; odczyt/zmiana cudzego układu osobistego | Limity: 64 KB, głębokość parsera 8, 10 zakładek, 50 sekcji, 400 pól, siatka 12; etykiety bez `<`, `>` i znaków sterujących, renderowane wyłącznie jako tekst (interpolacja Angulara), nigdy HTML; pole wymagane bez wartości domyślnej nie może być ukryte; układ zmienia tylko prezentację (uprawnienia filtruje serwer, `tylkoDoOdczytu` może tylko zaostrzyć); `uklady.firma` dla zakresu firmy, układ osobisty tylko właściciela (cudzy → 404), RLS; testy `UkladyUiTests`, `UkladInterfejsuIsolation`, `UkladWalidatorTests` | 35 | Wdrożona |
| T70 | E/R/D | Klucze API — zapisy (agent MCP/integracje) | Wyciek lub nadużycie klucza z uprawnieniami zapisu: masowe zmiany danych, obejście kontroli „tylko człowiek”, brak rozróżnienia agenta w audycie | Allowlista `[AllowApiKey]` świadomie rozszerzona o wybrane zapisy; poza nią klucze, role/członkowie/zaproszenia, backup/restore, RODO, webhooki i akcje własne, administracja, konto/MFA; uprawnienia klucza = zakres ∩ twórca, zapis nadal wymaga uprawnienia endpointu; audyt z kanałem `ApiKey` i id klucza; limit zapisów per klucz (`RateLimiting:ApiKeyWritePermitPerMinute`); manifest allowlisty w `ApiKeyAllowlistTests` (zmiana = świadoma decyzja); odwołanie klucza i wygaśnięcie | 17c-2 (ADR-058) | Wdrożona |
| TB1 | E/I | Biuro rachunkowe — operator czyta/zapisuje firmę bez zgody lub po jej cofnięciu | Dostęp pochodny wyliczany przy KAŻDYM żądaniu (operator aktywny × powiązanie aktywne × macierz ∩ sufit klienta), bez cache; odwołanie działa natychmiast także dla żywego tokenu; rola Owner i uprawnienia `TylkoWlasciciel` nigdy nie są nadawane; `Privileged=true` → MFA; klucze API nie dostają dostępu pochodnego. Testy: BiuroTests (odwołanie + reuse tokenu, zmiany grup, zawieszenie operatora). |
| TB2 | I/E | Biuro — wyciek między biurami (oracle istnienia, cudzy klient) | RLS po `app.current_biura` (członkostwo liczone przez serwer), brak FK do `biura` z tabel powiązań, nie-członek dostaje 404 nieodróżnialne od nieistniejącego (scenariusze izolacji), macierz/dashboard tylko dla biura wywołującego. Testy: BiuroIsolationScenarios, BiuroRlsTests. |
| TB3 | T/S | Biuro — fałszowanie zgody (biuro podpisuje za klienta lub odwrotnie), wskrzeszenie odwołanego powiązania | Trigger `biuro_powiazania_guard`: zgodę klienta i sufit ról ustawia tylko kontekst firmy (nie operator tego biura), zgodę biura tylko operator poza kontekstem firmy; Aktywne wymaga obu zgód; Odwołane nieodwracalne; step-up przy łączeniu/odłączaniu. Testy: BiuroRlsTests (surowy SQL). |
| TB4 | R | Biuro — brak rozliczalności działań operatora w firmie klienta | Aktor `OfficeOperator` + id biura w audycie (hash obejmuje `biuro_id`), odczyty operatora audytowane (`OfficeReadAuditBehavior`), „Dostęp biura” dla właściciela firmy. |
| TB5 | E | Biuro — eskalacja wewnątrz biura (operator nadaje sobie rolę właściciela, usuwa ostatniego właściciela, zaprasza z wyższą rolą) | Strażnik `MozeNadac` + ochrona ostatniego właściciela w warstwie aplikacji (RLS nie porównuje starej/nowej wartości — ryzyko rezydualne w ADR-063). |
| TB6 | S | Biuro — przejęcie zaproszenia do biura | Token jednorazowy, hash w bazie, związany z e-mailem konta akceptującego, MFA, widoczność wiersza przez GUC z hashem. |
| T71 | T/D/I | Odczyt dokumentów (OCR) | Złośliwy PDF/obraz (bomba dekompresji, ogromne wymiary, ReDoS w regexach, wstrzyknięcie argumentów/ścieżek do Tesseract), wyciek treści dokumentu, zalew zadań, potraktowanie szkicu jako księgowania | Limity rozmiaru/stron/linii/wymiarów, timeouty z zabiciem drzewa procesów, regexy z timeoutem, proces bez powłoki (`ArgumentList`, czyste środowisko, katalog 0700), whitelist języka; wynik szyfrowany, RLS, retencja; limit otwartych zadań i rate limit; szkic = propozycja, akceptuje człowiek (bez klucza API); brak LLM (prompt injection N/A) | 17a | Wdrożona |
| T75 | T/I/D | Wykaz VAT i VIES (ADR-095) | Podszycie się pod usługę albo awaria odczytana jako wynik; wyciek NIP i rachunku kontrahenta przez adres żądania; SSRF; zużycie wspólnego limitu przez jedną firmę; sfałszowanie dowodu | HTTPS bez przekierowań, adres tylko z konfiguracji, limit rozmiaru; każda nieoczekiwana odpowiedź = „Nieustalony”; brak adresów w logach i śladach, pamięć pod skrótem zapytania; polityka limitu `heavy`, liczniki dobowe i bezpiecznik (podział limitu między firmy: O-04b-7); dowód chroniony triggerem i uprawnieniami kolumn | 04b | Wdrożona |

## 5. Zmiany per etap

| Etap | Data | Zmiana |
|---|---|---|
| 00a | 2026-11-26 | Utworzenie szkieletu: aktywa, granice zaufania, diagram, zagrożenia T01–T21 (mitygacje planowane). |
| 00b | 2026-11-26 | Host API: T22–T26 (Information Disclosure, nagłówki bezpieczeństwa, forwarded headers, limit ciała żądania) — wdrożone i pokryte testami integracyjnymi. NuGetAudit (`low`, jako błąd) dla T17. |
| 01c | 2026-11-27 | EF Core/outbox/inbox/Quartz: T29 (payload minimalny, `last_error` bez szczegółów wyjątku), T30 (migrator jako jedyny wykonawca migracji, rola owner odseparowana, `Database.Migrate` zbanowany w API). T20 częściowo: klaster Quartz bez duplikacji wykonania potwierdzony testem (`QuartzTests`); kontekst tenanta dla jobów iterujących po tenantach — nadal 02b. |
| 02a | 2026-11-27 | Tożsamość: T31–T36 (credential stuffing, enumeracja, JWT, refresh reuse, audyt, tokeny w outboxie). |
| 02b | 2026-11-27 | Multi-tenancy: T37–T42 (izolacja trzywarstwowa, zapis cross-tenant, eskalacja przez role własne, przełączanie firmy, pula połączeń, idempotencja). |
| 02c | 2026-11-27 | Szyfrowanie kopertowe i audyt: T43–T48. T35 (repudiation) domknięte audytem zdarzeń uwierzytelniania. |
| 02d | 2026-11-27 | MFA i klucze API: T49–T54. |
| 02f | 2026-11-27 | Przeglądarka/BFF: T55–T58. |
| 14a (część bez przepisów) | 2026-12-12 | Przegląd powierzchni dodanych od 28a: pluginy, pola własne (filtry JSONB), webhooki (SSRF), załączniki, eksport raportów, MCP. Nowe T59–T67; znaleziska i poprawki: samotne surogaty/zarezerwowane nazwy w nazwie pliku, NUL w polach i filtrach (500 → 400), limiter globalny liczony per IP zamiast per użytkownik, brak limitów dla kosztownych endpointów, TOCTOU przy ładowaniu pluginu, ucieczka MCP przez dowiązany katalog, niepoprawne typy argumentów MCP, brak COOP/CORP. Pozostałe punkty ASVS/DAST/rotacja kluczy → ADR-053, BACKLOG O-14a-*. |
| 17c-2 | 2026-12-12 | Klucze API: kontrolowane zapisy (ADR-058). Nowe T70. |
| 38 | 2026-12-12 | Biuro rachunkowe (ADR-063): nowe TB1–TB6 (prefiks TB, bo numeracja T7x jest już zajęta); ryzyka rezydualne opisane w ADR-063 (kontrole wewnątrz biura w aplikacji, konflikt interesów właściciela firmy będącego operatorem tego biura). |
| 17a (OCR) | 2026-12-12 | Moduł `Ocr`: T71 (niezaufane pliki, procesy zewnętrzne, retencja wyniku); ADR-060. |
| 04b | 2026-12-24 | Wykaz podatników VAT i VIES: nowe T75; ADR-095. |


## Etap 29 — agent AI (ADR-065)

| ID | Zagrożenie | Środek |
|---|---|---|
| T68 | Prompt injection: treść danych (np. nazwa kontrahenta) każe modelowi zatwierdzić/wykonać zapis | Model nie ma narzędzia zatwierdzenia; zatwierdzanie i wykonanie tylko w endpointach użytkownika; wyniki narzędzi opakowane jako niezaufane; test „treść z danych nie zatwierdza”. |
| T69 | Nadmierne uprawnienia agenta (eskalacja) | Agent woła publiczne REST poświadczeniami użytkownika (te same behawiory authz, step-up/MFA); destrukcyjne, step-up i wyłączone z MCP kroki tylko „ręcznie”; uprawnienie `agent.uzywaj` osobne. |
| T70 | Podmiana lub modyfikacja planu po zatwierdzeniu (TOCTOU, ręczna edycja bazy) | Skrót SHA-256 planu sprawdzany przy zatwierdzeniu i wykonaniu, szyfrogram z AAD (firma+sesja); naruszony plan nie jest wykonywany. |
| T71 | Odczyt cudzej sesji/transkryptu (inny tenant lub użytkownik) | RLS na `agent_sesje`, filtr po użytkowniku (cudza sesja → 404), transkrypt i plan szyfrowane kopertowo, poza backupem, retencja. |
| T72 | Wyczerpanie zasobów przez pętlę narzędzi (koszt, DoS) | Limity wywołań LLM/narzędzi, tokenów, czasu ściany, rozmiaru wyniku, kroków planu, żądań na minutę, sesji na użytkownika; flaga `Agent:Enabled=false`. |
| T73 | Wyciek danych do zewnętrznego dostawcy LLM; wyciek klucza | Domyślnie Ollama lokalnie; adapter Anthropic opt-in z notą o prywatności, klucz tylko z konfiguracji, brak szczegółów błędów LLM w odpowiedziach i logach. |
| T74 | I/S | Wysyłka faktur e-mailem | Wysłanie danych na obcy adres, wstrzyknięcie nagłówków, użycie serwera do spamu | Osobne uprawnienie, walidacja adresów i tematu (bez znaków sterujących), do 5 adresów, limit żądań, historia i audyt; agent AI nie wysyła (`McpExclusions`) | 05d | Wdrożona (`WydrukiFakturTests`) |

## Etap 06b — KSeF (ADR-094)

| ID | Zagrożenie | Zabezpieczenie |
|---|---|---|
| T75 | Kradzież tokenu lub certyfikatu KSeF | Szyfrowanie kopertowe z AAD firmy, brak w API, logach, audycie i kopii zapasowej; zmiana tylko przez właściciela z ponownym potwierdzeniem tożsamości (`KsefWysylkaTests`). |
| T76 | Wysyłka na złe środowisko albo bez wiedzy człowieka | Wysyłka domyślnie wyłączona, produkcja dopuszczana osobno, jawny wybór środowiska; zapis niedostępny dla klucza API i agenta AI; oznaczenie środowiska na ekranie i wydruku. |
| T77 | Podwójna wysyłka po awarii lub równoczesnym zleceniu | Unikalność aktywnej wysyłki w bazie, zamiar zapisany przed żądaniem, sprawdzenie sesji po skrócie przed ponowieniem. |
| T78 | Podszycie pod API KSeF | Adresy tylko z konfiguracji i tylko https, sprawdzanie certyfikatu TLS, klucze publiczne KSeF pobierane tym samym kanałem; przypięcie certyfikatu — O-06b-9. |
| T79 | Podmiana wysłanego pliku lub UPO | Archiwum niezmienne (trigger, brak kasowania poza usunięciem firmy), skrót SHA-256 w wysyłce i w kodzie QR. |
| T80 | Wyczerpanie limitów KSeF przez masowe zlecenia | Limit żądań na endpointach, 100 faktur na zlecenie, limit na przebieg, respektowanie `Retry-After`. |

## Etap 06c-1 — pobieranie zakupów z KSeF (ADR-097)

| ID | Zagrożenie | Zabezpieczenie |
|---|---|---|
| T81 | Ruch do KSeF mimo wyłączenia funkcji albo środowiska | Zapora w bramie sprawdza każde żądanie wg ścieżki i środowiska; oba przełączniki domyślnie wyłączone; testy. |
| T82 | Luka lub dubel po awarii, zmianie danych na granicy okna albo dwóch instancjach | Punkt zapisywany razem z fakturami, znacznik HWM, okna przyległe, dzierżawa przebiegu z xmin, unikalny numer KSeF; testy przerwania. |
| T83 | Podmieniony lub uszkodzony plik faktury | SHA-256 z listy KSeF, numer i NIP sprzedawcy, suma kontrolna numeru; niezgodny plik nie trafia do archiwum; trigger i CHECK w bazie. |
| T84 | Złośliwy XML od kontrahenta | Wspólny bezpieczny odczyt bez DTD i encji zewnętrznych, limit rozmiaru; import tworzy tylko szkic do sprawdzenia. |
| T85 | Podwójny koszt i VAT z tej samej faktury | Rozpoznanie dokumentu po numerze KSeF albo NIP, numerze i roku; jeden dokument na fakturę (xmin); testy równoczesnego importu. |
| T86 | Fałszywy numer KSeF w VAT/JPK ze środowiska testowego | Numer przechodzi na dokument tylko z produkcji. |
| T87 | Obejście uprawnień zakupów lub kontrahentów przez import | Handler sprawdza `zakupy.edycja` i `kontrahenci.edycja`; RLS i testy obcej firmy. |
| T88 | Wyczerpanie limitów KSeF przez wielokrotne zlecanie | Zlecenie tylko planuje przebieg, najmniejszy odstęp 3 minuty, `Retry-After` obowiązuje także zlecenia ręczne. |

## Etap 11c — paczki przelewów (ADR-098)

| ID | Zagrożenie | Ograniczenie |
|---|---|---|
| T89 | Podmiana rachunku kontrahenta (fałszywa wiadomość „zmieniliśmy bank”, przejęte konto) | Wykaz VAT sprawdza konkretny rachunek; nowy rachunek daje ostrzeżenie i wymaga ponownego potwierdzenia tożsamości; paczka trzyma kopię numeru i sprawdza ją przy tworzeniu pliku; zmiana ustawień ochrony też wymaga potwierdzenia. Zostaje ryzyko, że człowiek potwierdzi fałszywy rachunek. |
| T90 | Jedna osoba przygotowuje i wypuszcza przelew | Osobne uprawnienia; plik, akceptacja ryzyka i ustawienia domyślnie tylko dla właściciela; audyt każdej operacji i każdego pobrania. |
| T91 | Agent AI lub klucz API zleca wypływ pieniędzy | Mogą tylko przygotować paczkę; sprawdzenie, plik, akceptacja i realizacja są poza listą kluczy i wykluczone z MCP; testy. |
| T92 | Zmiana pliku lub treści przelewów po sprawdzeniu | Trigger w bazie, szyfrowanie, SHA-256 sprawdzany przy pobraniu. Po pobraniu plik na dysku nie jest chroniony — użytkownik porównuje skrót i dane w banku. |
| T93 | Wstrzyknięcie pola lub wiersza przez nazwę kontrahenta albo tytuł | Usuwanie separatorów, cudzysłowów i końców wiersza, kontrola długości; pliki wzorcowe w testach. |
| T94 | Zapłata dwa razy | Kontrola salda i innych paczek pod blokadą rozrachunku; test równoległego tworzenia; paczka i wyciąg wskazują tę samą płatność. |

## Etap 06c-2 — tryby offline KSeF (ADR-099)

| ID | Zagrożenie | Zabezpieczenie |
|---|---|---|
| T95 | Wyciek klucza certyfikatu Offline (podpis faktur w imieniu firmy) | Szyfrowanie kopertowe z rotacją, brak klucza w API, audycie, logach i kopii; `ksef.konfiguracja` i potwierdzenie tożsamości; poza zasięgiem kluczy API i agenta. |
| T96 | Plik w KSeF inny niż ten, którego skrót ma nabywca | Plik zamrożony przy wystawieniu, triggery w bazie, korekta techniczna tylko bez zmiany treści; test zgodności skrótu z przesłanymi bajtami. |
| T97 | Podwójne przesłanie po długiej awarii lub zgubionej odpowiedzi | Ten sam procesor co w T77, jedna faktura offline na dokument; testy zerwanego połączenia i równoczesnych zleceń. |
| T98 | Nadużycie trybu awaryjnego, by wydłużyć terminy | Komunikat wymaga podstawy, uprawnienia i potwierdzenia tożsamości; jest w audycie, a użytego nie da się unieważnić. |
| T99 | Certyfikat do logowania użyty do podpisu faktur | Przyjmujemy tylko przeznaczenie `NonRepudiation`; kontrola ważności także przy każdym podpisie. |
| T100 | Przeoczony termin przesłania | Alarmy przed terminem, w dniu i po nim, wpis w kalendarzu, przesyłanie także po terminie. |

## Etap 06c-3 — uzgodnienie z KSeF (ADR-101)

| ID | Zagrożenie | Zabezpieczenie |
|---|---|---|
| T101 | Fałszywe poczucie zgodności przy starych lub brakujących danych z KSeF | Stan „Niepelne” i uwagi z datą; „Zgodne” tylko przy liście obejmującej okres; testy. |
| T102 | Ukrycie prawdziwej różnicy wyjaśnieniem | Osobne uprawnienie, uzasadnienie, audyt, niezmienna historia (trigger); wyjaśnienie przestaje działać po zmianie danych; agent AI nie wyjaśnia. |
| T103 | Podgląd faktur lub zakupów przez osobę z samym `ksef.odczyt` | Każda strona wymaga swojego uprawnienia, także w szczegółach i raporcie; RLS; testy ról i obcej firmy. |
| T104 | Błędne powiązanie faktury z cudzym lub innym dokumentem | Program tylko proponuje; wiąże człowiek; dokument musi być z tej firmy i wolny. Równoczesne powiązanie: O-06c-3-5. |
| T105 | Dodatkowy ruch do KSeF przez listę sprzedaży | Ta sama zapora i wspólny limit co T81 i T88; domyślnie wyłączone; test przerwy po 429. |

## Etap 12a-2 — raporty układane przez użytkownika (ADR-102)

| ID | Zagrożenie | Zabezpieczenie |
|---|---|---|
| T110 | Raport firmowy ujawnia dane osobie bez uprawnienia do modułu źródłowego albo do pola wrażliwego | Uprawnienia źródła i pól sprawdzane przy liście, odczycie definicji, uruchomieniu i eksporcie, także po ich odebraniu; brak uprawnienia wygląda jak brak raportu; testy. |
| T111 | Wstrzyknięcie zapytania przez definicję lub plik z raportem | Definicja to nazwy z rejestrów i wartości, bez SQL i wyrażeń; ta sama walidacja przy zapisie, podglądzie, przywróceniu i uruchomieniu; limity kolumn, filtrów i rozmiaru. |
| T112 | Raport czyta dane innej firmy lub cudzy raport osobisty | Filtr tenanta i RLS na nowych tabelach i w źródłach; cudzy raport osobisty = 404; scenariusz izolacji. |
| T113 | Dane osobowe zostają w definicji albo w przeglądarce | Wartości filtra pola wrażliwego nie zapisuje się w definicji; w przeglądarce zostają tylko okresy, wybory i liczby raportów wbudowanych. |
| T114 | Przeciążenie serwera dużym raportem | Limit rekordów źródła i wierszy wyniku, limit żądań na uruchamianie i eksport. |

## Etap 24 — faktury cykliczne (ADR-104)

| ID | Zagrożenie | Ograniczenie |
|---|---|---|
| T115 | Automat wystawia faktury z podmienioną kwotą lub kontrahentem | Zgoda obejmuje skrót danych; każda różnica daje szkic i prośbę o nową zgodę. Włączenie wymaga potwierdzenia tożsamości. |
| T116 | Automat działa na prawach osoby, która je straciła | Uprawnienia osoby, która dała zgodę, są sprawdzane przy każdym przebiegu. |
| T117 | Agent AI lub klucz API włącza automat albo wysyła do KSeF | Uruchomienie i automat są poza listą kluczy i wykluczone z MCP; automat nie ma ścieżki do KSeF; testy. |
| T118 | Dwie faktury za ten sam termin (równoległe przebiegi, restart) | Blokada wiersza i unikalność w bazie; test równoległości. |
| T119 | Zatarcie śladu po automacie | Historia niezmienna w bazie; audyt odróżnia automat od człowieka. |

## Etap 14a-2 — bezpieczeństwo (ADR-103)

| ID | Zagrożenie | Zabezpieczenie |
|---|---|---|
| T120 | Niedziałająca rotacja po wycieku: dane zostają pod starym kluczem, szyfrogram kopiuje się do niezmiennego audytu (ADR-103) | Przeszyfrowanie w tle, maskowanie szyfrogramu w audycie, kontrola po każdym zestawie testów API. |
| T121 | Unieważniony klucz Data Protection blokuje logowanie wszystkich albo odcina KEK | Nieczytelny klucz JWT jest pomijany i powstaje nowy; plik KEK jest zapisywany ponownie nowym kluczem; testy unieważnienia. |
| T122 | Zagnieżdżony plik camt.053 zajmuje procesor na wiele minut; uszkodzony plik daje błąd 500 | Wspólny `BezpiecznyXml` z limitem zagnieżdżenia; testy odporności wszystkich parserów z limitem czasu i pamięci. |
| T123 | Token zaproszenia w logach i śladach przez ścieżkę żądania | `MaskowanieSciezek`, strażnik tras; przeniesienie tokenu do treści: O-14a2-2. |
| T124 | Sprzątanie plików kasuje potrzebne załączniki (zła baza, odtworzona kopia) | Domyślnie tylko raport, karencja, bezpiecznik liczby, blokada wspólna z zapisem, pliki nieznanych firm nietykane. |
