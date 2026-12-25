# Operacje

Szkielet z etapu 00a. Sekcje uzupełniane w etapach: 00c (Docker, CI), 01c (migracje, joby), 02c (klucze), 13b (backup/restore), 15a–15b (chmura, runbook).

## 1. Konfiguracja

- Model 12-factor: zmienne środowiskowe + `appsettings.{Environment}.json`; opcje walidowane przy starcie (`ValidateOnStart`).
- **Zero sekretów w repozytorium.** Lokalnie: plik `.env` (ignorowany przez git) na podstawie `.env.example`; chmura: Key Vault / managed identity.
- Kluczowe sekcje (do uzupełnienia w 00b/00c): `Database` (`Provider` = `PostgreSQL`, connection string), `Modules:Assemblies`, `Storage`, `Email`, `Keys`, `Ksef`, `FeatureManagement`.
- Minimalna wersja PostgreSQL: do ustalenia w 00c (ADR-009).

**Wykaz podatników VAT i VIES (ADR-095)** — domyślnie bez połączeń. Włączenie: `BialaLista__Tryb=Online`, `Vies__Tryb=Online`; program wysyła wtedy NIP i rachunki kontrahentów do Ministerstwa Finansów i Komisji Europejskiej. `Vies__PrzekazujNumerFirmy=true` dodatkowo wysyła numer VAT firmy, w zamian Komisja zwraca identyfikator zapytania. Codzienne sprawdzanie rachunków: `BialaLista__CodzienneSprawdzanie` (domyślnie włączone, działa tylko w trybie `Online`).

## 2. Migracje bazy

- Migracje EF Core jako **migration bundle**, uruchamiane przez serwis `migrator` (compose) / init container / job (chmura). **API nigdy nie migruje bazy.**
- Każda migracja ma skrypt idempotentny w `db/scripts/{NNNN}_{Nazwa}.sql` do przeglądu w PR.
- Rejestr migracji nieodwracalnych (`Down()` niemożliwy):

| Migracja | Etap | Powód nieodwracalności | Procedura wycofania |
|---|---|---|---|
| — | — | — | — |

## 3. Backup i odtwarzanie

- Poziom instancji: kopie PostgreSQL (procedura w 00c/15b) + kopia storage plików (w tym wolumen `api-files` / `Zalaczniki:Katalog` z zaszyfrowanymi załącznikami, ADR-049) + **kopia KEK** (bez KEK kopie danych zaszyfrowanych są bezużyteczne).
- Poziom tenanta (ADR-051): `POST /api/v1/kopie-zapasowe` (step-up, hasło 12+ znaków) tworzy zaszyfrowane archiwum w `Backup:Katalog` (job `backup-kolejka`, `Backup:KolejkaCron`); pobranie `GET .../{id}/plik` jest jednorazowe i wygasa po `Backup:WaznoscGodzin`. Odtworzenie: załóż nową firmę, przełącz się na nią i `POST /api/v1/kopie-zapasowe/przywroc` (multipart: `haslo`, potem plik); wynik w `GET .../przywrocenia/{id}`. Archiwum chronimy jak dane (hasło poza archiwum); kopie instancji (powyżej) pozostają podstawą DR.
- Usuwanie firm: `Backup:Usuwanie:Tryb` (`PoOkresieRetencji` | `PoPotwierdzeniuKopii`) i `RetencjaLat` (puste = brak fizycznego usuwania); job `backup-retencja`, `Backup:RetencjaCron`. RODO: `Rodo:RetencjaLat`. Szczegóły: docs/RODO.md.
- Test odtworzenia: co kwartał odtwórz ostatnią kopię do pustej firmy testowej i porównaj liczności z `GET .../przywrocenia/{id}` (pole `wiersze`) oraz flagę weryfikacji łańcucha audytu; automatyczny odpowiednik: testy round-trip w `MojeKpir.Infrastructure.Tests`.

## 4. Rotacja kluczy

| Klucz | Gdzie | Procedura | Etap |
|---|---|---|---|
| KEK | `IKeyProvider` — plik `Keys:Local:Path` (wolumen `api-keys` w compose), chroniony Data Protection | **Backup pliku KEK jest obowiązkowy i musi być przechowywany osobno od backupu bazy; utrata KEK = utrata wszystkich zaszyfrowanych danych.** Rotacja: dopisać nową wersję do pliku (stare wersje zostają), nowe DEK są owijane najnowszą wersją; re-wrap istniejących DEK — BACKLOG. | 02c |
| DEK per tenant | tabela `encryption_keys` | `POST /api/v1/admin/klucze/rotacja-dek` (administrator instancji): nowa wersja Aktywna, stare Wycofywany; potem `ReencryptionRunner` dla zarejestrowanych `IReencryptable` | 02c |
| Klucze podpisu JWT (ES256) | tabela `identity_signing_keys`, `kid` = Id klucza | Automatyczna co `Identity:Jwt:KeyRotationInterval` (30 d): pierwszy odczyt po upływie okresu tworzy nowy klucz, stare pozostają do weryfikacji przez 2 okresy. Wymuszona rotacja (kompromitacja): `DELETE FROM identity_signing_keys` jako owner + restart API — wszystkie access tokeny stają się nieważne (klienci odświeżają refresh tokenem). | 02a |
| Klucze Data Protection | tabela `data_protection_keys` (wspólna dla instancji) | Rotacja automatyczna (90 d) przez ASP.NET Data Protection; backup bazy zawiera klucze. Szyfrowanie KEK — 02c. Utrata kluczy unieważnia tokeny e-mail i odszyfrowanie kluczy JWT (klucze JWT zostaną wygenerowane od nowa). | 02a |

## 5. Monitoring

Health checks `/health/live`, `/health/ready`; OpenTelemetry (OTLP); Serilog — logi strukturalne bez danych wrażliwych. Szczegóły: 00b/00c.

### Limity żądań i skanowanie zależności (14a)

| Ustawienie / polecenie | Domyślnie | Uwagi |
|---|---|---|
| `RateLimiting:DefaultPermitPerMinute` | 600 | Limit globalny per użytkownik (`sub` z JWT/sesji/klucza API) lub IP dla anonimowych. |
| `RateLimiting:HeavyPermitPerMinute` | 30 | Upload załączników, wykonanie i eksport raportu, uruchomienie akcji własnej/webhooka. 429 po przekroczeniu. |
| `RateLimiting:AuthPermitPerMinute` / `IdentityPermitPerMinute` | 20 / 5 | `auth/*` per IP oraz per konto (hash e-maila). |
| `dotnet list package --vulnerable --include-transitive` | — | Wykonywać przy każdej aktualizacji pakietów i co tydzień (Dependabot); wynik musi być pusty. |
| `cd web && npm audit` | — | Cel: 0; poprawki `npm audit fix`, bez `--force` bez przeglądu. |
| gitleaks (`.gitleaks.toml`) | CI `secrets-scan.yml` | Reguły własne: klucz API `mkp_…`, materiał KEK/podpisu. Wyjątki tylko z uzasadnieniem. |

## 6. Runbook incydentów

| Incydent | Objawy | Działania | Etap opisu |
|---|---|---|---|
| Podejrzenie wycieku danych / klucza | — | do opisania (rotacja kluczy, unieważnienie sesji, zgłoszenie RODO) — pełny runbook z rotacją E2E: BACKLOG O-14a-4 | 14a/15b |
| Niedostępność KSeF | wysyłki „Oczekuje” z błędem, potem „Wstrzymana” | program ponawia sam; po awarii ponów wstrzymane na ekranie KSeF (rozdział 9). Nowe faktury wystawiaj offline (rozdział 9, pkt 10) | 06b/06c |
| Rosnąca kolejka outbox / dead-letter | alerty, opóźnienia | do opisania | 01c |
| Fala 429 na uploadzie/eksporcie | wzrost odpowiedzi 429 dla jednego użytkownika | sprawdź integrację/skrypt użytkownika; w razie potrzeby podnieś `RateLimiting:HeavyPermitPerMinute` (restart); nie wyłączaj limitu | 14a |
| Plugin odrzucony przy starcie | ostrzeżenie „Plugin … pominięty” w logu | sprawdź `Plugins:Allowed`, wersję kontraktu, SHA-256 (podmiana DLL = potencjalny incydent) | 28a, 14a |
| Naruszenie łańcucha audytu | weryfikacja łańcucha nieudana | do opisania | 02c |
| Utrata KEK | brak odszyfrowania danych | odtworzenie z kopii KEK; bez kopii — dane nieodzyskiwalne | 02c |

## 7. Audyt — weryfikacja łańcucha

- `POST /api/v1/audyt/weryfikacja` (uprawnienie `audyt.weryfikuj`) sprawdza ciągłość `seq`, `prev_hash`, hash każdego wpisu i zgodność z głową łańcucha. Wynik `ok=false` + `brokenSeq` oznacza manipulację lub uszkodzenie — incydent bezpieczeństwa (zabezpieczyć kopię bazy, porównać z backupem).
- Tabela `audit_entries` jest append-only (trigger + brak UPDATE/DELETE dla roli aplikacji); jakiekolwiek `DISABLE TRIGGER` przez właściciela bazy powinno być alarmowane w monitoringu bazy.

## 8. Zmiana przepisu (reguły podatkowe)

1. Zweryfikuj wartość w **źródle pierwotnym** (akt, jednostka redakcyjna, data) i wpisz wynik w `docs/ZRODLA.md` (V-xx).
2. W pliku `src/MojeKpir.Infrastructure/Reguly/Dane/{modul}/*.json` **dodaj nowy rekord** z nowym przedziałem (`obowiazujeOd`; zamknij poprzedni przez `obowiazujeDo` — zweryfikowanych rekordów nie edytuje się merytorycznie), `zrodlo`, `zweryfikowanoDnia`, `status: "Zweryfikowana"`.
3. Dodaj/zaktualizuj test wartości referencyjnych (przykład z treści aktu) i uruchom `dotnet test`.
4. Po wdrożeniu migracji uruchom polecenie `dotnet MojeKpir.Api.dll seed-rules` z `MOJEKPIR_MIGRATIONS_CONNECTION` (rola owner) — idempotentne; Compose robi to sam przy każdym starcie (usługa `rules`). W zweryfikowanym rekordzie można tylko zamknąć przedział bezterminowy; każda inna zmiana kończy się błędem.
5. Sprawdź `GET /api/v1/reguly?data=…` dla dat granicznych (koniec starego i początek nowego przedziału).

## 9. KSeF

1. Domyślnie nic nie jest wysyłane. Włączenie: `Ksef__WysylkaWlaczona=true`. Środowiska Test i Demo są dopuszczone, produkcja wymaga `Ksef__Produkcja__Dozwolone=true`.
2. Środowisko i poświadczenie ustawia właściciel firmy na ekranie KSeF, a potem używa „Sprawdź połączenie”. W Test i Demo nie wolno używać prawdziwych danych.
3. `Ksef__Atrapa=true` uruchamia symulator w pamięci (tylko poza Production).
4. Limity: `MaksNaPrzebieg` (25), `MaksProb` (12), `BackoffPodstawa` (1 min), `BackoffMaks` (1 h), `TimeoutSekundy` (30).
5. Stan „Wstrzymana”: przeczytaj przyczynę, usuń ją i wybierz „Ponów”. Program sam sprawdzi, czy faktura już dotarła. „Odrzucona”: popraw dane albo skoryguj fakturę, potem zleć wysyłkę od nowa.
6. Kopia zapasowa zawiera wysyłki, XML i UPO, ale nie poświadczenia — po odtworzeniu dodaj połączenie od nowa.
7. Pobieranie faktur zakupu ma osobny wyłącznik: `Ksef__PobieranieWlaczone=true`. Potem firma ustawia na ekranie „Zakupy z KSeF” dzień początkowy i ewentualnie automat.
   Limity są w `Ksef__Pobieranie__*` (`RozmiarStrony` 250, `MaksStron` 5, `MaksPlikow` 15, `OknoDni` 90, `MaksWsteczDni` 730, `Kontynuacja` 15 min, `OdstepReczny` 3 min, `MaksProb` 8);
   większe wartości mogą przekroczyć limity KSeF.
8. Przerwany przebieg pobierania rusza sam po 10 minutach od ostatniego zapisu. „Ostatni błąd” na ekranie pokazuje przyczynę, a punkt pobierania się nie cofa ani nie przeskakuje.
9. Po odtworzeniu kopii faktury i pliki są na miejscu; po dodaniu połączenia ustaw pobieranie od nowa — znane faktury się nie powtórzą.
10. Faktury offline: firma dodaje certyfikat KSeF typu Offline na ekranie „Faktury offline” i wystawia fakturę z jej karty. Program prześle ją sam; po braku łączności próbuje bez limitu.
    Komunikat ministerstwa o awarii zapisz na tym ekranie, a po awarii dopisz jej koniec — od niego liczą się terminy.
    Ustawienia: `Ksef__OfflineCron` (kontrola terminów, co 5 min), `Ksef__OfflineAlarmPo` (2 h bez alarmu po wystawieniu). Certyfikatu nie ma w kopii zapasowej.
11. Uzgodnienie z KSeF działa na danych z bazy, także bez sieci. Listę sprzedaży firma włącza na ekranie „Uzgodnienie z KSeF”; wymaga tego samego wyłącznika co zakupy (pkt 7).
    Ustawienia: `Ksef__Pobieranie__MaksStronSprzedazy` (2, część wspólnego limitu stron), `Ksef__UzgodnienieDniPrzedTerminem` (5 dni roboczych przed terminem JPK).
