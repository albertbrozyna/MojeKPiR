# OWASP ASVS — stan spełnienia wymagań

Źródło numeracji: **OWASP ASVS 5.0.0**, plik `5.0/docs_en/OWASP_Application_Security_Verification_Standard_5.0.0_en.flat.json` z oficjalnego repozytorium
https://github.com/OWASP/ASVS (tag `v5.0.0`), odczyt 2026-12-25. Standard jest na licencji CC BY-SA 4.0; opisy poniżej to własne skróty, a treść wymagań czytaj w źródle.

To samoocena na podstawie kodu i testów, a nie audyt. Statusy: **Tak** — jest dowód; **Częściowo** — z opisaną luką lub bez pełnego przeglądu; **Nie**; **Nie dotyczy**; **Niesprawdzone**.

| Poziom | Wymagań | Tak | Częściowo | Nie | Nie dotyczy | Niesprawdzone |
|---|---|---|---|---|---|---|
| 1 | 70 | 46 | 10 | 2 | 9 | 3 |
| 2 | 183 | 35 | 10 | 1 | 0 | 137 |
| 3 | 92 | 0 | 0 | 0 | 0 | 92 |

## V1. Kodowanie i oczyszczanie danych

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 1.2.1 | 1 | kodowanie wyjścia HTML/XML | Tak | Angular koduje wartości w szablonach; w `web/src` brak `innerHTML` i `bypassSecurityTrust`; XML budowany przez `XDocument` |
| 1.2.2 | 1 | kodowanie danych w adresach URL | Częściowo | adresy webhooków: `WebhookUrlPolicy`; pozostałych miejsc budowania adresów nie przeglądano po kolei |
| 1.2.3 | 1 | bezpieczne tworzenie JSON | Tak | wyłącznie `System.Text.Json`; formuły w CSV/XLSX: `FormatyWymianyTests` |
| 1.2.4 | 1 | ochrona przed SQL injection | Tak | EF Core i parametry; `FromSqlRaw` tylko w `CustomFieldsQueryExtensions` ze stałymi fragmentami, test `PolaWlasneFuzzTests` |
| 1.2.5 | 1 | ochrona przed wstrzyknięciem poleceń systemu | Tak | jedyny proces zewnętrzny to Tesseract (`TesseractCliOcrEngine`, lista argumentów, walidacja języka) |
| 1.3.1 | 1 | oczyszczanie HTML od użytkownika | Nie dotyczy | program nie przyjmuje HTML |
| 1.3.2 | 1 | brak `eval` i dynamicznego kodu | Tak | brak w `src` i `web/src`; pluginy tylko z jawnej listy (ADR-045) |
| 1.3.6 | 2 | ochrona przed SSRF | Tak | `WebhookUrlPolicy` i sprawdzenie adresu IP przed połączeniem; `WebhookPolicyFuzzTests` |
| 1.3.11 | 2 | wstrzyknięcie do e-maili | Częściowo | tytuły terminów oczyszczane (T69); innych wiadomości nie sprawdzono |
| 1.5.1 | 1 | bezpieczny parser XML (XXE) | Tak | `BezpiecznyXml`, `XlsxReader`; `ParseryOdpornoscTests`, `ParseryWyciagowTests` |
| 1.5.2 | 2 | bezpieczna deserializacja | Tak | JSON do typów, nieznane pola odrzucane; `ParseryOdpornoscTests` |

## V2. Walidacja i logika biznesowa

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 2.1.1 | 1 | opisane reguły walidacji | Częściowo | walidatory w kodzie i schemat `docs/api/openapi-v1.json`; brak osobnego dokumentu |
| 2.2.1 | 1 | walidacja danych wejściowych | Tak | FluentValidation w potoku (`ValidationBehavior`), testy walidacji endpointów |
| 2.2.2 | 1 | walidacja po stronie serwera | Tak | jak wyżej; interfejs tylko ułatwia |
| 2.3.1 | 1 | kolejność kroków procesu | Tak | stany w domenie (np. `Faktura`, `PaczkaPrzelewow`), testy domenowe |
| 2.3.3 | 2 | operacja w całości albo wcale | Tak | `UnitOfWorkBehavior`, `UnitOfWorkBehaviorTests` |

## V3. Bezpieczeństwo w przeglądarce

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 3.2.1 | 1 | odpowiedzi API i pliki nie renderują się jako strona | Tak | CSP `default-src 'none'` na API, załączniki jako `attachment`; `SecurityHeadersTests`, `ZalacznikiTests` |
| 3.2.2 | 1 | tekst wyświetlany jako tekst | Tak | interpolacja Angular; brak `innerHTML` |
| 3.3.1 | 1 | ciasteczka `Secure` | Tak | `__Host-` i `Secure`; `BffTests` |
| 3.3.2 | 2 | `SameSite` | Tak | `Strict`; `BffTests` |
| 3.3.3 | 2 | przedrostek `__Host-` | Tak | `SessionCookieDefaults` |
| 3.3.4 | 2 | `HttpOnly` | Tak | `BffTests` |
| 3.4.1 | 1 | HSTS co najmniej rok | Tak | `SecurityExtensions` (365 dni, poddomeny); bez osobnego testu |
| 3.4.2 | 1 | CORS | Tak | CORS wyłączony, test braku nagłówków w `SecurityHeadersTests` |
| 3.4.3 | 2 | Content-Security-Policy | Tak | nonce dla SPA, `none` dla API; `SpaHostingTests` |
| 3.4.4 | 2 | `nosniff` | Tak | `SecurityHeadersTests` |
| 3.4.5 | 2 | polityka Referer | Tak | `no-referrer` |
| 3.4.6 | 2 | zakaz osadzania w ramce | Tak | `frame-ancestors 'none'` |
| 3.5.1 | 1 | ochrona przed CSRF | Tak | `CsrfProtection` i `SameSite=Strict`; `BffTests` |
| 3.5.2 | 1 | poleganie na preflight CORS | Nie dotyczy | ochrona nie opiera się na preflight, tylko na tokenie CSRF |
| 3.5.3 | 1 | zmiany stanu tylko metodami niebezpiecznymi | Częściowo | konwencja i przegląd wyrywkowy; brak testu pilnującego wszystkich tras GET |

## V4. API i usługi

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 4.1.1 | 1 | poprawny `Content-Type` z kodowaniem | Częściowo | JSON i HTML tak; nie sprawdzono wszystkich eksportów |
| 4.1.3 | 2 | nagłówki pośredników | Tak | pusta lista zaufanych proxy (T25) |
| 4.4.1 | 1 | WebSocket po TLS | Nie dotyczy | brak WebSocket |

## V5. Pliki

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 5.2.1 | 1 | limity rozmiaru plików | Tak | 1 MB globalnie, osobne limity uploadu; `ZalacznikiTests`, `ParseryOdpornoscTests` |
| 5.2.2 | 1 | zgodność rozszerzenia i treści | Częściowo | typ rozpoznawany po treści (`MagicBytesDetector`), lista dozwolonych; rozszerzenie nazwy nie jest z nim porównywane |
| 5.2.3 | 2 | limity po rozpakowaniu | Tak | `XlsxReader`, `BackupArchive`; bomba w `ParseryOdpornoscTests` |
| 5.3.1 | 1 | pliki użytkownika nie są wykonywane | Tak | magazyn poza katalogiem WWW, pliki zaszyfrowane |
| 5.3.2 | 1 | ścieżki plików nie od użytkownika | Tak | `StorageKey` (tylko skrót), `ZalacznikiComponentsTests` |
| 5.4.1 | 2 | nazwa pobieranego pliku | Tak | `NazwaPliku`, `NazwaPlikuFuzzTests` |
| 5.4.3 | 2 | skan antywirusowy | Częściowo | ClamAV opcjonalny, domyślnie wyłączony |

## V6. Uwierzytelnianie

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 6.1.1 | 1 | opis ochrony przed zgadywaniem haseł | Tak | ADR-013, OPERATIONS §5 |
| 6.2.1 | 1 | hasło co najmniej 8 znaków | Tak | minimum 12 (`PolitykaHasla`) |
| 6.2.2 | 1 | zmiana hasła | Tak | `ZmienHaslo`, `AuthFlowTests` |
| 6.2.3 | 1 | zmiana wymaga obecnego hasła | Tak | `ZmienHasloHandler` |
| 6.2.4 | 1 | lista najczęstszych haseł | **Nie** | sprawdzanie w HIBP jest, ale domyślnie wyłączone (`Identity:BreachCheck:Enabled=false`), a lokalnej listy brak → O-14a2-1 |
| 6.2.5 | 1 | brak reguł składu hasła | Tak | `PolitykaHasla` |
| 6.2.6 | 1 | pole hasła ukrywa znaki | Tak | `type="password"` na ekranach logowania, konta i resetu |
| 6.2.7 | 1 | wklejanie i menedżery haseł | Tak | brak blokady wklejania, atrybuty `autocomplete` |
| 6.2.8 | 1 | hasło sprawdzane bez zmian | Tak | limit 128 znaków odrzuca, a nie obcina |
| 6.2.9 | 2 | hasła do co najmniej 64 znaków | Tak | limit 128 |
| 6.2.10 | 2 | brak wymuszonej zmiany hasła | Tak | nie ma takiej reguły |
| 6.2.12 | 2 | hasła z wycieków | **Nie** | domyślnie wyłączone, jak 6.2.4 |
| 6.3.1 | 1 | ochrona przed zgadywaniem | Tak | blokada konta, limity na IP i konto; `RateLimitTests`, `AuthFlowTests` |
| 6.3.2 | 1 | brak kont domyślnych | Tak | konta tworzy rejestracja; administratora wskazuje konfiguracja. Dane demo tylko przy `Demo:Enabled` |
| 6.3.3 | 2 | wymagane MFA | Częściowo | obowiązkowe dla właściciela i księgowego, dla pozostałych dobrowolne |
| 6.4.1 | 1 | hasła i kody startowe | Nie dotyczy | program nie generuje haseł startowych |
| 6.4.2 | 1 | brak pytań pomocniczych | Tak | nie ma takiej funkcji |
| 6.4.3 | 2 | reset hasła nie omija MFA | Częściowo | reset nie loguje i nie zmienia MFA; brak osobnego testu |
| 6.5.1 | 2 | jednorazowe kody | Tak | `OstatniKrok`, kody odzyskiwania; `MfaTests` |

## V7. Sesje

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 7.2.1 | 1 | sesja sprawdzana na serwerze | Tak | `SessionStatus`, `SessionCookieAuthenticationHandler` |
| 7.2.2 | 1 | tokeny sesji dynamiczne | Tak | ES256 i losowe uchwyty |
| 7.2.3 | 1 | losowość tokenów | Tak | `RandomNumberGenerator`, 256 bitów (`RefreshTokenSecret`) |
| 7.2.4 | 1 | nowy token po logowaniu | Tak | rotacja uchwytu, `BffTests` |
| 7.3.1 | 2 | limit bezczynności | Tak | 30 min dla ciasteczka |
| 7.3.2 | 2 | najdłuższy czas sesji | Tak | 90 dni (ADR-013) |
| 7.4.1 | 1 | koniec sesji unieważnia token | Częściowo | tak, ale status sesji ma 5 s pamięci podręcznej (`SessionStatusCacheSeconds`) |
| 7.4.2 | 1 | usunięcie konta kończy sesje | Tak | `RodoStore.AnonimizujKontoAsync` odwołuje sesje i klucze API; blokady konta przez administratora nie ma |
| 7.4.3 | 2 | zakończenie innych sesji po zmianie hasła | Tak | `ZmienHasloHandler`, `ResetujHaslo` |
| 7.4.5 | 2 | administrator kończy cudze sesje | Częściowo | tylko wszystkie naraz, przez unieważnienie kluczy instancji |

## V8. Autoryzacja

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 8.1.1 | 1 | opis zasad dostępu | Tak | `docs/PERMISSIONS.md`, `docs/BIURO.md` |
| 8.2.1 | 1 | dostęp do funkcji | Tak | `AuthorizationBehavior`, `AuthenticationSecurityTests` |
| 8.2.2 | 1 | dostęp do danych (IDOR) | Tak | `TenantIsolationTests`, `KatalogBazyTests` |
| 8.3.1 | 1 | autoryzacja na serwerze | Tak | potok aplikacji i RLS w bazie |
| 8.4.1 | 2 | izolacja firm | Tak | RLS na każdej tabeli z `tenant_id` (`KatalogBazyTests`), `TenantIsolationTests` |

## V9. Tokeny samodzielne (JWT)

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 9.1.1 | 1 | podpis tokenu | Tak | `AuthenticationSecurityTests` |
| 9.1.2 | 1 | lista dozwolonych algorytmów | Tak | tylko ES256 |
| 9.1.3 | 1 | zaufane źródło kluczy | Tak | `JwtKeyProvider`, nagłówki `jku`/`x5u` nie są używane |
| 9.2.1 | 1 | okres ważności | Tak | `LifetimeValidator`, `AuthenticationSecurityTests` |

## V10. OAuth i OIDC

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 10.4.1 | 1 | adresy zwrotne OAuth | Nie dotyczy | program nie jest serwerem OAuth |
| 10.4.2 | 1 | jednorazowy kod OAuth | Nie dotyczy | jak wyżej |
| 10.4.3 | 1 | krótki czas kodu OAuth | Nie dotyczy | jak wyżej |
| 10.4.4 | 1 | dozwolone tryby OAuth | Nie dotyczy | jak wyżej |
| 10.4.5 | 1 | powtórzenie tokenu odświeżania | Nie dotyczy | jak wyżej; własne tokeny odświeżania mają wykrywanie ponownego użycia |

## V11. Kryptografia

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 11.1.1 | 2 | zarządzanie kluczami | Częściowo | rotacja i runbook (OPERATIONS §4, §6); klucze Data Protection leżą w bazie jawnie → O-14a2-5 |
| 11.1.2 | 2 | spis kluczy i algorytmów | Częściowo | tabela w OPERATIONS §4; bez certyfikatów KSeF |
| 11.3.1 | 1 | brak słabych trybów szyfrowania | Tak | AES-256-GCM; brak ECB i PKCS#1 v1.5 do szyfrowania w `src` |
| 11.3.2 | 1 | zatwierdzone szyfry | Tak | `EnvelopeEncryptionService`, `AesGcmFileCipher` |
| 11.3.3 | 2 | szyfrowanie z uwierzytelnieniem | Tak | AES-GCM z AAD; `EncryptionTests` |
| 11.4.1 | 1 | zatwierdzone funkcje skrótu | Częściowo | SHA-256; SHA-1 wymuszają protokoły HIBP i TOTP (RFC 6238) |
| 11.4.2 | 2 | skrót haseł | Tak | PBKDF2-HMAC-SHA-512, 210 000 iteracji = minimum z dodatku C standardu |
| 11.5.1 | 2 | losowość kryptograficzna | Tak | `RandomNumberGenerator`; `Random.Shared` tylko do opóźnień ponowień |

## V12. Komunikacja

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 12.1.1 | 1 | TLS 1.2/1.3 | Niesprawdzone | zależy od serwera proxy operatora; brak gotowej konfiguracji |
| 12.2.1 | 1 | TLS dla klientów | Częściowo | przekierowanie HTTPS i HSTS poza Development; `docker-compose.yml` działa lokalnie bez TLS |
| 12.2.2 | 1 | publicznie zaufany certyfikat | Niesprawdzone | po stronie operatora |
| 12.3.1 | 2 | szyfrowanie wszystkich połączeń | Częściowo | usługi zewnętrzne po HTTPS; połączenie z bazą bez TLS w `docker-compose.yml` → O-14a2-6 |

## V13. Konfiguracja

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 13.2.2 | 2 | najmniejsze uprawnienia do bazy | Tak | `KatalogBazyTests` (rola nie jest właścicielem, bez BYPASSRLS) |
| 13.4.1 | 1 | brak `.git` na serwerze | Tak | `.dockerignore`; kontener budowany w CI, w tym etapie nie sprawdzany |
| 13.4.5 | 2 | dokumentacja API i monitoring ukryte | Tak | OpenAPI domyślnie wyłączone; `HealthDisclosureTests` |

## V14. Ochrona danych

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 14.2.1 | 1 | brak danych wrażliwych w adresie | Częściowo | token zaproszenia jest w ścieżce; w logach i śladach maskowany (`LogsTests`), nowe trasy blokuje `AuthenticationSecurityTests` → O-14a2-2 |
| 14.3.1 | 1 | czyszczenie danych po wylogowaniu | Tak | kontekst sesji jest zerowany, `Clear-Site-Data: "cache"`, wpisane teksty filtrów znikają z pamięci karty (14a-3) |
| 14.3.2 | 2 | zakaz zapisu w pamięci przeglądarki | Tak | `no-store` dla `/api` i `/bff`; wyjątek: katalog tłumaczeń (`no-cache` z ETag) (14a-3) |

## V15. Kod i architektura

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 15.1.1 | 1 | terminy usuwania podatności | **Nie** | skanowanie opisane (OPERATIONS §5), terminów nie ustalono → O-14a2-4 |
| 15.1.2 | 2 | spis komponentów (SBOM) | Częściowo | `container.yml`, `license-report.sh`; w tym etapie nie uruchamiane |
| 15.2.1 | 1 | komponenty w terminie | Niesprawdzone | wymaga 15.1.1; NuGetAudit zatrzymuje budowanie przy znanej podatności |
| 15.3.1 | 1 | zwracanie tylko potrzebnych pól | Częściowo | osobne DTO; nie przeglądano pól wszystkich odpowiedzi |
| 15.3.2 | 2 | brak przekierowań w wywołaniach | Tak | `AllowAutoRedirect = false` w klientach KSeF, webhooków, wykazów i agenta |
| 15.3.3 | 2 | masowe przypisanie pól | Tak | osobne modele wejścia, nieznane pola odrzucane |

## V16. Logi i błędy

| Nr | Poz. | Wymaganie (skrót) | Status | Dowód lub luka |
|---|---|---|---|---|
| 16.2.5 | 2 | dane wrażliwe w logach | Tak | `SensitiveDestructuringPolicy`, `MaskowanieSciezek`; `LoggingMaskingTests`, `LogsTests` |
| 16.3.1 | 2 | log uwierzytelnień | Tak | udane w audycie, nieudane w zdarzeniach bezpieczeństwa; `ZdarzeniaBezpieczenstwaApiTests` |
| 16.3.2 | 2 | log odmów dostępu | Tak | jak wyżej |
| 16.3.3 | 2 | log zdarzeń bezpieczeństwa | Tak | lista w OPERATIONS §5 |
| 16.4.1 | 2 | wstrzyknięcie do logu | Tak | zapis JSON (`RenderedCompactJsonFormatter`) |
| 16.4.2 | 2 | ochrona logów | Niesprawdzone | dziennik audytu jest niezmienny; logi techniczne zabezpiecza operator |
| 16.4.3 | 2 | wysyłka logów poza serwer | Częściowo | OTLP opcjonalnie |
| 16.5.1 | 2 | ogólne komunikaty błędów | Tak | `ProblemDetailsTests` |
| 16.5.3 | 2 | bezpieczna awaria | Tak | domyślnie odmowa; wyjątek wycofuje transakcję (`UnitOfWorkBehaviorTests`) |

## Poziom 2 — jeszcze niesprawdzone

136 wymagań: 1.1.1, 1.1.2, 1.2.6, 1.2.7, 1.2.8, 1.2.9, 1.3.3, 1.3.4, 1.3.5, 1.3.7, 1.3.8, 1.3.9, 1.3.10, 1.4.1, 1.4.2, 1.4.3, 2.1.2, 2.1.3, 2.2.3, 2.3.2, 2.3.4, 2.4.1, 3.5.4, 3.5.5, 3.7.1, 3.7.2, 4.1.2, 4.2.1, 4.3.1, 4.3.2, 4.4.2, 4.4.3, 4.4.4, 5.1.1, 5.4.2, 6.1.2, 6.1.3, 6.2.11, 6.3.4, 6.4.4, 6.5.2, 6.5.3, 6.5.4, 6.5.5, 6.6.1, 6.6.2, 6.6.3, 6.8.1, 6.8.2, 6.8.3, 6.8.4, 7.1.1, 7.1.2, 7.1.3, 7.4.4, 7.5.1, 7.5.2, 7.6.1, 7.6.2, 8.1.2, 8.2.3, 9.2.2, 9.2.3, 9.2.4, 10.1.1, 10.1.2, 10.2.1, 10.2.2, 10.3.1, 10.3.2, 10.3.3, 10.3.4, 10.4.6, 10.4.7, 10.4.8, 10.4.9, 10.4.10, 10.4.11, 10.5.1, 10.5.2, 10.5.3, 10.5.4, 10.5.5, 10.6.1, 10.6.2, 10.7.1, 10.7.2, 10.7.3, 11.2.1, 11.2.2, 11.2.3, 11.4.3, 11.4.4, 11.6.1, 12.1.2, 12.1.3, 12.3.2, 12.3.3, 12.3.4, 13.1.1, 13.2.1, 13.2.3, 13.2.4, 13.2.5, 13.3.1, 13.3.2, 13.4.2, 13.4.3, 13.4.4, 14.1.1, 14.1.2, 14.2.2, 14.2.3, 14.2.4, 14.3.3, 15.1.3, 15.2.2, 15.2.3, 15.3.4, 15.3.5, 15.3.6, 15.3.7, 16.1.1, 16.2.1, 16.2.2, 16.2.3, 16.2.4, 16.3.4, 16.5.2, 17.1.1, 17.2.1, 17.2.2, 17.2.3, 17.2.4, 17.3.1, 17.3.2.

Poziomu 3 nie oceniano.
