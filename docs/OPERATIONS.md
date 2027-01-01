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
- Retencja i skaner załączników (13a): `Zalaczniki:Retencja:Lata` jest puste (okres z przepisów do ustalenia, BACKLOG O-13a-9) — dopóki nie zostanie ustawione, retencja jest tylko ręczna. Zadanie `zalaczniki-retencja` (`Zalaczniki:Retencja:Cron`) raportuje w logu i audycie liczbę załączników po upływie retencji; niczego nie usuwa, o usunięciu decyduje właściciel firmy (`DELETE /api/v1/zalaczniki/{id}`, lista: `GET /api/v1/zalaczniki/retencja/kandydaci`). Skaner ClamAV: `docker compose --profile av up -d` i `ZALACZNIKI_SKANER=clamav`; limit `StreamMaxLength` demona musi być ≥ `Zalaczniki:MaksRozmiarBajtow`. Po aktualizacji sygnatur skan istniejących plików uruchamia się ręcznie (`POST /api/v1/zalaczniki/{id}/skanuj`); zainfekowana wersja trafia do kwarantanny (treść nie jest serwowana). Wyszukiwanie wymaga rozszerzeń `unaccent` i `pg_trgm` (migracja `0032_ZalacznikiPelne` tworzy je, więc rola migratora musi móc `CREATE EXTENSION`).
- Osierocone pliki załączników (bez żadnej wersji w bazie): zadanie `zalaczniki-sprzatanie` co noc zapisuje w logu ich liczbę i rozmiar, **niczego nie kasując**. Kasowanie włącza operator: `Zalaczniki:Sprzatanie:Kasuj=true` (karencja `KarencjaDni` 30, `BezpiecznikNaFirme` 100 — powyżej nic nie jest usuwane). Przed odtworzeniem bazy ze starszej kopii wyłącz kasowanie. Plików firm nieznanych w bazie program nie usuwa nigdy.
- Zdrowie księgi (ADR-109): job `zdrowie-ksiegi` sprawdza poprzedni miesiąc każdej firmy i powiadamia osoby z uprawnieniem; `ZdrowieKsiegi:Cron` (domyślnie poniedziałek 4:40 UTC). `ZdrowieKsiegi:ProgLimitu` (80) to procent limitu ryczałtu, od którego kontrola ostrzega.
- Automat odpisów (ADR-112): job `amortyzacja-automat` nalicza poprzedni miesiąc w firmach, które go włączyły; `AmortyzacjaAutomat:Cron` (domyślnie codziennie 4:20 UTC). Ponowne uruchomienie nie tworzy drugiego zapisu.
- Usuwanie firm: `Backup:Usuwanie:Tryb` (`PoOkresieRetencji` | `PoPotwierdzeniuKopii`) i `RetencjaLat` (puste = brak fizycznego usuwania); job `backup-retencja`, `Backup:RetencjaCron`. RODO: `Rodo:RetencjaLat`. Szczegóły: docs/RODO.md.
- Test odtworzenia: co kwartał odtwórz ostatnią kopię do pustej firmy testowej i porównaj liczności z `GET .../przywrocenia/{id}` (pole `wiersze`) oraz flagę weryfikacji łańcucha audytu; automatyczny odpowiednik: testy round-trip w `MojeKpir.Infrastructure.Tests`.

## 4. Rotacja kluczy

| Klucz | Gdzie | Procedura | Etap |
|---|---|---|---|
| KEK | plik `Keys:Local:Path` (wolumen `api-keys` w compose), chroniony kluczami Data Protection z bazy | **Kopia pliku KEK jest obowiązkowa i leży osobno od kopii bazy; bez KEK zaszyfrowane dane są stracone.** Rotacja: `POST /api/v1/admin/klucze/rotacja-kek` z `{"rotujDek": false}`. Zadanie `klucze-przeszyfrowanie` (co 10 min, `Keys:Przeszyfrowanie:Cron`) owija nim klucze DEK. **Zaraz po rotacji zrób nową kopię pliku** — stara nie otworzy już bazy. | 02c, 14a |
| DEK per tenant | tabela `encryption_keys` | `POST /api/v1/admin/klucze/rotacja-dek` z `{"tenantId": "…"}` (bez `tenantId`: klucz systemowy). To samo zadanie przeszyfrowuje dane i zmienia stan starego klucza na `Wycofany`; klucz zostaje w bazie, bo czyta nim kopie i indeks wyszukiwania. | 02c, 14a |
| Klucze podpisu JWT (ES256) | tabela `identity_signing_keys`, `kid` = Id klucza | Automatyczna co `Identity:Jwt:KeyRotationInterval` (30 d); poprzedni klucz weryfikuje jeszcze przez jeden okres. Natychmiast: unieważnienie kluczy instancji (niżej). | 02a |
| Klucze Data Protection | tabela `data_protection_keys` (wspólna dla instancji), **zapisane jawnie** — kopia bazy pozwala podpisać token JWT, chroń ją jak hasła | Automatyczna co 90 d. Natychmiast: `POST /api/v1/admin/klucze/uniewaznienie-instancji`, potem restart wszystkich instancji API. Wymienia to także klucz JWT oraz unieważnia linki z e-maili; KEK i dane zostają. **Nie usuwaj wierszy z tej tabeli ręcznie** — bez nich nie da się otworzyć pliku KEK. | 02a, 14a |

Wszystkie trzy operacje wykonuje administrator instancji po ponownym potwierdzeniu tożsamości. Stan rotacji:
`SELECT status, kek_wersja, count(*) FROM encryption_keys GROUP BY 1, 2` (jako administrator serwera bazy — RLS ukrywa wiersze przed innymi rolami). Koniec: brak stanu `Wycofywany` i jedna `kek_wersja`.

## 5. Monitoring

Health checks `/health/live`, `/health/ready`; OpenTelemetry (OTLP); Serilog — logi strukturalne bez danych wrażliwych. Szczegóły: 00b/00c.

### Budżety wydajności i kompresja (14b)

Cele p95 (miękkie, na stacku z danymi demo; skrypty k6 w `tests/load/`, workflow `load.yml` uruchamiany ręcznie): lista (faktury, kontrahenci) 400 ms, zapis 800 ms, raport 1500 ms, import wyciągu 3000 ms. Wartości są w `tests/load/lib.js`. Uruchomienie: `k6 run -e BASE_URL=... -e TOKEN=... tests/load/lista-dokumentow.js`. Skryptów k6 jeszcze nie uruchomiono (O-14b-4).

Kompresja odpowiedzi (Brotli/Gzip) tylko dla JSON/tekstu; dla HTTPS wyłączona, dopóki `Compression:EnableForHttps` nie jest ustawione (BREACH). Wyłączenie całości: `Compression:Enabled=false`.

#### Pomiar odczytów na dużych danych (14b-2)

Na stacku z danymi demo (`scripts/e2e-local.sh up`), nigdy na bazie produkcyjnej:

```bash
psql -d mojekpir_e2e -v kopie=300 -v firmy=20 -v kopie_firm=30 -f tests/load/dane/wolumen.sql
```

```bash
. /tmp/mojekpir-e2e/env; node tests/load/przeglad.mjs
```

Drugie polecenie wywołuje wszystkie adresy GET bez parametrów ścieżki i kończy się kodem 1, gdy któryś przekracza 400 ms. Zmienne są opisane na początku pliku.

Wyniki z 2026-12-29 (firma z 38,7 tys. zapisów, jeden użytkownik, p50 w ms, kontener w chmurze — wartości orientacyjne):

| Adres | Przed | Po |
| --- | --- | --- |
| kalendarz (rok) | 624 | 132 |
| rozliczenia VAT (rok) | 186 | 62 |
| uzgodnienie KSeF (rok) | 158 | 89 |
| VAT-UE (rok) | 116 | 53 |
| składki ZUS (rok) | 109 | 18 |
| eksport moich danych (RODO) | 496 | 594 (ponad budżet, O-14b-2) |

#### Kolejka zdarzeń

| Metryka | Znaczenie | Proponowany alert |
| --- | --- | --- |
| `mojekpir.outbox.oczekujace` | zdarzenia czekające | rośnie przez 15 min |
| `mojekpir.outbox.opoznienie` | wiek najstarszego, w sekundach | ponad 300 |
| `mojekpir.outbox.obsluga` | czas obsługi, etykiety `typ` i `wynik` (`ok`, `blad`, `wstrzymane`) | każde `wstrzymane` |

Przetworzone zdarzenia usuwa co noc job `outbox-retencja` po `Outbox:RetencjaDni` dniach (30; 0 wyłącza). Klucze idempotencji i zapisane przy nich odpowiedzi usuwa job `idempotencja-retencja` po `Idempotencja:RetencjaDni` dniach (7; 0 wyłącza). Reguły podatkowe są buforowane przez `Reguly:BuforSekundy` (60), więc po `seed-rules` nowa wartość działa najpóźniej po minucie.

### Limity żądań i skanowanie zależności (14a)

| Ustawienie / polecenie | Domyślnie | Uwagi |
|---|---|---|
| `RateLimiting:DefaultPermitPerMinute` | 600 | Limit globalny per użytkownik (`sub` z JWT/sesji/klucza API) lub IP dla anonimowych. |
| `RateLimiting:HeavyPermitPerMinute` | 30 | Upload załączników, wykonanie i eksport raportu, uruchomienie akcji własnej/webhooka. 429 po przekroczeniu. |
| `RateLimiting:AuthPermitPerMinute` / `IdentityPermitPerMinute` | 20 / 5 | `auth/*` per IP oraz per konto (hash e-maila). |
| `dotnet list package --vulnerable --include-transitive` | — | Wykonywać przy każdej aktualizacji pakietów i co tydzień (Dependabot); wynik musi być pusty. |
| `cd web && npm audit` | — | Cel: 0; poprawki `npm audit fix`, bez `--force` bez przeglądu. |
| gitleaks (`.gitleaks.toml`) | CI `secrets-scan.yml` | Reguły własne: klucz API `mkp_…`, materiał KEK/podpisu. Wyjątki tylko z uzasadnieniem. |

### Zdarzenia bezpieczeństwa (14a, ADR-103)

Log: wpisy z polem `Zdarzenie` (EventId 1403), pola `Powod`, `Operacja`, `Podmiot`. Metryka: licznik `mojekpir.bezpieczenstwo.zdarzenia`
z etykietami `zdarzenie` i `powod` (eksport OTLP). Wpisy nie zawierają e-maili, adresów IP, identyfikatorów firm ani sekretów.
`Podmiot` to skrót id konta: ten sam w obrębie jednego uruchomienia programu, nieodwracalny. Kto to był, pokazuje audyt z tej samej chwili.

| `zdarzenie` | Znaczenie | Proponowany alert (progi dobierz do ruchu) |
|---|---|---|
| `naruszenie_izolacji` | kod próbował zapisać dane poza bieżącą firmą albo baza odrzuciła zapis (RLS, prawa roli) | **każde wystąpienie** — błąd programu, dodatku albo atak |
| `token_uzyty_ponownie` | stary token odświeżania użyty drugi raz; sesja została odwołana | **każde wystąpienie** — możliwa kradzież tokenu; skontaktuj się z użytkownikiem |
| `token_odrzucony` | token JWT z błędnym podpisem, wystawcą lub algorytmem (wygasłych nie liczymy) | ponad 5 w 10 min; oczekiwane tuż po unieważnieniu kluczy instancji |
| `logowanie_nieudane`, `drugi_czynnik_nieudany` | złe hasło, zablokowane konto lub zły kod | ponad 30 w 10 min |
| `sesja_odrzucona` | nieznany, wygasły lub odwołany token odświeżania | ponad 50 w 10 min |
| `klucz_api_odrzucony` | nieprawidłowy, wygasły lub odwołany klucz API | ponad 20 w 10 min (często źle ustawiona integracja) |
| `obca_firma` | żądanie do firmy, do której użytkownik nie ma dostępu | ponad 5 w 10 min |
| `odmowa_uprawnien` | brak uprawnienia w swojej firmie | ponad 50 w 10 min |
| `csrf_odrzucony`, `limit_zadan` | odrzucone żądanie z przeglądarki; przekroczony limit | ponad 20 w 10 min |

Odwołanie do id zasobu innej firmy daje zwykłe 404 i **nie** jest zdarzeniem: baza nie ujawnia programowi, że taki zasób istnieje.

## 6. Runbook incydentów

| Incydent | Objawy | Działania | Etap opisu |
|---|---|---|---|
| Podejrzenie wycieku danych / klucza | alarm z rozdziału 5, obcy dostęp do serwera, kopii lub bazy | runbook poniżej | 14a |
| Niedostępność KSeF | wysyłki „Oczekuje” z błędem, potem „Wstrzymana” | program ponawia sam; po awarii ponów wstrzymane na ekranie KSeF (rozdział 9). Nowe faktury wystawiaj offline (rozdział 9, pkt 10) | 06b/06c |
| Rosnąca kolejka outbox / dead-letter | alerty, opóźnienia | do opisania | 01c |
| Fala 429 na uploadzie/eksporcie | wzrost odpowiedzi 429 dla jednego użytkownika | sprawdź integrację/skrypt użytkownika; w razie potrzeby podnieś `RateLimiting:HeavyPermitPerMinute` (restart); nie wyłączaj limitu | 14a |
| Plugin odrzucony przy starcie | ostrzeżenie „Plugin … pominięty” w logu | sprawdź `Plugins:Allowed`, wersję kontraktu, SHA-256 (podmiana DLL = potencjalny incydent) | 28a, 14a |
| Naruszenie łańcucha audytu | weryfikacja łańcucha nieudana | do opisania | 02c |
| Utrata KEK | brak odszyfrowania danych | odtworzenie z kopii KEK; bez kopii — dane nieodzyskiwalne | 02c |

### Wyciek klucza lub bazy — krok po kroku

1. **Odetnij dostęp**: zmień hasła ról bazy i dane dostępowe serwera, zachowaj logi i kopię bazy z chwili wykrycia.
2. **Ustal, co wyciekło**, i wykonaj kroki z tabeli:

| Wyciekło | Zagrożone | Działanie |
|---|---|---|
| kopia bazy bez pliku KEK | dane jawne z bazy; możliwość podpisania tokenu JWT. Pola zaszyfrowane pozostają bezpieczne | `uniewaznienie-instancji` + restart instancji |
| plik KEK bez bazy | samodzielnie nic (plik chronią klucze z bazy) | `rotacja-kek` z `{"rotujDek": true}` |
| baza i plik KEK (przejęty serwer) | wszystko | `uniewaznienie-instancji`, restart, `rotacja-kek` z `{"rotujDek": true}`, potem krok 4 |
| klucz API firmy | dane tej firmy w zakresie klucza | unieważnij klucz na ekranie „Klucze API”, sprawdź audyt po identyfikatorze klucza |
| hasło lub token użytkownika | konto użytkownika | użytkownik zmienia hasło i wylogowuje wszystkie sesje; sprawdź audyt |

3. **Poczekaj na koniec przeszyfrowania** (zapytanie z rozdziału 4) i zrób nową kopię bazy oraz pliku KEK. Stare kopie mają stare klucze: usuń je albo chroń jak dane, które wyciekły.
4. **Rotacja nie cofa odczytu.** Sekrety, które atakujący mógł odszyfrować, wymień u źródła: certyfikaty i tokeny KSeF, sekrety webhooków i akcji, TOTP użytkowników, hasło SMTP, klucz agenta.
5. Rotacja nie zmienia klucza indeksu wyszukiwania numerów rachunków (pochodzi z pierwszego DEK) ani wpisów audytu sprzed etapu 14a-2, w których mógł zostać szyfrogram.
6. Sprawdź łańcuch audytu (`POST /api/v1/audyt/weryfikacja`) i zdarzenia bezpieczeństwa z okresu incydentu.
7. Oceń obowiązek zgłoszenia naruszenia danych osobowych (docs/RODO.md) — decyduje administrator danych.

## 7. Audyt — weryfikacja łańcucha

- `POST /api/v1/audyt/weryfikacja` (uprawnienie `audyt.weryfikuj`) sprawdza ciągłość `seq`, `prev_hash`, hash każdego wpisu i zgodność z głową łańcucha. Wynik `ok=false` + `brokenSeq` oznacza manipulację lub uszkodzenie — incydent bezpieczeństwa (zabezpieczyć kopię bazy, porównać z backupem).
- Tabela `audit_entries` jest append-only (trigger + brak UPDATE/DELETE dla roli aplikacji); jakiekolwiek `DISABLE TRIGGER` przez właściciela bazy powinno być alarmowane w monitoringu bazy.

## 8. Zmiana przepisu (reguły podatkowe)

1. Zweryfikuj wartość w **źródle pierwotnym** (akt, jednostka redakcyjna, data) i wpisz wynik w `docs/ZRODLA.md` (V-xx).
2. W pliku `src/MojeKpir.Infrastructure/Reguly/Dane/{modul}/*.json` **dodaj nowy rekord** z nowym przedziałem (`obowiazujeOd`; zamknij poprzedni przez `obowiazujeDo` — zweryfikowanych rekordów nie edytuje się merytorycznie), `zrodlo`, `zweryfikowanoDnia`, `status: "Zweryfikowana"`.
3. Dodaj/zaktualizuj test wartości referencyjnych (przykład z treści aktu) i uruchom `dotnet test`.
4. Po wdrożeniu migracji uruchom polecenie `dotnet MojeKpir.Api.dll seed-rules` z `MOJEKPIR_MIGRATIONS_CONNECTION` (rola owner) — idempotentne; Compose robi to sam przy każdym starcie (usługa `rules`). W zweryfikowanym rekordzie można tylko zamknąć przedział bezterminowy; każda inna zmiana kończy się błędem. Pilnuje tego `RegulyZweryfikowaneTests`: skróty zweryfikowanych rekordów są w `tests/MojeKpir.Architecture.Tests/reguly-zweryfikowane.txt`, a nowe dopisuje `UPDATE_SNAPSHOTS=1`.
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
