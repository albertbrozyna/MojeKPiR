# MojeKPiR — plan realizacji backendu

Status: **zaakceptowany przez właściciela 2026-11-26** (wraz z ADR-001…ADR-009; rozstrzygnięcia pytań — sekcja 10 i `docs/BACKLOG.md`). Źródło wymagań: `docs/SPEC.md` (dalej „SPEC”), zasady pracy: `CLAUDE.md`.
Plan jest **jedynym** dokumentem, z którego sesja implementacyjna czyta zakres etapu. Każda sesja czyta: `CLAUDE.md`, swoją sekcję etapu, sekcję 3 („Konwencje przekrojowe”) i `docs/PROGRESS.md`.

> Zastrzeżenie: wszystkie wartości przepisów (stawki, limity, progi, terminy, struktury XSD) są w tym planie **celowo nieliczbowe**. Każda wartość trafia do systemu wyłącznie po weryfikacji w źródle pierwotnym (rejestr V-xx w sekcji 5) z linkiem i datą weryfikacji.

---

## 1. Przegląd etapów

Rozmiar: **S** (≈ do 1/3 sesji), **M** (pełna sesja, umiarkowana), **L** (pełna, intensywna sesja; jeżeli w trakcie okaże się za duża, sesja kończy się na granicy slice'a, stan trafia do `PROGRESS.md`, a reszta jest kontynuowana w kolejnej sesji pod tym samym numerem z sufiksem `-cd`).
Branch: `etap-NN-nazwa` (NN dwucyfrowe, pod-etap z literą: `etap-05a-faktury-sprzedazy`).

| Etap | Nazwa | Rozm. | Branch | Zależy od |
|---|---|---|---|---|
| 00a | ADR-y startowe, szkielet dokumentacji, weryfikacja licencji | S | `etap-00a-adr-dokumentacja` | — |
| 00b | Szkielet solucji, build, analizatory, testy architektury, host API | M | `etap-00b-szkielet-solucji` | 00a |
| 00c | Docker, docker compose, CI, łańcuch dostaw | M | `etap-00c-docker-ci` | 00b |
| 01a | SharedKernel domeny: encje, agregaty, Result/Error, value objects | M | `etap-01a-shared-kernel` | 00b |
| 01b | Kernel aplikacji: dispatcher CQRS, behaviors, IEndpoint, IModule, katalog akcji, konwencje API | M | `etap-01b-kernel-aplikacji` | 01a |
| 01c | Kernel infrastruktury: EF Core, UoW, outbox/inbox, Quartz, migration bundle, harness testów, test rozszerzalności | L | `etap-01c-kernel-infrastruktury` | 01b, 00c |
| 02a | Tożsamość: konta, logowanie, JWT + refresh rotowany, sesje/urządzenia, reset hasła | L | `etap-02a-tozsamosc` | 01c |
| 02b | Multi-tenancy, członkostwa, role i uprawnienia, RLS, idempotencja, harness izolacji | L | `etap-02b-multitenancy-uprawnienia` | 02a |
| 02c | Szyfrowanie kopertowe (KEK/DEK) i audit log z łańcuchem hashy, maskowanie logów | M | `etap-02c-szyfrowanie-audyt` | 02b |
| 02d | MFA TOTP, kody odzyskiwania, step-up, klucze API | M | `etap-02d-mfa-klucze-api` | 02c |
| 02e | Szablon slice'a (`dotnet new`), domknięcie harnessu bezpieczeństwa | S | `etap-02e-szablon-slice` | 02d |
| 02f | BFF dla przeglądarki (sesja cookie, CSRF), hosting SPA, nawigacja i kontekst UI | M | `etap-02f-bff-hosting-spa` | 02e |
| 03a | Reguły podatkowe jako dane z datą obowiązywania | M | `etap-03a-reguly-podatkowe` | 02e |
| 03b | Firma: profil, ustawienia podatkowe z osią czasu, stan początkowy | M | `etap-03b-firma` | 03a |
| 04a | Kontrahenci: CRUD, historia, wyszukiwanie, rachunki, oznaczenia | M | `etap-04a-kontrahenci` | 03b |
| 04b | Biała Lista VAT, VIES, ostrzeżenia o rachunkach | M | `etap-04b-biala-lista-vies` | 04a |
| 05a | Dokumenty: rejestr typów, numeracja bez luk, faktura sprzedaży VAT | L | `etap-05a-faktury-sprzedazy` | 04a |
| 05b | Korekty, zaliczkowe/końcowe, proforma, waluty + NBP (adapter i cache gotowe w etapie 30, ADR-059), MPP, OO, WDT/WNT/eksport/import usług | L | `etap-05b-korekty-waluty-procedury` | 05a |
| 05c | Dokumenty zakupu i inne dowody, kategorie kosztów, wykrywanie duplikatów | M | `etap-05c-dokumenty-zakupu` | 05b |
| 05d | Załączniki (rdzeń), IFileStorage, PDF + szablony, wysyłka e-mail | L | `etap-05d-zalaczniki-pdf-email` | 05c |
| 06a | KSeF: model FA(3), mapowanie, walidacja XSD, golden files | M | `etap-06a-ksef-fa3` | 05d |
| 06b | KSeF: uwierzytelnianie, wysyłka, sesje, UPO, retry/dead-letter, wizualizacja | L | `etap-06b-ksef-wysylka` | 06a |
| 06c-1 | KSeF: przyrostowe pobieranie faktur zakupu (ADR-097) | M | `etap-06c-1-ksef-zakupy` | 06b |
| 06c-2 | KSeF: offline24, tryb awaryjny, KOD II | M | `etap-06c-2-ksef-offline` | 06b |
| 06c-3 | KSeF: uzgodnienia z księgą | S | `etap-06c-3-ksef-uzgodnienia` | 06c-1 |
| 07a | KPiR: wpisy, bufor, okresy, auto-księgowanie, storno | L | `etap-07a-kpir-rdzen` | 06c |
| 07b | KPiR: zamknięcia, spis z natury/remanent, metody ujęcia kosztów, uznawalność, wydruk/eksport | L | `etap-07b-kpir-zamkniecia` | 07a |
| 07c | JPK_PKPIR | M | `etap-07c-jpk-pkpir` | 07b |
| 07d | Wysyłka JPK do MF: `IJpkGateway`, bramka MF, autoryzacja, UPO, statusy | L | `etap-07d-jpk-wysylka` | 07c, 02d |
| 08a | VAT: ewidencje, odliczenia, kasowy VAT, korekty, rozliczenie, limit zwolnienia | L | `etap-08a-vat-ewidencje` | 07a |
| 08b | JPK_V7M/V7K | L | `etap-08b-jpk-v7` | 08a, 07d |
| 08c | Informacja VAT-UE i korekta VAT-UEK | M | `etap-08c-vat-ue` | 08b, 05b |
| 09a | ZUS: składki, ulgi, zdrowotna, historia | L | `etap-09a-zus` | 07b, 03b |
| 09b | Podatek dochodowy: zaliczki, straty, ulgi, projekcja, eksport | L | `etap-09b-pit` | 09a |
| 09c | Symulator skala / liniowy / ryczałt | M | `etap-09c-symulator` | 09b |
| 10a | Środki trwałe i WNiP | L | `etap-10a-srodki-trwale` | 07b |
| 10b | Pojazdy: użytkowanie, limity, leasing, ewidencja przebiegu | L | `etap-10b-pojazdy` | 10a, 08a |
| 10c | JPK_ST | M | `etap-10c-jpk-st` | 10a |
| 11a | Rozrachunki, płatności, noty odsetkowe, wezwania, limit gotówki | L | `etap-11a-rozrachunki` | 07b, 08a |
| 11b | Import wyciągów (rejestr parserów) i automatyczne parowanie | L | `etap-11b-wyciagi-parowanie` | 11a |
| 11c | Paczki przelewów (Elixir-O), weryfikacja Biała Lista/MPP przed płatnością | M | `etap-11c-paczki-przelewow` | 11b, 04b |
| 12a | Raporty (rejestr definicji, eksporty CSV/XLSX/PDF) — rdzeń zrobiony (12a-core, ADR-050); raporty startowe i raporty użytkownika — 12a-2 (ADR-102); reszta → BACKLOG O-12a-* | L | `etap-12a-raporty` | 11a, 09b |
| 12b | Kalendarz podatkowy i powiadomienia | L | `etap-12b-kalendarz-powiadomienia` | 09b, 10a |
| 13a | Załączniki: wersjonowanie, retencja, wyszukiwanie, skaner AV | M | `etap-13a-zalaczniki-pelne` | 05d |
| 13b | Backup/restore tenanta, RODO (część bez źródeł przepisów zrobiona — ADR-051; retencja V-16 do decyzji) | L | `etap-13b-backup-rodo` | 13a, wszystkie moduły danych |
| 13c | Wymiana danych (import/eksport CSV/JSON/XLSX, rejestry `IDataExchangeFormat`/`IExchangeEntity`, profile mapowań jako dane) — **13c-core zrobiony** (ADR-061); profile konkretnych programów nadal poza zakresem (Q-12); stan otwarcia → 07a | — | — | — |
| 14a | Hardening bezpieczeństwa (ASVS L2, DAST, przegląd izolacji, rotacja kluczy) | L | `etap-14a-hardening` | 13b |
| 14b | Wydajność (indeksy, testy obciążeniowe, cache) | M | `etap-14b-wydajnosc` | 14a |
| 15a | Adaptery chmurowe (Blob, Key Vault, e-mail w chmurze) | M | `etap-15a-adaptery-chmurowe` | 14b |
| 15b | Terraform, obraz produkcyjny, CD, runbook | L | `etap-15b-terraform-wdrozenie` | 15a |
| 16a | Ryczałt: ewidencja przychodów, zaliczki, zdrowotna | L | `etap-16a-ryczalt` | 09c, 15b* |
| 16b | JPK_EWP | M | `etap-16b-jpk-ewp` | 16a |
| 17a | [OPCJA] AI: ekstrakcja z PDF/skanów i propozycje księgowania | L | `etap-17a-ai-ekstrakcja` | 13a |
| 17b | [OPCJA] AI: duplikaty i anomalie | M | `etap-17b-ai-anomalie` | 17a |
| 17c | [OPCJA] Serwer MCP (agent obsługuje aplikację; zapisy domyślnie wyłączone) | L | `etap-17c-mcp` | 17a |
| 18 | [OPCJA] Portal księgowej (widok zbiorczy wielu firm) | M | `etap-18-portal-ksiegowej` | 12b |
| 19 | [OPCJA] Skrzynka wpływu faktur (e-mail/folder) | M | `etap-19-skrzynka-wplywu` | 13a |
| 20 | [OPCJA] „Zdrowie księgi” (kontrole spójności) | M | `etap-20-zdrowie-ksiegi` | 12a |
| 21 | [OPCJA] Symulator „co jeśli” (zakup vs leasing) | M | `etap-21-symulator-co-jesli` | 10b, 09c |
| 22 | [OPCJA] Webhooki wychodzące per tenant (HMAC) | M | `etap-22-webhooki` | 12b |
| 23 | [OPCJA] Tryb demo z danymi syntetycznymi — **rdzeń zrobiony (ADR-054)**, generator rocznych danych księgowych → BACKLOG O-23-* | M | `etap-23-demo` | 13b |
| 24 | [OPCJA] Zadania cykliczne (faktury abonamentowe) | M | `etap-24-zadania-cykliczne` | 06b |
| 25 | [OPCJA] Raport zgodności dla kontroli (pakiet dowodów) | M | `etap-25-raport-zgodnosci` | 13b |
| 26 | [OPCJA] Tryb lokalny single-user na SQLite (najpierw ADR kosztów) | L | `etap-26-sqlite` | 14b |
| 27 | [OPCJA] Self-contained publish jako usługa (Windows/Linux) | S | `etap-27-usluga-self-contained` | 15b |

\* 16a technicznie zależy tylko od 09c; numer po 15 wynika z priorytetu (SPEC: ryczałt „w jednym z późniejszych etapów”). Właściciel może przesunąć 16a/16b przed 14a bez zmian w planie.

Razem backend: **48 etapów obowiązkowych** (sesji; po decyzjach właściciela 2026-11-26: +07d wysyłka JPK, −13c odłożony) + **13 opcjonalnych**. Frontend (Angular, katalog `web/`): **17 etapów F** — tabela, zależności i równoległość w sekcji 8. Łącznie **65 sesji obowiązkowych**.

## 2. Uzasadnienie zmian kolejności względem orientacyjnej listy

1. **Etapy 0–2 rozbite na pod-etapy** — 0 i 1 będą implementowane przez słabszy model, więc mniejsze, jednoznaczne porcje. Identity/tenancy/audyt to jedna z największych i najbardziej ryzykownych części — pięć sesji.
2. **Reguły podatkowe (03a) przed Firmą (03b)** — ustawienia firmy (np. dopuszczalność zmiany formy opodatkowania, status VAT) walidują się względem reguł; reguły nie zależą od firmy (są globalne).
3. **KSeF (06) przed KPiR (07) i VAT (08)** — w 2026 r. KSeF jest podstawowym kanałem obiegu faktur (daty obowiązku do weryfikacji: V-26). Model faktury z etapu 05 musi zostać sprawdzony mapowaniem na FA(3) zanim KPiR/VAT zaczną z niego korzystać; inaczej przebudowa modelu dokumentu po 07/08 byłaby kosztowna. KPiR potrzebuje numeru KSeF w kolumnie wzoru 2026.
4. **Rdzeń załączników (05d) przeniesiony z 13 do 05** — dokumenty zakupu bez skanu/pliku są bezużyteczne, a PDF i e-mail potrzebują `IFileStorage`. Etap 13a dokłada wersjonowanie, retencję, wyszukiwanie i AV.
5. **Ręczne oznaczenie „zapłacono” już w 05a**, pełne rozrachunki w 11a — kasowy VAT (08a) konsumuje zdarzenie `DokumentZaplacony` niezależnie od tego, czy wyprodukowało je ręczne oznaczenie, czy moduł Płatności (OCP: 11a dokłada producenta, konsument się nie zmienia).
6. **ZUS (09a) przed PIT (09b)** — zaliczka PIT wymaga składek; zdrowotna wymaga dochodu z KPiR (07b).
7. **Środki trwałe (10a) po KPiR (07b)** — odpisy amortyzacyjne trafiają do KPiR. Pojazdy (10b) po VAT (08a), bo dokładają dostawców procentu odliczenia VAT.
8. **Ryczałt (16) jako moduł obowiązkowy, ale późny**; od 03a/03b architektura go uwzględnia (strategia formy opodatkowania, symulator 09c liczy ryczałt).
9. **Frontend (zmiana zakresu od właściciela):** dodany etap backendu **02f** (BFF z sesją cookie, hosting SPA, kontrakt nawigacji/kontekstu) przed pierwszym etapem UI z logowaniem; `IFieldMetadataProvider` i `IListMetadataProvider` wprowadzone już w **04a** (Kontrahenci — pierwszy konsument) zamiast w 05a, aby silnik dynamicznych formularzy (F2) mógł powstać równolegle z etapem 05. Etapy F idą o jeden krok za backendem (sekcja 8).

## 3. Konwencje przekrojowe (obowiązują w każdym etapie)

### 3.1 Struktura kodu
- Cztery projekty `src/MojeKpir.{Domain,Application,Infrastructure,Api}`; wewnątrz **foldery per moduł** (`Kontrahenci/`, `Dokumenty/`, `Kpir/`…) i `SharedKernel/` (Domain) / `Abstractions/` (Application). Szczegóły: ADR-002.
- Moduł nie sięga do encji innego modułu. Komunikacja: zdarzenia (outbox) lub publiczne kontrakty zapytań `I{Modul}Queries` w `Application/{Modul}/Contracts/`. Egzekwowane testem architektury (lista dozwolonych zależności per moduł w `ModuleDependencyRules`).
- Slice pionowy = `{Akcja}{Zasob}Command/Query` + handler + walidator + endpoint + testy, w folderze `Application/{Modul}/{Funkcja}/`.

### 3.2 Konwencje API (szczegóły: ADR-010)
- Prefiks `/api/v1`, wersjonowanie `Asp.Versioning` (segment URL). Ścieżki zasobów biznesowych po polsku, małymi literami, bez polskich znaków, kebab-case (`/api/v1/kontrahenci/{id}`); zasoby techniczne tożsamości po angielsku (`/api/v1/auth/...`, `/api/v1/account/...`).
- **Tenant nigdy w ścieżce/body/query** — wyłącznie z tokenu (`tid`). Brak dostępu do cudzego zasobu = `404`.
- Operacje zmiany stanu jako pod-zasoby komend: `POST /api/v1/faktury/{id}/zatwierdz`.
- `PUT`/`PATCH`/komendy na istniejącym zasobie wymagają `If-Match` (ETag z `xmin`); brak → `428`, niezgodny → `412`.
- Operacje tworzące i wysyłające przyjmują `Idempotency-Key` (wymagany tam, gdzie plan to wskazuje).
- Odpowiedź zasobu: `{ ...dane, "_actions": [ { id, label, method, href, enabled, disabledReason } ] }`.
- Listy: paginacja kursorowa `?limit=&cursor=`, sortowanie `?sort=pole,-pole2` tylko z whitelisty, filtry jawnie zdefiniowane.
- Błędy: `application/problem+json` (RFC 9457) z rozszerzeniami `code` (stabilny kod błędu, np. `faktury.okres_zamkniety`), `traceId`, `errors` (walidacja). Nigdy stack trace ani komunikat wyjątku.
- Kwoty pieniężne w JSON jako **string** dziesiętny z kropką (`"1234.50"`) + osobne pole `waluta` (rekomendacja ADR-010).

### 3.3 Uprawnienia
- **Model (decyzja właściciela 2026-11-26, Q-05):** uprawnienie = **zasób (obiekt) + akcja**, format `{zasob}.{akcja}` (np. `faktury.zatwierdz`, `kontrahenci.edytuj`); uprawnienia łączone w **role**; członek firmy ma jedną lub więcej ról, uprawnienia efektywne = suma. Akcje o różnym ryzyku (odczyt, tworzenie, edycja, usunięcie, zatwierdzenie, wysyłka, eksport, konfiguracja) to **osobne** uprawnienia — nazwy w opisach etapów są minimum; konwencję nazw akcji ustala ADR-016 (02b) i szablon slice'a (02e). Każdy moduł rejestruje swoje uprawnienia w katalogu przez `IModule` (klasa `IPermissionProvider` modułu). Deny by default: endpoint/komenda bez zadeklarowanego uprawnienia lub jawnego `[AllowAnonymous]` (whitelista) — test bezpieczeństwa się wywala.
- Role systemowe (**szablony**, seed przy utworzeniu firmy, nieusuwalne): **Owner** (wszystko), **Accountant** (wszystko poza administracją firmy: członkowie, role, klucze API, usunięcie firmy, RODO-usunięcie, restore), **Viewer** (`*.odczyt`), **Auditor** (`*.odczyt` + `audyt.przegladaj` + eksporty/raporty). **Role własne tenanta w v1** (CRUD ról, przypisywanie/odbieranie uprawnień, kopiowanie roli systemowej): 02b.
- Każdy etap dopisuje swoje uprawnienia do tabeli mapowania ról w `docs/PERMISSIONS.md` (generowanej testem/snapshotem z `IPermissionProvider`).

### 3.4 Testy obowiązkowe dla każdego endpointu (DoD)
1. Brak tokena → `401`. 2. Token bez uprawnienia (ta sama firma) → `403`. 3. Zasób obcego tenanta → `404` (odczyt, zmiana, usunięcie, akcje; także listy nie zawierają cudzych rekordów i liczniki nie zdradzają istnienia). 4. Walidacja → `400` z `errors`. 5. Happy path. 6. Dla komend zmieniających stan księgowy: wpis audytu (przed/po). 7. Dla `If-Match`/`Idempotency-Key`: konflikt współbieżności i powtórzenie żądania.
Od 02b obowiązuje **manifest bezpieczeństwa**: test enumeruje wszystkie endpointy z `EndpointDataSource` i wymaga dla każdego scenariusza izolacji (`ITenantIsolationScenario`) lub jawnego wpisu na liście wyjątków z uzasadnieniem.

### 3.5 DoD bazowe (SPEC §11) — każdy etap
- `dotnet build -c Release` bez ostrzeżeń; wszystkie testy zielone, w tym `Architecture.Tests` i `Security.Tests`.
- Każdy endpoint ma testy z 3.4.
- Każda zmiana stanu księgowego ma wpis w audycie i test (od 02c).
- Migracja: wygenerowany skrypt `dotnet ef migrations script --idempotent` zapisany w `db/scripts/{NNNN}_{Nazwa}.sql` (do przeglądu w PR); `Down()` działa albo nieodwracalność opisana w nagłówku skryptu i w `docs/OPERATIONS.md`.
- Zaktualizowane: `docs/PROGRESS.md`, snapshot OpenAPI `docs/api/openapi-v1.json` (test snapshotu w Api.IntegrationTests), ADR-y, `docs/THREAT-MODEL.md` (nowa powierzchnia ataku), `docs/GLOSSARY.md`, `docs/PERMISSIONS.md`, `docs/ZRODLA.md` (wyniki weryfikacji V-xx).
- Zero `TODO|FIXME|HACK` w `src/` (krok CI), rzeczy odłożone → `docs/BACKLOG.md` z uzasadnieniem.
- Brak martwego kodu i abstrakcji „na zapas” (wyjątki: porty SPEC §6, punkty rozszerzeń SPEC §9).
- Progi pokrycia: Domain ≥ 90%, Application ≥ 85% (egzekwowane w CI od 01a/01b).

### 3.6 Weryfikacja przepisów w etapie
Zadanie V-xx przypisane do etapu wykonuje się **na początku** sesji (plan mode). Wynik: wpis w `docs/ZRODLA.md` (link do źródła pierwotnego, data dostępu, wersja/sygnatura aktu, wyciąg wartości, osoba/sesja), plik XSD w `schemas/{rodzina}/{wersja}/` z sumą SHA-256 i źródłem w `schemas/SOURCES.md`, wartości w plikach danych reguł (03a). Niejednoznaczność → `docs/BACKLOG.md` (sekcja „Pytania o przepisy”), a reguła zostaje w stanie `Niezweryfikowana` (system odmawia wyliczeń na regułach niezweryfikowanych w środowisku `Production`).

---

## 4. Decyzje wymagające ADR

Format: `docs/adr/NNN-tytul.md` (szablon `000-szablon.md`: Kontekst, Decyzja, Alternatywy, Konsekwencje, Źródła + data weryfikacji). ADR powstaje **na początku** wskazanego etapu, przed kodem.

| ADR | Temat | Rekomendacja | Alternatywy | Etap |
|---|---|---|---|---|
| 001 | Konwencja nazewnictwa PL/EN | Pojęcia i operacje domenowe po polsku bez znaków diakrytycznych (`Kontrahent`, `WpisKpir`, `ZatwierdzFaktureCommand`, zdarzenia `FakturaZatwierdzona`), wzorce techniczne i infrastruktura po angielsku (`Command`, `Handler`, `Repository`, `Configuration`, `Endpoint`, `Options`); komentarze techniczne po angielsku; uprawnienia i ścieżki API biznesowe po polsku; glosariusz PL→EN w `GLOSSARY.md`. Uzasadnienie: terminy prawne (KPiR, remanent, spis z natury, MPP, ryczałt) i pola XSD (JPK/FA) są polskie, tłumaczenie tworzyłoby drugi słownik. | (a) wszystko po angielsku + glosariusz; (b) polski także w warstwie technicznej | 00a |
| 002 | Struktura modułów | 4 projekty + foldery modułów; `IModule` per warstwa (rejestracja usług, uprawnień, jobów, konfiguracji EF, endpointów) wykrywany skanowaniem assembly z listy `Modules:Assemblies` w konfiguracji; moduły opcjonalne (AI, ryczałt jako plugin?) jako osobne projekty `MojeKpir.Modules.{X}.{Warstwa}`; **jeden** `AppDbContext` składany z konfiguracji modułów (jedna transakcja, prosty outbox); jedna schema `public`, prefiks tabel per moduł (`kpir_wpisy`). | projekt per moduł od początku; DbContext per moduł; schema per moduł | 00a |
| 003 | Mediator / dispatcher CQRS | **Własny lekki dispatcher** (≈200 linii: `ICommand`/`IQuery`, `IRequestHandler`, `IPipelineBehavior`, cache delegatów) rejestrowany przez Scrutor. Powody: zero ryzyka licencyjnego, pełna kontrola kolejności behaviors, działa z modułami ładowanymi z konfiguracji (source generator wymaga znajomości assembly w czasie kompilacji — ryzyko dla testu rozszerzalności SPEC §9.9). | Mediator (martinothamar, MIT, source generator) — szybszy, ale gorzej z wtyczkami; MediatR — zmiana licencji 2025 (zweryfikować, V-21); Wolverine — ciężki, narzuca model | 00a |
| 004 | Result/Error i wyjątki | Własne `Result`, `Result<T>`, `Error(Code, Message, ErrorType, Metadata)`; `ErrorType`: Validation, NotFound, Conflict, Forbidden, Unauthorized, BusinessRule, Failure. Wyjątki tylko dla błędów programistycznych/naruszeń niezmienników „niemożliwych” (np. dodanie `Money` w różnych walutach) i infrastruktury. | ErrorOr (MIT), FluentResults (MIT), Ardalis.Result | 00a |
| 005 | Stos testowy i testy architektury | xUnit (v3, jeśli FsCheck/Verify mają stabilne integracje; inaczej 2.x — rozstrzygnąć w ADR), Shouldly, NSubstitute, Bogus, FsCheck, Testcontainers.PostgreSql, Respawn, Verify (golden files/snapshoty), `Microsoft.Extensions.TimeProvider.Testing`, **NetArchTest.eNhancedEdition** + testy refleksyjne + `Microsoft.CodeAnalysis.BannedApiAnalyzers`, Stryker.NET, coverlet. | ArchUnitNET (Apache-2.0, bogatsze API); AwesomeAssertions zamiast Shouldly; FluentAssertions — licencja komercyjna od v8 (zweryfikować) | 00a |
| 006 | Polityka licencji i wybór bibliotek | Dopuszczalne: MIT, Apache-2.0, BSD, MS-PL, PostgreSQL. Każda zależność w tabeli ADR-006 (licencja, link, data weryfikacji). Wykluczone bez osobnej zgody właściciela: licencje komercyjne/dual (MediatR ≥ 13?, AutoMapper ≥ 15?, MassTransit v9?, FluentAssertions v8, QuestPDF — community license z progiem przychodu (zgoda właściciela 2026-11-26, Q-02, za portem — ADR-028); wszystkie **do weryfikacji** V-21). CI: raport licencji z SBOM. | brak polityki | 00a |
| 007 | Konwencje danych | ID: UUIDv7 (`Guid.CreateVersion7(timeProvider.GetUtcNow())` przez `IIdGenerator`) opakowane w `readonly record struct {X}Id`; snake_case (`EFCore.NamingConventions`); kwoty `numeric(18,2)`, kursy `numeric(18,6)`, ilości `numeric(18,4)`, procenty `numeric(7,4)`; `DateOnly` → `date`; znaczniki czasu `timestamptz` UTC (`DateTimeOffset`); strefa biznesowa `Europe/Warsaw` przez `IBusinessCalendar` (konwersja instant → `DateOnly`); `xmin` jako token współbieżności. | Guid v4; ULID; `bigint` identity (ujawnia liczność — odrzucone ze względów bezpieczeństwa) | 00a |
| 008 | Outbox/inbox i kontrakty zdarzeń | Tabela `outbox_messages` (id UUIDv7, `type` = `"{modul}.{zdarzenie}.v{N}"`, `payload jsonb`, `tenant_id`, `correlation_id`, `causation_id`, `occurred_at`, `processed_at`, `attempts`, `next_attempt_at`, `last_error` (przycięty, bez danych wrażliwych), `dead_lettered_at`); zapis w tej samej transakcji przez interceptor `SaveChanges`; procesor `BackgroundService` z `FOR UPDATE SKIP LOCKED`; at-least-once; konsumenci idempotentni przez `inbox_consumed(message_id, consumer)`; zdarzenia z atrybutem `[EventContract("nazwa", wersja)]`, payload tylko z typów prostych; zmiany niezgodne = nowa wersja + upcaster. | Wolverine/MassTransit outbox (licencje/ciężar); CDC (Debezium) — za ciężkie dla instalacji domowej | 00a (impl. 01c) |
| 009 | Dostawca bazy i strategia SQLite | Tylko PostgreSQL w v1. `Database:Provider` walidowany (`PostgreSQL`), funkcje specyficzne (RLS, `jsonb`, `set_config`, `SKIP LOCKED`, pg_trgm) za `IDbProviderStrategy`. SQLite **odroczony** do etapu 26 z osobnym ADR-040 (koszty: osobne migracje, brak RLS → tryb tylko single-tenant, brak `SKIP LOCKED`, inne typy). | SQLite od początku (podwaja koszt migracji i testów) | 00a |
| 010 | Konwencje API | Jak w 3.2: wersjonowanie w URL, ścieżki PL/EN, kursor (base64url z kluczem sortowania, podpisany HMAC, by odrzucać spreparowane), ProblemDetails + `code`, `_actions`, ETag/`If-Match` z `xmin`, kwoty jako string, `DateOnly` ISO-8601, enumy jako stringi. | kwoty jako liczby JSON; offset pagination; wersjonowanie nagłówkiem | 01b |
| 011 | Pipeline behaviors | Kolejność wyznacza atrybut `[PipelineOrder(n)]`: 100 logowanie, 200 autoryzacja, 300 walidacja, 400 tenant, 500 idempotencja, 600 transakcja+UoW (outbox realizowany w commit UoW przez interceptor — krok „outbox” z SPEC §9.4), 800 audyt (wewnątrz transakcji), 900 cache zapytań. Nowy concern = nowa klasa z atrybutem. | rejestracja ręczna w jednym pliku (łamie OCP) | 01b |
| 012 | Joby w tle i migracje | Quartz.NET z `AdoJobStore` na PostgreSQL + clustering; abstrakcje `IRecurringJob`/`IBackgroundJobs`; joby idempotentne, iterujące po tenantach z ustawionym kontekstem tenanta (bez BYPASSRLS); outbox jako `BackgroundService`. Migracje: `dotnet ef migrations bundle` uruchamiany przez serwis `migrator` (compose) / init container; API nigdy nie migruje bazy. | Hangfire (licencja LGPL + Pro); `IHostedService` bez persystencji | 01c |
| 013 | Framework tożsamości i tokeny | ASP.NET Core Identity (UserManager, hasher, lockout, tokeny) z własnymi tabelami + **własne endpointy**; access JWT krótkożyjący (podpis ES256, `kid`, klucze z `IKeyProvider`, rotacja), refresh token nieprzezroczysty, hashowany, rotowany, rodzina tokenów z wykrywaniem reuse (unieważnienie całej rodziny). Uprawnienia **nie** w tokenie (sprawdzane per żądanie z krótkim cache) → natychmiastowe odebranie dostępu. JWT dla klientów API/integracji; przeglądarka używa sesji cookie przez BFF (ADR-042, etap 02f) — ta sama `SesjaUzytkownika`. | OpenIddict (pełny OIDC, większa złożoność); Keycloak (zewnętrzny serwer — gorsza przenośność „u siebie”); Duende (licencja komercyjna); `MapIdentityApi` (tokeny nieprzezroczyste, mała kontrola) | 02a |
| 014 | Hasła | Hasher Identity (PBKDF2) z parametrami ustawionymi zgodnie z aktualnym OWASP Password Storage Cheat Sheet (V-22) + migracja hashy przy logowaniu (`PasswordVerificationResult.SuccessRehashNeeded`); min. długość i brak górnego limitu poniżej 64; sprawdzanie HIBP k-anonymity jako port `IBreachedPasswordChecker` (włączany konfiguracją). | Argon2id (biblioteka zewnętrzna — weryfikacja licencji i utrzymania) | 02a |
| 015 | Multi-tenancy | `ITenantContext` z claimu `tid` + weryfikacja członkostwa; global query filter na `ITenantOwned`; interceptor ustawiający/kontrolujący `TenantId`; RLS: polityki `tenant_id = NULLIF(current_setting('app.current_tenant', true), '')::uuid`, `FORCE ROW LEVEL SECURITY`, rola `mojekpir_app` (NOBYPASSRLS, tylko DML), `mojekpir_owner` (migracje); `set_config` przy otwarciu połączenia + w transakcji; tabele systemowe (outbox, inbox, quartz, data protection, reguły, kursy) bez RLS, dostępne tylko z Infrastructure; `IgnoreTenantFilter` = jawny scope, audytowany, tylko dla jobów systemowych i migracji; przyszły `ITenantConnectionResolver` opisany, nieimplementowany. | schema per tenant; baza per tenant | 02b |
| 016 | Model uprawnień | **Decyzja właściciela 2026-11-26 (Q-05):** uprawnienie per zasób + akcja (`{zasob}.{akcja}`), uprawnienia łączone w role, role własne tenanta w v1. Katalog uprawnień rejestrowany przez moduły (`IModule` → `IPermissionProvider`; kod, zasób, akcja, opis, znaczniki `[TylkoWlasciciel]`/`[DlaAudytora]`); konwencja nazw akcji; role systemowe (3.3) jako szablony w kodzie seedowane do tenanta (nieusuwalne, synchronizowane z katalogiem przy starcie, Owner zawsze pełny katalog) + role własne tenanta (zbiór uprawnień, nie większy niż uprawnienia tworzącego; nowe uprawnienia nowych modułów **nie** trafiają automatycznie do ról własnych — deny by default); sprawdzanie w `AuthorizationBehavior` na podstawie atrybutu `[RequiresPermission("x.y")]` na komendzie/zapytaniu + polityka endpointu (podwójnie); cache członkostwa (HybridCache, TTL krótki, unieważnianie zdarzeniem). | tylko role; uprawnienia w JWT | 02b |
| 017 | Idempotency-Key | Klucz (UUID/≤ 64 znaki) w zakresie (tenant, użytkownik, endpoint); tabela `idempotency_records` z hashem żądania, statusem, zapisaną odpowiedzią (kod + body), TTL; ten sam klucz + inne body → `422`; równoległe → `409`. | brak (ryzyko dubli faktur/wysyłek KSeF) | 02b |
| 018 | Szyfrowanie kopertowe | KEK z `IKeyProvider` (lokalnie: klucz chroniony Data Protection w pliku/wolumenie; chmura: Key Vault 15a); DEK per tenant (+ DEK systemowy dla danych użytkownika, np. sekret TOTP) w tabeli `encryption_keys` (zaszyfrowany KEK, wersja); AES-256-GCM, format `v{wersja}:{nonce}:{ciphertext}:{tag}`; AAD = (tabela, kolumna, id rekordu, tenant); rotacja: nowa wersja DEK + job re-szyfrowania; **blind index** (HMAC-SHA256 z kluczem tenanta) dla pól wyszukiwanych (numery rachunków). | pgcrypto (klucz trafia do bazy); TDE dostawcy (nie chroni przed odczytem przez aplikację/DBA) | 02c |
| 019 | Audit log | Tabela `audit_entries` append-only (rola app: tylko INSERT/SELECT, trigger blokujący UPDATE/DELETE), łańcuch hashy per tenant: `hash = SHA-256(prev_hash ‖ kanoniczny JSON wpisu)`, sekwencja per tenant z blokadą głowy łańcucha (`audit_chain_heads` `FOR UPDATE`); pola: kto (user/klucz API), kiedy, tenant, IP, user agent, akcja (nazwa komendy), zasób, przed/po (JSON z maskowaniem pól wrażliwych), correlation id; endpoint weryfikacji łańcucha. | logi techniczne (niewystarczające); osobna baza (ADR może to rozważyć dla chmury) | 02c |
| 020 | MFA, step-up, klucze API | TOTP (RFC 6238, Otp.NET), sekret szyfrowany DEK systemowym, kody odzyskiwania hashowane jednorazowe; MFA wymagane dla Owner/Accountant (token ograniczony `scope=mfa_setup` do czasu konfiguracji); step-up (`amr=mfa`, `auth_time` nie starszy niż N min) dla operacji krytycznych; klucze API `mkp_{prefiks}_{sekret}`, SHA-256 sekretu, obowiązkowe wygasanie, zakres = tenant + podzbiór uprawnień twórcy, zakaz zarządzania kluczami/członkami kluczem API. | WebAuthn (backlog, rekomendowany później) | 02d |
| 021 | Reguły podatkowe jako dane | Definicje kluczy w kodzie (`RuleKey<T>` przez `IRuleDefinitionProvider` modułu), wartości w plikach JSON w repo (`src/MojeKpir.Infrastructure/Reguly/Dane/*.json`, przegląd w PR) ładowanych seederem do tabel `reguly_wartosci`; każdy rekord: klucz, wartość, `obowiazuje_od/do`, źródło (URL, akt, artykuł), data weryfikacji, status; rekord zweryfikowany niemutowalny (zmiana = nowy rekord); `IRuleSetResolver.For(DateOnly)`. | wartości w `appsettings`; edycja przez API admina | 03a |
| 022 | Formy opodatkowania i oś czasu ustawień | Strategie `IFormaOpodatkowaniaStrategy` (Skala, Liniowy, Ryczałt — rejestr; ryczałt wyłączony flagą do etapu 16); ustawienia firmy jako „oś czasu” `UstawienieWCzasie<T>` (wartość + obowiązuje od) z niezmiennikami (brak nakładania, zmiany wstecz tylko w otwartych okresach). | pola w profilu z nadpisywaniem (traci historię) | 03b |
| 023 | Historia zmian danych | Tabele wersji (`{tabela}_wersje`: snapshot JSON + autor + czas) zapisywane przez interceptor dla agregatów z `[Wersjonowany]`. | PostgreSQL temporal (rozszerzenia — przenośność); tylko audit log | 03b |
| 024 | Integracje zewnętrzne | `Microsoft.Extensions.Http.Resilience` (retry z jitterem, circuit breaker, timeout), cache wyników z TTL, tryb offline (ostatni znany wynik oznaczony `nieaktualny`), zapis dowodu weryfikacji (identyfikator żądania, data, wynik) per tenant. | Polly bezpośrednio | 04b |
| 025 | Model dokumentów | Agregaty `Faktura` (sprzedaż/zakup, korekty, zaliczkowe, końcowe, proforma) i `DowodKsiegowy` (pozostałe dowody, atrybuty typu jako walidowany `jsonb`); `IDocumentTypeDefinition` (kod, kierunek, pola → `IFieldMetadataProvider`, walidatory, reguła księgowania `IPostingRule`, akcje, seria numeracji, czy KSeF); cykl życia Szkic → Zatwierdzony → Zaksięgowany → Rozliczony → Skorygowany (+ Anulowany tylko dla szkiców/proform); migawka danych stron (sprzedawca/nabywca) w dokumencie. | jeden generyczny agregat; agregat per typ | 05a |
| 026 | Numeracja bez luk | Licznik `serie_numeracji_liczniki` (seria, okres) blokowany `SELECT … FOR UPDATE` w transakcji zatwierdzenia; numer nadawany przy zatwierdzeniu, nie przy szkicu; rollback cofa licznik; wzorzec numeru z tokenami (`{NR}`, `{MM}`, `{RRRR}`, `{KW}`), reset: miesięczny/roczny/brak. | sekwencje PostgreSQL (dziury przy rollbacku — odrzucone) | 05a |
| 027 | Przechowywanie plików | `IFileStorage` (FS, S3/MinIO; Blob w 15a), klucz obiektu `tenants/{tenantId}/{rok}/{uuid}` (losowy), szyfrowanie po stronie aplikacji DEK tenanta (AES-GCM w porcjach), SHA-256 treści jawnej zapisany w metadanych, whitelista typów po sygnaturze. | szyfrowanie po stronie dostawcy storage | 05d |
| 028 | Biblioteka PDF | **Decyzja właściciela 2026-11-26 (Q-02/Q-03):** QuestPDF (licencja Community) **wyłącznie za portem** `IPdfRenderer` + rejestr szablonów; adapter `QuestPdfRenderer` z szablonami w `Infrastructure/Pdf/QuestPdf/` — jedyne miejsce z typami/przestrzenią nazw `QuestPDF` (test architektury + `BannedApiAnalyzers` dla pozostałych przestrzeni i projektów); Application przekazuje tylko modele danych (`FakturaPdfModel` itd.), więc podmiana biblioteki = nowy adapter (z szablonami), bez zmian poza nim. ADR zapisuje warunki licencji Community (próg przychodu) i przegląd przy zmianie modelu dystrybucji. | PDFsharp/MigraDoc — **odrzucony** (od 6.5.0 AGPL-3.0/komercyjna); HTML→PDF przez Chromium/Gotenberg (ciężkie, dodatkowy kontener) | 05d |
| 029 | Generowanie i walidacja XML | Klasy generowane z oficjalnych XSD (XmlSchemaClassGenerator, Apache-2.0 — zweryfikować) w `Infrastructure/{Ksef|Jpk}/Generated`, mapowanie ręczne/Mapperly domena → klasy; walidacja `XmlSchemaSet` przed wysyłką/zapisem; golden files (Verify) per scenariusz; XSD w repo z sumą SHA-256. | ręczne `XDocument` (podatne na błędy) | 06a |
| 030 | Integracja KSeF | Oficjalny klient MF dla .NET, jeśli istnieje i ma akceptowalną licencję (V-06), w przeciwnym razie własny klient HTTP na podstawie OpenAPI KSeF 2.0; poświadczenia (token/certyfikat) per tenant szyfrowane DEK; wysyłka przez outbox + job; maszyna stanów sesji; przechowywanie XML/UPO niemutowalne; tryby offline. | — | 06b |
| 031 | Model KPiR | Kolumny KPiR jako **dane** (definicja wzoru z `obowiazuje_od`, kod kolumny → kwota) zweryfikowane z rozporządzeniem (V-01); wpis w buforze (`Roboczy`) i w księdze (`Zaksiegowany`, Lp ciągła w roku nadawana przy przeniesieniu); storno = nowy wpis ujemny z odwołaniem; okresy Otwarty/Zamknięty/Zablokowany; odblokowanie wymaga step-up + uzasadnienia + audytu. | kolumny jako pola encji (każda zmiana wzoru = migracja i kod) | 07a |
| 032 | Ewidencje VAT i JPK_V7 | `ZapisVat` per dokument i okres z oznaczeniami (GTU, procedury, typ dokumentu) jako danymi; rozliczenie okresu jako agregat `RozliczenieVat` (wersjonowany, korekty = nowa wersja). | wyliczanie JPK „w locie” bez ewidencji | 08a |
| 033 | Rozrachunki i parowanie | `Rozrachunek` (należność/zobowiązanie) per dokument; `Platnosc` z alokacjami; parowanie: scoring regułowy (`IMatchingRule` rejestr) z progiem pewności, auto-akceptacja tylko dla dopasowań jednoznacznych (konfiguracja per tenant). | ML (później, AI) | 11a |
| 034 | Read-model raportów | `IReadDb` (Dapper) w Application jako port, implementacja w Infrastructure, zapytania SQL w plikach per raport; RLS obowiązuje także tu (to samo połączenie z `app.current_tenant`); eksportery jako rejestr (`IReportExporter`: CSV, XLSX — ClosedXML, PDF). | LINQ/EF dla raportów (wydajność) | 12a |
| 035 | Powiadomienia | `INotificationChannel` (e-mail, webhook, in-app) jako rejestr; webhook: podpis HMAC, ochrona SSRF (blokada adresów prywatnych/link-local/metadata, tylko HTTPS, rozwiązywanie DNS przed połączeniem), retry; eskalacje jako reguły. | — | 12b |
| 036 | Backup tenanta | Archiwum ZIP: `manifest.json` (wersja formatu, wersja schematu, tenant, hash każdego pliku), dane per agregat w JSON (NDJSON), pliki załączników; szyfrowanie AES-256-GCM kluczem z hasła (KDF wg ADR-014) lub kluczem tenanta; restore do **nowego** tenanta z mapowaniem ID lub do pustego. | `pg_dump` (nie da się per tenant przy RLS bez wycieku) | 13b |
| 037 | Wdrożenie chmurowe | Azure Container Apps + PostgreSQL Flexible Server (TLS, prywatny endpoint), Key Vault (KEK), Blob, managed identity; Terraform w `infra/azure`; migrator jako ACA Job. **Decyzja właściciela 2026-11-26 (Q-11):** priorytetem jest działanie lokalne (docker compose); Terraform przygotowany i walidowany w etapie 15, **bez wdrażania**. | AKS; App Service | 15b |
| 038 | Ryczałt | Osobny moduł `Ryczalt` (ewidencja przychodów, stawki per rodzaj działalności z reguł), wpięty strategią formy opodatkowania. | rozszerzenie KPiR | 16a |
| 039 | AI | Moduł-wtyczka; `ITextExtractor`/`ISuggestionModel` z adapterami Ollama/Azure OpenAI/no-op; treść dokumentów jako niezaufana; wyjście JSON walidowane schematem; propozycje zapisywane obok decyzji człowieka; MCP tylko odczyt, tenant + uprawnienia użytkownika. | — | 17a |
| 040 | SQLite single-user | Analiza kosztów przed etapem 26. | — | 26 |
| 041 | Stos frontendu | **Decyzja właściciela 2026-11-26 (Q-14):** Angular + TypeScript w `web/`, Angular Material, SPA serwowana przez API (jeden origin). **Angular** (najnowszy stabilny w dniu F0; standalone components, signals, zoneless jeśli stabilny, `strict` TS + `strictTemplates`), **Angular Material + CDK** (MIT, dojrzała a11y, CDK table/overlay/a11y), stan: **signals w serwisach per feature** (+ `httpResource`/`resource` gdy stabilne), bez globalnego store; NgRx SignalStore dopuszczalny dla złożonych modułów po uzasadnieniu; formularze: typed reactive forms (Signal Forms dopiero gdy stabilne); testy: runner domyślny CLI (Vitest/Jest — wg wersji), Playwright e2e + `@axe-core/playwright`; i18n: `@angular/localize`, język źródłowy `pl`; ESLint (`angular-eslint` z regułami a11y szablonów) + Prettier. | React + MUI/TanStack (większa swoboda, więcej decyzji do podjęcia); Vue + PrimeVue; PrimeNG zamiast Material — odrzucony (Q-14) | F0 |
| 042 | Uwierzytelnianie w przeglądarce | **BFF w procesie API**: sesja cookie `__Host-mkp_session` (`HttpOnly; Secure; SameSite=Strict; Path=/`) z nieprzezroczystym uchwytem do `SesjaUzytkownika` (02a), brak tokenów w JS/localStorage/sessionStorage; CSRF: SameSite=Strict + wymagany nagłówek `X-CSRF` z tokenem antiforgery (double-submit) dla metod zmieniających stan; SPA serwowana z tego samego origin co API (brak CORS dla przeglądarki); MFA/step-up/przełączanie firmy jako endpointy `/bff/...`. | JWT w pamięci SPA + refresh w cookie (ryzyko XSS przy kradzieży access tokenu, złożony refresh); osobny serwis BFF z YARP (dodatkowy kontener) | 02f |
| 043 | Generowanie klienta API | **NSwag** (MIT, `dotnet tool` w `.config/dotnet-tools.json`) generuje klienta TypeScript (Angular `HttpClient`) z `docs/api/openapi-v1.json` do `web/src/app/api/generated/` (commitowany); CI sprawdza, że klient jest aktualny względem snapshotu OpenAPI; kwoty pozostają `string`. | openapi-generator `typescript-angular` (wymaga Javy); orval / hey-api (bardziej idiomatyczne TS, młodsze) | F0 |
| 044 | Kontrakt backend-driven UI | `_actions` (01b) + `IFieldMetadataProvider` (pola: typ, etykieta, wymagalność, limity, opcje/źródło słownika, `visible`/`editable` wyliczone dla stanu zasobu, proste deklaratywne warunki zależności między polami w formularzu `visibleWhen`/`requiredWhen` ewaluowane przez generyczny silnik — bez logiki domenowej w SPA) + `IListMetadataProvider` (kolumny, filtry, sortowania z whitelisty) + `INavigationProvider` (menu wg modułów i uprawnień) + `GET /api/v1/me/kontekst`; wersjonowanie kontraktu metadanych. Frontend nie zawiera reguł „kiedy pokazać przycisk/pole”. | statyczne formularze per moduł w SPA (łamie SPEC §9.3) | 02f |
| 045 | Wysyłka JPK do MF | **Decyzja właściciela 2026-11-26 (Q-01):** wysyłka w v1. Port `IJpkGateway` (Application) niezależny od rodzaju JPK; adaptery `FakeJpkGateway` (deterministyczny symulator statusów i UPO — testy, demo, CI) i `MfJpkGateway` (bramka MF wg V-28: inicjacja, szyfrowanie i upload, zakończenie, status, UPO); wysyłka przez outbox + job ze statusami i backoffem; UPO i wysłany plik niemutowalne w `IFileStorage`; dane autoryzujące/certyfikat per tenant szyfrowane DEK, step-up przy konfiguracji i wysyłce; środowisko (test/prod) z konfiguracji instancji. | brak wysyłki (generacja + ręczne oznaczenie — zostaje jako tryb awaryjny z 07c); zewnętrzny program/klient MF | 07d |

---

## 5. Weryfikacja w źródłach pierwotnych (rejestr zadań)

Każdy wiersz to zadanie wykonywane na początku wskazanego etapu (3.6). Wartości liczbowe **nie są** podane w planie celowo.

| ID | Co zweryfikować | Źródło pierwotne (do potwierdzenia) | Etap |
|---|---|---|---|
| V-01 | Wzór KPiR obowiązujący od 2026 r.: lista i kolejność kolumn, kolumny na numer KSeF i identyfikator kontrahenta, zasady wpisów zbiorczych, spis z natury, wymogi formy elektronicznej | Rozporządzenie MF w sprawie prowadzenia KPiR (Dz.U., wersja z 2025/2026) + załącznik; podatki.gov.pl | 05a (przegląd pól wymaganych w dokumencie), 07a (pełna implementacja) |
| V-02 | JPK_PKPIR: aktualna wersja schemy, obowiązek i tryb przesyłania (na żądanie czy cyklicznie, od kiedy), mapowanie kolumn | Strona MF „Struktury JPK”, XSD JPK_PKPIR, broszura | 07c |
| V-03 | JPK_V7M/V7K: aktualna wersja XSD, kody GTU, oznaczenia procedur, typy dokumentów (RO/WEW/FP i inne), oznaczenia związane z KSeF, część deklaracyjna, terminy | XSD JPK_V7(…), rozporządzenie w sprawie szczegółowego zakresu danych w deklaracjach i ewidencji VAT, broszury MF | 08b |
| V-04 | JPK_ST dla podatników prowadzących KPiR: wersja, obowiązek, struktura | Struktury JPK MF | 10c |
| V-05 | FA(3): XSD, broszura informacyjna, pola obowiązkowe/warunkowe, zasady korekt, zaliczek, walut, załącznik, stopka | ksef.podatki.gov.pl, crd.gov.pl (schemy) | 06a |
| V-06 | API KSeF 2.0: uwierzytelnianie (token KSeF, certyfikat KSeF/kwalifikowany, podpis XAdES), sesje interaktywne i wsadowe, szyfrowanie faktur, limity, statusy, UPO, przyrostowe pobieranie, tryb offline24/offline/awaryjny, certyfikaty offline, kody QR na wizualizacji, adresy środowisk test/demo/prod, istnienie i licencja oficjalnego klienta .NET | dokumentacja i OpenAPI KSeF 2.0, repozytoria MF | 06b, 06c |
| V-07 | Stawki VAT, zakres zwolnień (podmiotowe i przedmiotowe, podstawy prawne do oznaczenia na fakturze), limit zwolnienia podmiotowego i zasady proporcji, MPP (próg, załącznik nr 15), odwrotne obciążenie, limit kasowego VAT (mały podatnik) — **zweryfikowane 2026-12-18 w zakresie ADR-073 (05a-2); reszta otwarta (BACKLOG „Luki etapu 05a-2”)** | ustawa o VAT (ISAP), objaśnienia MF | 03a (stawki, limit zwolnienia), 05b (MPP, OO), 08a (kasowy, korekty) |
| V-08 | PIT: skala (progi, stawki, kwota zmniejszająca), liniowy, odliczanie składek społecznych i zdrowotnej (limit dla liniowego), straty z lat ubiegłych, terminy zaliczek, zaliczki kwartalne (warunki), ulgi wpływające na zaliczki | ustawa o PIT (ISAP), podatki.gov.pl | 09b |
| V-09 | ZUS: podstawy wymiaru i stawki na dany rok, preferencyjne, Mały ZUS Plus (warunki, wyliczenie podstawy), ulga na start, składka zdrowotna per forma (zasady 2026), roczne rozliczenie zdrowotnej, terminy płatności, rachunek składkowy | ustawa o s.u.s., ustawa o świadczeniach opieki zdrowotnej, komunikaty ZUS/MRPiPS, zus.pl | 09a |
| V-10 | Pojazdy: limity wartości dla amortyzacji i leasingu (wg emisji/napędu), 75%/20% kosztów, VAT 50%/100%, VAT-26, wymagania ewidencji przebiegu; pojazd prywatny używany w działalności (kilometrówka vs limit procentowy po zmianach od 2019 r., stawki za 1 km — BACKLOG P-01) | ustawa o PIT art. 23 i n., ustawa o VAT art. 86a, objaśnienia | 10b |
| V-11 | Klasyfikacja KŚT (aktualna, źródło danych, licencja/forma), wykaz stawek amortyzacyjnych, amortyzacja jednorazowa/de minimis (limity, warunki), środki niskocenne, degresywna (współczynnik) | rozporządzenie RM w sprawie KŚT, załącznik do ustawy o PIT, GUS | 10a — **zweryfikowano 2026-12-17** w części: KŚT 2016 (Dz.U. 2016 poz. 1864), wykaz stawek, art. 22d/22f/22h/22i/22j/22k/22m (t.j. Dz.U. 2026 poz. 592), limity de minimis i art. 22k ust. 14 na 2026–2027 (kursy NBP), zmiany od 2027 (Dz.U. 2026 poz. 1585); luki P-20–P-23, O-10a-* |
| V-12 | Kursy walut: dzień kursu dla VAT i PIT (dzień poprzedzający), tabela A/B, API NBP | ustawa o VAT art. 31a, ustawa o PIT art. 11a, api.nbp.pl | 05b |
| V-13 | Biała Lista VAT (API, limity zapytań, identyfikator żądania jako dowód), konsekwencje płatności na rachunek spoza listy (próg, ZAW-NR, terminy); VIES (API REST/SOAP, warunki użycia) | wl-api.mf.gov.pl, ustawa o PIT art. 22p, ustawa o VAT, ec.europa.eu | 04b, 11c |
| V-14 | Ryczałt: stawki per rodzaj działalności, ewidencja przychodów (wzór), JPK_EWP (XSD), zdrowotna (progi przychodu), terminy | ustawa o zryczałtowanym podatku, rozporządzenie o ewidencji, struktury JPK | 09c (stawki do symulatora), 16a, 16b |
| V-15 | Terminy podatkowe (VAT, PIT, ZUS, JPK, informacja VAT-UE), przesunięcia na dzień roboczy (dni wolne, sobota) | Ordynacja podatkowa art. 12, ustawy materialne, ustawa o dniach wolnych | 12b |
| V-16 | Retencja dokumentacji (okres przechowywania ksiąg i dowodów), RODO (podstawy, prawo do usunięcia vs obowiązek przechowywania) | Ordynacja podatkowa art. 86, RODO, UODO | 13b |
| V-17 | Moment ujęcia przychodu i kosztu w KPiR (metoda memoriałowa vs uproszczona), koszty bezpośrednie/pośrednie | ustawa o PIT art. 14, 22 | 07b |
| V-18 | Spis z natury: wymagania (termin, zawartość, wycena, zawiadomienia) | rozporządzenie KPiR | 07b |
| V-19 | Formaty bankowe: Elixir-O (paczki), MT940 (przyjęte zamiast „MT938” ze SPEC — rekomendacja przyjęta 2026-11-26, Q-04), CSV głównych banków, format komunikatu przelewu MPP i przelewu na mikrorachunek podatkowy | dokumentacje KIR/banków, MF (mikrorachunek), ustawa o VAT art. 108a | 11b, 11c |
| V-20 | Odsetki ustawowe za opóźnienie (w tym w transakcjach handlowych), rekompensata za koszty odzyskiwania należności (kwoty w EUR, przeliczenie), limit płatności gotówkowych w działalności | ustawa o przeciwdziałaniu nadmiernym opóźnieniom, KC, Prawo przedsiębiorców art. 19, ustawa o PIT art. 22p, obwieszczenia MS | 11a |
| V-21 | Licencje bibliotek: MediatR, AutoMapper, MassTransit, FluentAssertions, FluentValidation, Mapperly, QuestPDF, Scrutor, Otp.NET, ClosedXML, MailKit, XmlSchemaClassGenerator, gitleaks-action (wymaga licencji dla organizacji?), Testcontainers, NetArchTest.eNhancedEdition | repozytoria/strony licencji | 00a |
| V-22 | OWASP ASVS (aktualna wersja i numeracja wymagań L2), Password Storage Cheat Sheet (parametry PBKDF2/Argon2id), API Security Top 10 | owasp.org | 02a, 14a |
| V-23 | HIBP Pwned Passwords range API (warunki, atrybucja) | haveibeenpwned.com | 02a |
| V-24 | VAT-UE (informacja podsumowująca): forma (XML/e-Deklaracje), wersja schemy, terminy | MF e-Deklaracje | 08b |
| V-25 | Elementy faktury (art. 106e), faktury korygujące (art. 106j), zaliczkowe (art. 106f), duplikaty, paragon z NIP jako faktura uproszczona (próg), terminy wystawienia, zaokrąglenia kwot VAT — **zweryfikowane 2026-12-18 w zakresie ADR-073 (05a-2); reszta otwarta (BACKLOG „Luki etapu 05a-2”)** | ustawa o VAT, objaśnienia | 05a, 05b, 05c |
| V-26 | Harmonogram obowiązku KSeF w 2026+ i wyjątki (mali podatnicy, B2C, faktury z kas) | ustawa o VAT (nowelizacja KSeF), ksef.podatki.gov.pl | 06a |
| V-27 | Numer KSeF w tytule przelewu / w dokumentach płatności — czy i od kiedy wymagany | ustawa o VAT, komunikaty MF | 11c |
| V-29 | Frontend: aktualna stabilna wersja Angular i Angular Material, status stabilności (zoneless, `httpResource`, Signal Forms, domyślny test runner CLI), WCAG 2.1 AA (kryteria) i wymogi dostępności dla usług cyfrowych (European Accessibility Act — czy dotyczy produktu), licencje NSwag/Playwright/axe-core | angular.dev, material.angular.dev, w3.org/WAI, akty UE | F0, F13 |
| V-28 | Wysyłka JPK do MF (w v1 — decyzja właściciela 2026-11-26): aktualne API bramki (adresy środowisk test/prod, sekwencja inicjacja → upload → zakończenie → status → UPO), format dokumentu inicjującego, szyfrowanie (algorytm, klucz publiczny MF, kompresja), sposób autoryzacji (podpis kwalifikowany / profil zaufany / dane autoryzujące — dla których rodzajów JPK który), kody statusów i limity, dostępność środowiska testowego, istnienie i licencja oficjalnych bibliotek/przykładów; czy JPK_PKPIR/JPK_ST/JPK_EWP są przesyłane cyklicznie czy na żądanie | MF „e-Dokumenty” / specyfikacja interfejsów bramki JPK, podatki.gov.pl (struktury JPK), ustawa o VAT art. 109 ust. 3b, Ordynacja podatkowa art. 193a | 07d (BACKLOG P-03) |
| V-30 | Różnice kursowe: metoda (kursy faktycznie zastosowane vs NBP), dzień kursu (dzień roboczy poprzedzający dzień przychodu/kosztu i dzień zapłaty), ujęcie w KPiR (przychód/koszt, kolumna), zaokrąglenia | ustawa o PIT art. 11a, 24c, 22 ust. 1h; rozporządzenie KPiR (V-01); api.nbp.pl | 11a (BACKLOG P-02) |


---

## 6. Etapy szczegółowo

Struktura opisu każdego etapu: **Cel · Rozmiar · Zależności · Zakres** (Domain / Application / Infrastructure / API / Uprawnienia) **· Baza i migracje · Reguły i niezmienniki · Bezpieczeństwo i THREAT-MODEL · Rozszerzalność · Testy · Weryfikacja źródeł · Ryzyka i pytania · DoD** (specyficzne; DoD bazowe z 3.5 obowiązuje zawsze).

---

### Etap 00a — ADR-y startowe, szkielet dokumentacji, weryfikacja licencji

**Cel:** zapisać decyzje, które determinują cały kod, zanim powstanie pierwsza linia kodu; przygotować szkielet dokumentacji z SPEC §13.
**Rozmiar:** S. **Zależności:** brak. **Branch:** `etap-00a-adr-dokumentacja` (od `main`).

**Zakres (tylko dokumenty, zero kodu):**
- `docs/adr/000-szablon.md` — szablon (Status, Data, Kontekst, Decyzja, Alternatywy, Konsekwencje, Źródła i data weryfikacji).
- ADR-001 … ADR-009 wg tabeli z sekcji 4 (rekomendacja + alternatywy + konsekwencje). ADR-006 zawiera tabelę bibliotek: nazwa, licencja, URL licencji, data weryfikacji, decyzja. Lista do weryfikacji (V-21): FluentValidation, Riok.Mapperly, Scrutor, Serilog.*, OpenTelemetry.*, Npgsql.*, EFCore.NamingConventions, Quartz, Asp.Versioning.Http, Scalar.AspNetCore, Microsoft.FeatureManagement, NetEscapades.AspNetCore.SecurityHeaders, Otp.NET, MailKit, xUnit, Shouldly, NSubstitute, Bogus, FsCheck, Testcontainers, Respawn, Verify, NetArchTest.eNhancedEdition, Roslynator, Stryker.NET, CycloneDX, QuestPDF, PDFsharp-MigraDoc, ClosedXML, AWSSDK.S3 / Minio, XmlSchemaClassGenerator, gitleaks(-action), Trivy; dodatkowo potwierdzenie statusu licencji MediatR, AutoMapper, MassTransit, FluentAssertions (powód odrzucenia).
- `README.md` — szkic: czym jest projekt, **zastrzeżenie, że narzędzie nie zastępuje doradcy podatkowego** (SPEC §14), sekcja „Uruchomienie w 5 minut” (uzupełniana w 00c), linki do docs.
- `docs/GLOSSARY.md` — tabela: termin PL | odpowiednik EN | definicja | podstawa prawna; startowo: Firma/Tenant, Kontrahent, KPiR, Wpis KPiR, Bufor, Okres rozliczeniowy, Remanent, Spis z natury, KSeF, Numer KSeF, UPO, FA(3), JPK, MPP, OO (odwrotne obciążenie), WDT, WNT, Biała Lista, VIES, Ryczałt, Skala, Liniowy, Zaliczka, ŚT, WNiP, KŚT, DEK, KEK.
- `docs/THREAT-MODEL.md` — szkielet STRIDE: aktywa (dane księgowe, dane osobowe kontrahentów, poświadczenia KSeF, klucze), granice zaufania (klient↔API, API↔DB, API↔KSeF/MF/NBP/VIES, API↔storage, API↔SMTP, joby), diagram przepływu (Mermaid), tabela zagrożeń (ID, STRIDE, komponent, opis, mitygacja, etap, status), sekcja „zmiany per etap”.
- `docs/ARCHITECTURE.md` — C4 poziom 1 i 2 w Mermaid (kontekst: użytkownik, księgowa, KSeF, Biała Lista, VIES, NBP, SMTP, storage; kontenery: API, PostgreSQL, MinIO, Mailpit, Ollama opcjonalnie, migrator), warstwy, moduły, reguły zależności.
- `docs/OPERATIONS.md` — szkielet: konfiguracja, migracje, backup, rotacja kluczy, runbook incydentów.
- `docs/BACKLOG.md` — sekcje: „Odłożone funkcje”, „Pytania o przepisy”, „Dług techniczny”.
- `docs/ZRODLA.md` — rejestr weryfikacji przepisów (ID V-xx, temat, URL, akt/wersja, data dostępu, wynik, etap, uwagi).
- `docs/PERMISSIONS.md` — pusta tabela (uprawnienie | opis | Owner | Accountant | Viewer | Auditor), generowana od 02b.

**Baza:** brak. **Bezpieczeństwo:** szkielet THREAT-MODEL; ADR-006 ogranicza ryzyko licencyjne łańcucha dostaw. **Rozszerzalność:** ADR-002/003/008 definiują mechanizmy SPEC §9.
**Testy:** brak (dokumentacja).
**Weryfikacja:** V-21 (licencje) → ADR-006.
**Ryzyka/pytania:** niejasne warunki licencji QuestPDF/FluentValidation dla dystrybucji self-hosted → pytanie do właściciela, decyzja najpóźniej przed 01b (FluentValidation) i 05d (PDF).
**DoD:** ADR 001–009 zaakceptowane przez właściciela; wszystkie pliki z SPEC §13 istnieją; `PROGRESS.md` zaktualizowany.

---

### Etap 00b — Szkielet solucji, build, analizatory, testy architektury, host API

**Cel:** kompilujący się szkielet czterech warstw i projektów testowych, Central Package Management, analizatory jako błędy, testy architektury łamiące build przy naruszeniu zależności; minimalny host API (health, ProblemDetails, logi, telemetria, nagłówki).
**Rozmiar:** M. **Zależności:** 00a.

**Pliki w korzeniu repo:**
- `global.json` — `sdk.version` = zainstalowany SDK 10.0.x (`dotnet --list-sdks`), `rollForward: latestFeature`, `allowPrerelease: false`.
- `MojeKpir.slnx` — solucja `.slnx` (SDK 10; jeśli narzędzia CI nie obsłużą — `.sln`). Foldery `src`, `tests`.
- `Directory.Build.props`:
  - `TargetFramework=net10.0`, `LangVersion=14` (lub `latest`, jeśli SDK nie przyjmie jawnego), `Nullable=enable`, `ImplicitUsings=enable`.
  - `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild=true`, `GenerateDocumentationFile=true` + `NoWarn` `CS1591` (dokumentacja XML niewymagana; plik potrzebny do IDE0005).
  - `Deterministic=true`, `ContinuousIntegrationBuild=true` gdy `$(CI)` = `true`.
  - `RestorePackagesWithLockFile=true`; `RestoreLockedMode=true` w CI.
  - `NuGetAudit=true`, `NuGetAuditMode=all`, `NuGetAuditLevel=low` (podatny pakiet = ostrzeżenie = błąd).
  - `InvariantGlobalization=false` (kultura `pl-PL` potrzebna w PDF/raportach; w kodzie zawsze jawne `CultureInfo`).
  - Dla wszystkich projektów: `Roslynator.Analyzers` i `Microsoft.CodeAnalysis.BannedApiAnalyzers` (`PrivateAssets=all`) + `AdditionalFiles` → `BannedSymbols.txt`.
- `Directory.Packages.props` — `ManagePackageVersionsCentrally=true`, `CentralPackageTransitivePinningEnabled=true`; wersje: **najnowsze stabilne zgodne z net10.0 w dniu implementacji** (zapisać w PROGRESS). Pakiety w 00b: `Roslynator.Analyzers`, `Microsoft.CodeAnalysis.BannedApiAnalyzers`, `Serilog.AspNetCore`, `Serilog.Formatting.Compact`, `Serilog.Sinks.OpenTelemetry`, `OpenTelemetry.Extensions.Hosting`, `OpenTelemetry.Instrumentation.AspNetCore`, `OpenTelemetry.Instrumentation.Http`, `OpenTelemetry.Instrumentation.Runtime`, `OpenTelemetry.Exporter.OpenTelemetryProtocol`, `Microsoft.AspNetCore.OpenApi`, `Scalar.AspNetCore`, `NetEscapades.AspNetCore.SecurityHeaders`; testowe: `Microsoft.NET.Test.Sdk`, `xunit.v3` lub `xunit` (wg ADR-005), `xunit.runner.visualstudio`, `Shouldly`, `NSubstitute`, `NSubstitute.Analyzers.CSharp`, `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Extensions.TimeProvider.Testing`, `NetArchTest.eNhancedEdition`, `coverlet.collector`, `coverlet.msbuild`. Pozostałe pakiety dodaje etap, który ich używa.
- `BannedSymbols.txt` — `P:System.DateTime.Now`, `P:System.DateTime.UtcNow`, `P:System.DateTime.Today`, `P:System.DateTimeOffset.Now`, `P:System.DateTimeOffset.UtcNow` („użyj TimeProvider”), `M:System.Guid.NewGuid` („użyj IIdGenerator”), `M:System.Console.WriteLine(System.String)` i przeciążenia („użyj ILogger”).
- `.editorconfig` — styl (file-scoped namespaces, `_camelCase` pól prywatnych, `var` gdy typ oczywisty), severity: `IDE0005=error`, `CA2007=none` (ASP.NET Core), `CA1848=error` (wymusza `LoggerMessage`/source-generated logging), `CA1062=none` (nullable), reguły Roslynator nie kolidujące z IDE; komentarz z uzasadnieniem każdej wyłączonej reguły.
- `.gitattributes` (`* text=auto eol=lf`), `nuget.config` (`<clear/>` + nuget.org + `packageSourceMapping`).
- `.config/dotnet-tools.json` — `dotnet-ef`, `CycloneDX`, `dotnet-stryker`, `dotnet-reportgenerator-globaltool` (wersje przypięte).

**Projekty `src/`:**
- `MojeKpir.Domain` — bez pakietów (poza analizatorami). `AssemblyReference.cs` (klasa-znacznik dla testów architektury).
- `MojeKpir.Application` → Domain. `AssemblyReference.cs`. Dozwolone pakiety (od 01b): `Microsoft.Extensions.DependencyInjection.Abstractions`, `Microsoft.Extensions.Logging.Abstractions`, `Microsoft.Extensions.Options`, `Microsoft.Extensions.Configuration.Abstractions`, `Microsoft.Extensions.Caching.Hybrid` (od 03a), `FluentValidation`, `Riok.Mapperly`.
- `MojeKpir.Infrastructure` → Application. `AssemblyReference.cs`.
- `MojeKpir.Api` (Web SDK) → Application, Infrastructure:
  - `Program.cs` — tylko wywołania metod rozszerzających (`builder.AddObservability()`, `builder.Services.AddApiDefaults(builder.Configuration)`, `app.UseApiDefaults()`, `app.MapHealthEndpoints()`); `public partial class Program;`.
  - `Hosting/ObservabilityExtensions.cs` — Serilog (`ReadFrom.Configuration`, `RenderedCompactJsonFormatter` na konsolę, `FromLogContext`), OpenTelemetry (traces: AspNetCore, HttpClient; metrics: AspNetCore, Runtime, `Meter("MojeKpir")`; logs), eksport OTLP tylko gdy ustawiony `OTEL_EXPORTER_OTLP_ENDPOINT`.
  - `Hosting/SecurityExtensions.cs` — HTTPS redirection + HSTS (poza Development), `ForwardedHeaders` (konfigurowalne `KnownProxies/KnownNetworks`, domyślnie puste), nagłówki przez NetEscapades (`X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, restrykcyjna `Permissions-Policy`, `X-Frame-Options: DENY`, CSP `default-src 'none'; frame-ancestors 'none'`; wyjątek dla UI Scalar tylko poza produkcją), Kestrel `AddServerHeader=false`.
  - `Hosting/ProblemDetailsExtensions.cs` — `AddProblemDetails` + `CustomizeProblemDetails` (dodaje `traceId`), `UseExceptionHandler` (500 bez szczegółów), `UseStatusCodePages`.
  - `Hosting/HealthEndpoints.cs` — `/health/live` (proces), `/health/ready` (checki z tagiem `ready`; DB od 01c); bez szczegółów poza Development.
  - `Hosting/OpenApiExtensions.cs` — `AddOpenApi("v1")`; `MapOpenApi()` + `MapScalarApiReference()` tylko gdy nie Production i `OpenApi:Enabled=true`.
  - Kestrel `Limits.MaxRequestBodySize` = 1 MB globalnie (upload ma własny limit od 05d).
  - `appsettings.json` (bez sekretów), `appsettings.Development.json`, `Properties/launchSettings.json`.

**Projekty `tests/`:**
- `tests/Directory.Build.props` (importuje główny): `IsPackable=false`, `NoWarn` `CA1707`, globalne `Using` (Shouldly, Xunit).
- `MojeKpir.Domain.UnitTests`, `MojeKpir.Application.UnitTests` — po jednym teście dymnym.
- `MojeKpir.Infrastructure.IntegrationTests` — szkielet (Testcontainers od 01c).
- `MojeKpir.Api.IntegrationTests`: `HealthEndpointTests` (`/health/live` → 200), `SecurityHeadersTests` (nagłówki, brak `Server`), `ProblemDetailsTests` (nieznana trasa → 404 bez szczegółów; endpoint testowy rzucający wyjątek, rejestrowany tylko w fabryce testowej → 500 `application/problem+json` bez stack trace i bez treści wyjątku, z `traceId`).
- `MojeKpir.Architecture.Tests`:
  - `LayerDependencyTests` (NetArchTest): Domain ↛ Application/Infrastructure/Api; Application ↛ Infrastructure/Api; Infrastructure ↛ Api.
  - `ForbiddenDependencyTests`: Domain i Application ↛ `Microsoft.EntityFrameworkCore*`, `Microsoft.AspNetCore*`, `System.Text.Json*`, `Newtonsoft.Json*`, `Npgsql*`, `Dapper`, `Quartz*`; Domain ↛ `Microsoft.Extensions.*`.
  - `ProjectReferenceTests`: parsowanie `.csproj` (XML) i porównanie `ProjectReference`/`PackageReference` z dozwoloną macierzą per projekt (łapie referencje, których NetArchTest nie zobaczy, gdy typ nie jest jeszcze używany).
  - `DomainPurityTests` (refleksja; na razie przechodzą trywialnie): brak pól/właściwości `double`/`float` w Domain; brak `DateTime` w Domain; od 01a: brak publicznych setterów w typach `Entity`/`AggregateRoot`.
- `MojeKpir.Security.Tests` — szkielet + referencja do Api (scenariusze od 02b).
- `tests/MojeKpir.Testing` — wspólne: `ApiFactory : WebApplicationFactory<Program>` z `FakeTimeProvider`.

**Baza:** brak. **Bezpieczeństwo/THREAT-MODEL:** nagłówki, brak wycieku wyjątków, OpenAPI/Scalar poza produkcją (Information Disclosure).
**Rozszerzalność:** `Program.cs` bez logiki — przygotowanie pod auto-rejestrację (01b).
**Testy:** jak wyżej; `dotnet build -c Release -v q --nologo`, `dotnet test --nologo`.
**Ryzyka/pytania:** `LangVersion=14` vs domyślny SDK; xUnit v3 + `dotnet test` w .NET 10 (Microsoft.Testing.Platform vs VSTest) — jedna ścieżka wg ADR-005; `.slnx` w narzędziach.
**DoD:** build bez ostrzeżeń; test architektury czerwony po celowym dodaniu referencji Domain→Infrastructure (sprawdzić i cofnąć); analizator zgłasza błąd dla `DateTime.Now` (sprawdzić i cofnąć); `/health/live` = 200.

---

### Etap 00c — Docker, docker compose, CI, łańcuch dostaw

**Cel:** `docker compose up` stawia środowisko lokalne; CI buduje, testuje, skanuje kod, sekrety, zależności i obraz, produkuje SBOM.
**Rozmiar:** M. **Zależności:** 00b.

**Pliki:**
- `src/MojeKpir.Api/Dockerfile` (multi-stage): `mcr.microsoft.com/dotnet/sdk:10.0` (restore z lock-file → `publish -c Release`), runtime `mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra` lub inny wariant **z ICU** (chiseled bez ICU nie obsłuży `pl-PL` — zweryfikować tag), `USER $APP_UID` (non-root), `ASPNETCORE_HTTP_PORTS=8080`, brak powłoki; uruchamiany z `read_only: true` (zapis tylko `tmpfs /tmp`). Etap `migrator` dochodzi w 01c.
- `.dockerignore`.
- `docker-compose.yml`:
  - `postgres` (`postgres:17-alpine` — zgodny z docelowym Azure Flexible Server; sprawdzić dostępność 18), wolumen, healthcheck `pg_isready`, `docker/postgres/init/01-roles.sh` (rola `mojekpir_owner` — właściciel bazy; `mojekpir_app` `LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEDB NOCREATEROLE`; hasła z env), port wyłącznie `127.0.0.1`.
  - `minio` + `minio-init` (`minio/mc`: bucket `mojekpir`, użytkownik aplikacyjny z polityką ograniczoną do bucketu), porty `127.0.0.1`.
  - `mailpit` (SMTP 1025, UI 8025 na `127.0.0.1`).
  - `ollama` w profilu `ai`.
  - `api` (build z Dockerfile, `read_only: true`, `tmpfs: [/tmp]`, `cap_drop: [ALL]`, `security_opt: [no-new-privileges:true]`, env z `.env`, `depends_on: postgres (healthy)`; od 01c także `migrator (service_completed_successfully)`).
  - profil `observability`: Aspire Dashboard lub otel-collector (podgląd OTLP lokalnie).
- `.env.example` — wszystkie zmienne z przykładowymi wartościami i komentarzem „zmień przed użyciem”.
- `.github/workflows/ci.yml` (push do `main`, `pull_request`; `permissions: contents: read`; akcje przypięte do SHA z komentarzem wersji):
  1. `actions/checkout`; `actions/setup-dotnet` (`global-json-file`, cache NuGet po `packages.lock.json`).
  2. `dotnet restore --locked-mode`.
  3. `dotnet format --verify-no-changes --no-restore`.
  4. `dotnet build -c Release --no-restore`.
  5. `dotnet test -c Release --no-build` z coverage (cobertura); Testcontainers na `ubuntu-latest`.
  6. ReportGenerator → `GITHUB_STEP_SUMMARY`; progi pokrycia (coverlet.msbuild `Threshold`) od 01a/01b.
  7. `scripts/ci/check-vulnerable.sh` — `dotnet list package --vulnerable --include-transitive`, fail przy wyniku.
  8. `scripts/ci/check-todo.sh` — fail przy `TODO|FIXME|HACK` w `src/`.
  9. job `compose-smoke`: `docker compose up -d --build`, oczekiwanie na `/health/ready`, `docker compose down -v`.
- `.github/workflows/codeql.yml` — `github/codeql-action` (`languages: csharp`, `build-mode: manual`, `queries: security-and-quality`), push/PR/cron tygodniowy, `permissions: security-events: write`.
- `.github/workflows/secrets-scan.yml` — gitleaks na pełnej historii (`fetch-depth: 0`); jeśli `gitleaks-action` wymaga licencji (V-21) — binarka/obraz `gitleaks` wprost. `.gitleaks.toml` z allowlist dla `.env.example`.
- `.github/workflows/container.yml` — build obrazu (`docker/build-push-action`, bez push w PR), `aquasecurity/trivy-action` (image: `severity: HIGH,CRITICAL`, `exit-code: 1`, `ignore-unfixed: true`; config scan Dockerfile/compose), SBOM: `dotnet CycloneDX` (NuGet) + Trivy `--format cyclonedx` (obraz) jako artefakty; raport licencji z SBOM.
- `.github/dependabot.yml` — `nuget` (`/`), `github-actions` (`/`), `docker` (`/src/MojeKpir.Api`); tygodniowo; grupy (`microsoft-*`, `opentelemetry-*`, `efcore`, `test`).
- `.github/pull_request_template.md` — checklista DoD z 3.5. `SECURITY.md` — zgłaszanie podatności.
- README: „Uruchomienie w 5 minut” (`cp .env.example .env`, `docker compose up -d`, adresy usług).

**Baza:** skrypt ról (bez tabel). **Bezpieczeństwo/THREAT-MODEL:** porty tylko `127.0.0.1`; kontener non-root, read-only, bez capabilities; SAST/SCA/sekrety/obraz; akcje przypięte SHA; minimalne `permissions`. Wpisy: Tampering (łańcuch dostaw), Elevation (kontener).
**Testy:** CI zielone; `compose-smoke`.
**Ryzyka/pytania:** rozmiar obrazu z ICU; licencja gitleaks-action; Testcontainers tylko na runnerach Linux.
**DoD:** wszystkie workflowy zielone; Trivy bez HIGH/CRITICAL (lub wyjątek w `.trivyignore` z datą wygaśnięcia i uzasadnieniem); SBOM jako artefakt; README „5 minut” sprawdzone.

---

### Etap 01a — SharedKernel domeny: encje, agregaty, Result/Error, value objects

**Cel:** fundament DDD bez zależności zewnętrznych, w pełni pokryty testami (w tym property-based), z mutation testingiem.
**Rozmiar:** M. **Zależności:** 00b. **Podejście:** TDD.

**Pliki `src/MojeKpir.Domain/SharedKernel/`:**
- `Primitives/Entity.cs` — `abstract class Entity<TId> where TId : struct, IStronglyTypedId` (równość po Id i typie).
- `Primitives/AggregateRoot.cs` — `abstract class AggregateRoot<TId> : Entity<TId>`; prywatna lista `IDomainEvent`; `protected void Raise(IDomainEvent)`, `IReadOnlyCollection<IDomainEvent> DomainEvents`, `void ClearDomainEvents()`; interfejs `IAggregateRoot` (niegeneryczny, dla interceptora).
- `Primitives/IStronglyTypedId.cs` — `interface IStronglyTypedId { Guid Value { get; } }`. Wzorzec ID: `public readonly record struct KontrahentId(Guid Value) : IStronglyTypedId;` (Id tworzy Application przez `IIdGenerator`, domena przyjmuje Id w fabryce).
- `Primitives/ITenantOwned.cs` — `TenantId TenantId { get; }`; `TenantId` jako strongly-typed ID.
- `Events/IDomainEvent.cs` — marker; zdarzenia jako `sealed record` z typami prostymi (Guid, string, decimal, DateOnly, enum); **bez czasu** (czas zapisuje outbox z `TimeProvider`).
- `Events/EventContractAttribute.cs` — `[EventContract(string name, int version)]` (BCL-only; używany przez outbox w 01c).
- `Results/Error.cs` — `sealed record Error(string Code, string Message, ErrorType Type, IReadOnlyDictionary<string, string[]>? Details = null)`; fabryki `Validation/NotFound/Conflict/Forbidden/Unauthorized/BusinessRule/Failure`; `Error.None`.
- `Results/ErrorType.cs` — enum.
- `Results/Result.cs`, `Results/ResultOfT.cs` — `IsSuccess`, `Error`, `Value` (wyjątek przy dostępie do `Value` porażki), konwersje niejawne z `T`/`Error`, `Result.Combine(...)`; oba typy implementują `IResultFactory<TSelf>` (`static abstract TSelf Failure(Error error)`) — potrzebne behaviors w 01b.
- `Results/ResultExtensions.cs` — `Map`, `Bind`, `Ensure`, `Match`, `Tap` (sync i async) — tylko te, które będą używane przez handlery 01b (bez nadmiaru).
- `Money/Waluta.cs` — VO kodu ISO 4217 (3 wielkie litery), lista obsługiwanych walut i ich miejsc dziesiętnych jako statyczna tabela (PLN, EUR, USD, GBP, CHF, CZK, … — tabela kodów ISO to standard, nie przepis), `Waluta.PLN`.
- `Money/Money.cs` — `readonly record struct Money(decimal Amount, Waluta Currency)`: `Create` (zaokrąglenie do miejsc waluty, `MidpointRounding.AwayFromZero`), `Zero(waluta)`, operatory `+`/`-` (różne waluty → `InvalidOperationException` — błąd programistyczny), `Multiply(decimal factor)` z zaokrągleniem, `Negate`, `IsZero/IsNegative`, `Allocate(IReadOnlyList<decimal> weights)` (podział z resztą rozdzielaną deterministycznie — suma części = całość), `ToString()` invariant. Brak `double`/`float`.
- `Money/Zaokraglanie.cs` — jedyne miejsce polityki zaokrągleń (`AwayFromZero`, precyzja per waluta, osobno dla kursów: 4–6 miejsc — wartość z ADR-007).
- `Identyfikatory/Nip.cs` — 10 cyfr, suma kontrolna (wagi algorytmu NIP), normalizacja (usuwa `-`, spacje, prefiks `PL`), `ToString()` bez kresek, `Formatowany()`.
- `Identyfikatory/Regon.cs` — 9 lub 14 cyfr, suma kontrolna dla obu długości.
- `Identyfikatory/Iban.cs` — normalizacja, długość per kraj (tabela długości dla krajów EOG — standard ISO 13616), mod-97; `Nrb` (26 cyfr PL) jako widok `Iban` z `PL`; `Maskowany()` (ostatnie 4 cyfry) — używany w logach.
- `Identyfikatory/NumerVatUe.cs` — prefiks kraju UE + część krajowa (walidacja formatu ogólnego; szczegóły per kraj nie są wymagane w v1 — weryfikacja i tak przez VIES).
- `Adresy/KodKraju.cs` — ISO 3166-1 alpha-2 (tabela kodów, standard). Przynależność do UE **nie** jest częścią VO — to dana zmienna w czasie, trafia do reguł (03a, klucz `Ue.PanstwaCzlonkowskie`).
- `Adresy/Adres.cs` — ulica, nr budynku, nr lokalu, kod pocztowy, miejscowość, kraj; walidacja kodu pocztowego dla PL (`NN-NNN`), wymagane pola minimalne; dla zagranicy — linie adresu dowolne (FA(3) dopuszcza adres w liniach — potwierdzone w 06a).
- `Okresy/OkresPodatkowy.cs` — `Rok`, `Miesiac?`, `Kwartal?`, rodzaj (Miesiac/Kwartal/Rok); `Zawiera(DateOnly)`, `Poczatek/Koniec`, `Nastepny/Poprzedni`, `Miesiace()`.
- `Procenty/Procent.cs` — decimal 0–100 z precyzją; `ProcentOdliczenia.cs` — `Procent` z fabrykami `Pelne` (100), `Polowa` (50), `Brak` (0) oraz `Inny(decimal)` (np. proporcja/prewspółczynnik — dozwolone wartości ograniczają reguły).
- `Vat/StawkaVat.cs` — rodzaj (`Procentowa` z wartością, `Zwolniona`, `NiePodlega` z wariantem, `OdwrotneObciazenie`, `ZeroKrajowa/ZeroWdt/ZeroEksport` — dokładna lista wariantów zostanie potwierdzona w 06a/08b z FA(3) i JPK_V7; w 01a tylko struktura `Rodzaj + Wartosc?` z walidacją spójności, **bez listy obowiązujących stawek** — te są w regułach 03a).
- Domain nie zna „teraz”: daty i znaczniki czasu wchodzą parametrami metod (`IBusinessCalendar` powstaje w Application w 02a).

**Celowo NIE w 01a:** `NumerKsef` (format do weryfikacji V-06 → 06a), `NumerDokumentu` (05a), konkretne wartości stawek (03a).

**Testy `tests/MojeKpir.Domain.UnitTests/SharedKernel/`:** testy przykładowe + FsCheck:
- `Money`: łączność i przemienność dodawania, `a + b - b == a`, zaokrąglenie idempotentne, `Allocate` — suma części == całość dla losowych wag, brak części ujemnych dla dodatnich wag, wyjątek dla różnych walut; przypadki `x.xx5` zaokrąglane od zera (także ujemne).
- `Nip`/`Regon`/`Iban`: generatory poprawnych numerów (FsCheck `Arbitrary`) → zawsze poprawne; zmiana jednej cyfry → niepoprawny; normalizacja formatów.
- `OkresPodatkowy`: `Nastepny(Poprzedni(x)) == x`, każdy dzień roku należy do dokładnie jednego miesiąca/kwartału.
- `Result`: dostęp do `Value` porażki rzuca; `Bind` skraca na błędzie.
- `Entity`/`AggregateRoot`: równość, zdarzenia zbierane i czyszczone.

**Pliki pomocnicze:** `tests/MojeKpir.Domain.UnitTests/stryker-config.json` (projekt Domain, `thresholds: high 85, low 70, break 70` — wartości inżynierskie, do korekty w ADR-005), `.github/workflows/mutation.yml` (nocny cron + ręczny `workflow_dispatch`, raport HTML jako artefakt); próg pokrycia Domain ≥ 90% (`coverlet.msbuild` `Threshold=90` `ThresholdType=line,branch` w csproj testów Domain).
**Testy architektury (dodane):** Value objects (`record`/`record struct`) w `SharedKernel` są niemutowalne (brak setterów publicznych/`init` dopuszczalne tylko w rekordach przez konstruktor fabryczny — reguła: konstruktory VO `private`, tworzenie przez `Create` zwracające `Result`); zdarzenia domenowe są `sealed record` i mają tylko typy proste; `IStronglyTypedId` to `readonly record struct`.

**Baza:** brak. **Bezpieczeństwo:** `Iban.Maskowany()`/`Nip` bez danych w `ToString()` debug — przygotowanie pod maskowanie logów (02c). **Rozszerzalność:** n/d (fundament).
**Ryzyka:** nadmiar API w `Result` — trzymać minimum; tabela miejsc dziesiętnych walut — dane statyczne ISO, nie przepis.
**DoD:** pokrycie Domain ≥ 90%; Stryker lokalnie ≥ próg break; testy architektury dla VO/zdarzeń zielone; GLOSSARY uzupełniony o VO.

---

### Etap 01b — Kernel aplikacji: dispatcher CQRS, behaviors, IEndpoint, IModule, katalog akcji, konwencje API

**Cel:** mechanizmy SPEC §9 pkt 1–4, 6–8 w warstwie Application/Api, na których opiera się każdy slice.
**Rozmiar:** M. **Zależności:** 01a. **ADR na starcie:** 010 (konwencje API), 011 (pipeline).

**Pliki `src/MojeKpir.Application/Abstractions/`:**
- `Messaging/IRequest.cs` (`IRequest<TResponse>`), `ICommand.cs` (`ICommand : IRequest<Result>`, `ICommand<T> : IRequest<Result<T>>`), `IQuery.cs` (`IQuery<T> : IRequest<Result<T>>`), `IRequestHandler.cs` (`Task<TResponse> Handle(TRequest, CancellationToken)`), aliasy `ICommandHandler<...>`, `IQueryHandler<...>`.
- `Messaging/IPipelineBehavior.cs` — `Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)`; `PipelineOrderAttribute(int order)`.
- `Messaging/IDispatcher.cs` + `Messaging/Dispatcher.cs` — rozwiązuje handler i behaviors (posortowane po `PipelineOrder`, filtrowane przez ograniczenia generyczne, np. `where TRequest : ICommand`), cache skompilowanych wrapperów per typ żądania (`ConcurrentDictionary<Type, RequestHandlerWrapper>`), bez refleksji na ścieżce gorącej.
- `Messaging/Behaviors/LoggingBehavior.cs` (`[PipelineOrder(100)]`) — loguje nazwę typu, czas, wynik (kod błędu), **nie loguje treści żądania**; `LoggerMessage` source-generated.
- `Messaging/Behaviors/ValidationBehavior.cs` (`[PipelineOrder(300)]`) — wszystkie `IValidator<TRequest>` (FluentValidation), agregacja błędów do `Error.Validation` z `Details` (pole → komunikaty); zwraca `Result` porażki bez wywołania handlera (ograniczenie `where TResponse : IResultFactory<TResponse>`; interfejs w Domain/SharedKernel ze `static abstract TSelf Failure(Error error)`, implementowany przez `Result` i `Result<T>` — dzięki temu bez refleksji).
- `Messaging/Behaviors/UnitOfWorkBehavior.cs` (`[PipelineOrder(600)]`, tylko `ICommand*`) — `IUnitOfWork.BeginAsync`, po sukcesie `CommitAsync`, po porażce/wyjątku `RollbackAsync`. Implementacja `IUnitOfWork` w 01c (w 01b testy z fake'iem).
- `Persistence/IUnitOfWork.cs`, `Persistence/IIdGenerator.cs`.
- `Modules/IModule.cs` — `string Name { get; }`, `void AddServices(IServiceCollection services, IConfiguration configuration)`; `Modules/ModuleCatalog.cs` — lista włączonych modułów z konfiguracji `Modules:Enabled` + assembly do skanowania.
- `Actions/ResourceAction.cs` (`Id, Label, Method, Href, Enabled, DisabledReason`), `Actions/IActionProvider.cs` (`IEnumerable<ResourceAction> GetActions(TResource resource, ActionContext context)`), `Actions/ActionContext.cs` (zbiór uprawnień bieżącego użytkownika jako `IReadOnlySet<string>`; budowany przez `IActionContextFactory`, którego implementację produkcyjną dostarcza 02b; w 01b/01c implementacja istnieje wyłącznie w projektach testowych), `Actions/IActionCatalog.cs` + `ActionCatalog.cs` (zbiera wszystkie providery dla `TResource`, kolejność stabilna, `enabled=false` + `disabledReason` gdy brak uprawnienia lub stan nie pozwala — providery zwracają akcje także niedostępne, by UI mógł pokazać powód).
- `Paging/CursorPage.cs`, `Paging/PageRequest.cs` (`Limit` 1–100, domyślnie 25), `Paging/SortSpec.cs` (parsowanie `sort=a,-b` względem whitelisty pól przekazanej przez zapytanie), `Paging/ICursorCodec.cs` (implementacja HMAC w Infrastructure 01c).
- `Validation/` — wspólne reguły FluentValidation (`MustBeValidNip()`, `MustBeValidIban()`, `MaxLengthSafe` itp.) korzystające z VO z 01a.
- `DependencyInjection.cs` — `AddApplication(IServiceCollection, IConfiguration, ModuleCatalog)`: Scrutor skanuje assembly modułów: `IRequestHandler<,>`, `IValidator<>`, `IPipelineBehavior<,>` (open generic), `IActionProvider<>`, `IModule`; rejestracja `TimeProvider.System`, `IIdGenerator`.

**Pliki `src/MojeKpir.Api/`:**
- `Endpoints/IEndpoint.cs` — `void MapEndpoint(IEndpointRouteBuilder app)`.
- `Endpoints/EndpointRegistration.cs` — skanuje assembly z `ModuleCatalog` (+ Api), tworzy instancje `IEndpoint` i wywołuje `MapEndpoint` na grupie `/api/v{version:apiVersion}` z `ApiVersionSet` (Asp.Versioning.Http).
- `Endpoints/ResultHttpExtensions.cs` — `Result`/`Result<T>` → `IResult`: sukces 200/201/204; `ErrorType` → 400 (Validation, z `errors`), 401, 403, 404, 409 (Conflict), 422 (BusinessRule), 500 (Failure, bez szczegółów); zawsze `code` w ProblemDetails.
- `Endpoints/ResourceResponse.cs` — wrapper DTO + `_actions` (atrybut `JsonPropertyName("_actions")` — dozwolony w Api).
- `Hosting/JsonExtensions.cs` — `ConfigureHttpJsonOptions`: camelCase, enumy jako stringi, `DateOnly` ISO, konwerter kwot (decimal ↔ string z kropką, odrzuca notację wykładniczą i więcej miejsc niż dopuszczalne), `UnmappedMemberHandling.Disallow` (odrzuca nieznane pola — ochrona przed mass assignment i literówkami), limity głębokości.
- `Hosting/FeatureFlagsExtensions.cs` — `Microsoft.FeatureManagement.AspNetCore` (flagi z konfiguracji; filtr per tenant dochodzi w 02b).
- `Hosting/ApiVersioningExtensions.cs`.
- Test snapshotu OpenAPI: `tests/MojeKpir.Api.IntegrationTests/OpenApi/OpenApiSnapshotTests.cs` (Verify) — porównuje `/openapi/v1.json` z `docs/api/openapi-v1.json`; zmiana API = zaktualizowany snapshot w PR.

**Pakiety (dodane do CPM):** `Scrutor`, `FluentValidation`, `FluentValidation.DependencyInjectionExtensions`, `Riok.Mapperly`, `Asp.Versioning.Http`, `Microsoft.FeatureManagement.AspNetCore`, `Microsoft.Extensions.*.Abstractions`, `Verify.XunitV3` (lub `Verify.Xunit`).
**Uprawnienia:** brak (mechanizm w 02b). **Baza:** brak.
**Reguły/niezmienniki:** handler nie może zostać wywołany z pominięciem pipeline'u (tylko `IDispatcher`); komendy niosą wyłącznie dane wejściowe (nigdy encje); każdy request ma dokładnie jeden handler (test startowy: walidacja rejestracji — brak handlera lub duplikat → wyjątek przy starcie).
**Bezpieczeństwo/THREAT-MODEL:** `UnmappedMemberHandling.Disallow` (mass assignment), brak treści żądań w logach, ProblemDetails bez szczegółów, kursor podpisany (Tampering). Wpisy w THREAT-MODEL.
**Rozszerzalność:** dostarcza SPEC §9.1 (IEndpoint), §9.2 (Scrutor), §9.3 (katalog akcji — `IFieldMetadataProvider`/`IListMetadataProvider` w 04a, gdy pojawi się pierwszy konsument), §9.4 (behaviors z atrybutem kolejności), §9.5 (IModule), §9.7 (feature flags), §9.8 (wersjonowanie API).
**Testy:**
- Application.UnitTests: dispatcher wywołuje jedyny handler; behaviors w kolejności `PipelineOrder` (behavior testowy zapisujący kolejność); `ValidationBehavior` zwraca `Validation` z polami i nie woła handlera; `UnitOfWorkBehavior` — commit tylko po sukcesie, rollback po porażce i wyjątku, nie działa dla `IQuery`; `LoggingBehavior` nie loguje właściwości żądania (sink testowy); brak handlera → błąd rejestracji przy starcie; `ActionCatalog` — akcje bez uprawnienia mają `enabled=false` i powód.
- Api.IntegrationTests: mapowanie `ErrorType` → statusy i `code`; JSON odrzuca nieznane pola (400); kwoty jako string w obie strony; snapshot OpenAPI.
- Architecture.Tests: handlery są `sealed` i `internal`; nazwy: `*Command`, `*Query`, `*Handler`, `*Validator`, `*Endpoint`; `IEndpoint` tylko w Api; brak `IRequestHandler` w Api/Infrastructure (poza testowymi).
**Ryzyka:** generyczne ograniczenia behaviors (Command vs Query) — rozwiązać markerami interfejsów; wydajność dispatchera — benchmark niewymagany, ale brak refleksji per wywołanie.
**DoD:** pokrycie Application ≥ 85%; snapshot OpenAPI w repo; ADR-010/011 zaakceptowane.

---

### Etap 01c — Kernel infrastruktury: EF Core, UoW, outbox/inbox, Quartz, migration bundle, harness testów, test rozszerzalności

**Cel:** trwałość i asynchroniczna komunikacja modułów działające end-to-end, przetestowane na prawdziwym PostgreSQL; pierwszy dowód rozszerzalności (SPEC §9.9) na module przykładowym w osobnym assembly.
**Rozmiar:** L. **Zależności:** 01b, 00c. **ADR na starcie:** 012 (joby i migracje); implementacja ADR-007/008/009.

**Pliki `src/MojeKpir.Infrastructure/`:**
- `Persistence/AppDbContext.cs` — `OnModelCreating` stosuje `IEntityTypeConfiguration<>` z assembly włączonych modułów (przez `IModelConfigurationSource` rejestrowane przez `IModule` warstwy Infrastructure — nowy moduł nie edytuje DbContext); `ConfigureConventions`: `decimal` → `numeric(18,2)` domyślnie (wyjątki jawnie), konwertery dla wszystkich `IStronglyTypedId` (skan typów), `DateOnly` natywnie; `UseSnakeCaseNamingConvention()`.
- `Persistence/DatabaseOptions.cs` (`Provider`, `ConnectionStrings:App` — rola `mojekpir_app`; `ConnectionStrings:Migrations` — tylko dla bundle/testów), walidacja `ValidateOnStart`.
- `Persistence/Providers/IDbProviderStrategy.cs` (interfejs w Infrastructure — szczegół techniczny, Application go nie zna) + `PostgreSqlProviderStrategy.cs` (konfiguracja Npgsql, `EnableRetryOnFailure` wyłączone przy jawnych transakcjach lub z `ExecutionStrategy` wrapperem w UoW, mapowanie `xmin`).
- `Persistence/UnitOfWork.cs` — `IUnitOfWork` na `AppDbContext` (`BeginTransactionAsync(ReadCommitted)`, `SaveChangesAsync` + commit; strategia wykonania obejmuje całą transakcję).
- `Persistence/Interceptors/DomainEventsToOutboxInterceptor.cs` — w `SavingChanges` zbiera zdarzenia z `IAggregateRoot` z ChangeTrackera, serializuje przez `IEventSerializer`, dodaje `OutboxMessage` (tenant z `ITenantContext` — w 01c wartość null/system; od 02b wymagany), czyści zdarzenia.
- `Persistence/DesignTimeDbContextFactory.cs` — dla `dotnet ef` i bundle (connection string z env `MOJEKPIR_MIGRATIONS_CONNECTION`).
- `Persistence/Migrations/` — migracja `0001_Init`: `outbox_messages`, `inbox_consumed`, tabele Quartz (skrypt SQL z oficjalnego repo Quartz dla wersji pakietu — osadzony zasób, wykonywany `migrationBuilder.Sql`), indeksy (`outbox_messages(processed_at, next_attempt_at)` częściowy `WHERE processed_at IS NULL AND dead_lettered_at IS NULL`); `GRANT` dla `mojekpir_app` przez `ALTER DEFAULT PRIVILEGES` (w migracji — rola owner).
- `Persistence/Migrations/MigrationBuilderExtensions.cs` — helpery `EnableTenantRls(table)` (używane od 02b), `GrantAppDml(table)`, `MakeAppendOnly(table)` (02c).
- `Messaging/Outbox/OutboxMessage.cs`, `OutboxMessageConfiguration.cs`, `OutboxOptions.cs` (interwał, batch, max prób, backoff bazowy/maks.), `OutboxProcessor.cs` (`BackgroundService`: pętla → transakcja → `SELECT … FOR UPDATE SKIP LOCKED LIMIT @batch` (SQL przez `IDbProviderStrategy`) → dla każdej wiadomości deserializacja → wywołanie wszystkich `IEventHandler<TEvent>` każdy we własnym scope i własnej transakcji z wpisem do `inbox_consumed(message_id, consumer)` (PK zapewnia idempotencję) → `processed_at`; błąd: `attempts++`, `next_attempt_at` = backoff wykładniczy z jitterem, `last_error` = typ wyjątku + przycięty komunikat bez danych; po `MaxAttempts` → `dead_lettered_at`), metryki (`outbox.processed`, `outbox.failed`, `outbox.lag_seconds`).
- `Messaging/EventContractRegistry.cs` — mapowanie typ ↔ `"{name}.v{version}"` na podstawie `[EventContract]` (duplikat nazwy → błąd startu), `IEventUpcaster` (rejestr; pierwszy konsument przy pierwszej zmianie kontraktu).
- `Messaging/SystemTextJsonEventSerializer.cs`.
- Application (dopisane w 01c): `Abstractions/Messaging/IEventHandler<TEvent>` (konsument zdarzenia po commit), `Abstractions/Jobs/IRecurringJob.cs` (`Name`, `CronExpression`, `ExecuteAsync`). Port `IBackgroundJobs` (zadania jednorazowe) powstaje dopiero przy pierwszym konsumencie (06b — wysyłka KSeF); e-maile i reakcje na zdarzenia idą przez outbox.
- `Jobs/QuartzSetup.cs` — `AddQuartz` z `UsePersistentStore(UsePostgres, UseClustering, UseSystemTextJsonSerializer)`, `AddQuartzHostedService(WaitForJobsToComplete=true)`; `RecurringJobAdapter : IJob` (rozwiązuje `IRecurringJob` po nazwie, `[DisallowConcurrentExecution]`, retry: ponowienie z backoffem przez `JobExecutionException(refireImmediately=false)` + licznik w `JobDataMap`; po N porażkach wpis do `job_failures` (dead-letter jobów) — tabela w tej samej migracji).
- `Persistence/CursorCodec.cs` — HMAC-SHA256 (klucz z konfiguracji/Data Protection w 02a; w 01c z `Pagination:CursorKey` wymaganego w konfiguracji).
- `Health/DatabaseHealthCheck` (`AspNetCore.HealthChecks.NpgSql` lub własny `SELECT 1`), `OutboxLagHealthCheck` (Degraded gdy najstarsza nieprzetworzona wiadomość > próg).
- `Observability`: `Npgsql.OpenTelemetry` (tracing), instrumentacja EF Core (pakiet OpenTelemetry — sprawdzić status stabilności; jeśli beta — tylko Npgsql).
- `DependencyInjection.cs` — `AddInfrastructure(IServiceCollection, IConfiguration, ModuleCatalog)`.
- Dockerfile: etap `migrator` (`dotnet ef migrations bundle --project src/MojeKpir.Infrastructure -r linux-x64 --self-contained -o /out/efbundle`), obraz runtime-deps, entrypoint `efbundle --connection "$MOJEKPIR_MIGRATIONS_CONNECTION"`; compose: serwis `migrator` (rola owner), `api` zależy od jego zakończenia.

**Pliki testowe:**
- `tests/MojeKpir.Testing/Postgres/PostgresFixture.cs` — Testcontainers (`postgres:17-alpine` — ten sam tag co compose), wykonuje `docker/postgres/init/01-roles.sh`-ekwiwalent (SQL tworzenia ról), migracje jako owner (`MigrateAsync`), udostępnia connection string roli app; `Respawn` (z pominięciem tabel Quartz/`__EFMigrationsHistory`) do resetu między testami.
- `tests/MojeKpir.Testing/Api/ApiFactory.cs` — rozszerzona: podmienia connection stringi na fixture, `FakeTimeProvider`, wyłącza `OutboxProcessor` hostowany i udostępnia `OutboxTestDriver.ProcessAllAsync()` do deterministycznego przetwarzania w testach.
- `tests/MojeKpir.Extensibility.SampleModule/` (class library → Application, Api): **bez własnych tabel** (tabela modułowa i nowy typ dokumentu dochodzą do tego testu w 05a, raport w 12a). Zawartość: `SampleModule : IModule`; `PingSampleQuery` + `PingSampleQueryValidator` + handler zwracający `SampleResource`; `SampleEndpoint : IEndpoint` (`GET /api/v1/sample/ping?text=`); `SampleActionProvider : IActionProvider<SampleResource>` (jedna akcja `sample.echo`).
- `tests/MojeKpir.Architecture.Tests/Extensibility/ExtensibilityTests.cs` — fabryka API z `Modules:Enabled` rozszerzonym o assembly modułu przykładowego: endpoint odpowiada 200, walidacja przez pipeline (pusty `text` → 400), akcja `sample.echo` jest w `_actions`; test „bez modyfikacji” sprawdza, że żaden plik w `src/` nie zawiera ciągu `Sample` (dowód OCP). Konsument zdarzeń z osobnego assembly testowany w `OutboxTests` (zdarzenie testowe z agregatu testowego zdefiniowanego w projekcie testów integracyjnych, z tabelą tworzoną skryptem testu).
- Infrastructure.IntegrationTests: `OutboxTests` (wiadomość zapisana w tej samej transakcji; rollback → brak wiadomości; dwa równoległe procesory → każda wiadomość obsłużona raz; ponowne dostarczenie tej samej wiadomości → konsument wywołany raz dzięki inbox; błąd konsumenta → backoff, po N próbach dead-letter), `QuartzTests` (job cykliczny wykonany, clustering nie dubluje), `MigrationTests` (migracja w górę na pustej bazie i `Down` do zera bez błędów; rola app nie ma `BYPASSRLS` ani prawa `CREATE` w schemie), `ConventionTests` (precyzja decimal, konwersja ID, `DateOnly`, `xmin` jako token współbieżności → `DbUpdateConcurrencyException` mapowany na `Error.Conflict`).

**Pakiety:** `Microsoft.EntityFrameworkCore`, `Microsoft.EntityFrameworkCore.Design` (PrivateAssets), `Npgsql.EntityFrameworkCore.PostgreSQL`, `EFCore.NamingConventions`, `Npgsql.OpenTelemetry`, `Quartz.Extensions.Hosting`, `Quartz.Serialization.SystemTextJson`, `AspNetCore.HealthChecks.NpgSql`, testowe: `Testcontainers.PostgreSql`, `Respawn`.
**Baza i migracje:** `0001_Init` (outbox, inbox, quartz, job_failures, granty). Skrypt idempotentny w `db/scripts/0001_Init.sql`.
**Reguły/niezmienniki:** zdarzenie trafia do outboxa wyłącznie w transakcji zmieniającej agregat; konsument idempotentny (inbox); API nie migruje bazy (brak `Migrate()` w kodzie Api — test architektury: brak wywołań `Database.Migrate*` w Api).
**Bezpieczeństwo/THREAT-MODEL:** rozdział ról DB (owner vs app), `last_error` bez danych wrażliwych, payload zdarzeń minimalny (ID + dane konieczne), outbox jako tabela systemowa bez RLS (ADR-015 w 02b) — wpis Information Disclosure/Tampering.
**Rozszerzalność:** konfiguracje EF i joby rejestrowane przez moduły; kontrakty zdarzeń z wersją (SPEC §9.8); pierwszy test rozszerzalności (§9.9).
**Ryzyka:** strategia wykonania Npgsql z jawnymi transakcjami (retry całej transakcji); skrypt Quartz zgodny z wersją pakietu; czas testów z Testcontainers (jeden kontener na assembly, Respawn między testami).
**DoD:** `docker compose up` → `migrator` kończy się sukcesem, `api` `/health/ready` = 200; wszystkie testy integracyjne zielone w CI; ADR-012 zaakceptowany; OPERATIONS: sekcja „Migracje” (uruchomienie bundle, rollback).


---

### Etap 02a — Tożsamość: konta, logowanie, JWT + refresh rotowany, sesje/urządzenia, reset hasła

**Cel:** bezpieczne uwierzytelnianie zgodne z ASVS L2 (V2/V3) i anty-enumeracją; bez tenancy (ta w 02b).
**Rozmiar:** L. **Zależności:** 01c. **ADR na starcie:** 013 (framework i tokeny), 014 (hasła). **Weryfikacja:** V-22 (parametry hashowania, ASVS), V-23 (HIBP).

**Zakres:**
- **Domain (`Identity/`):** konto użytkownika to model ASP.NET Identity (`AppUser` w Infrastructure, nie agregat domenowy); w Domain tylko `UserId` (strongly-typed) i reguły haseł niezależne od frameworka (`PolitykaHasla`: min. długość z konfiguracji, max ≥ 64, brak reguł kompozycji zgodnie z ASVS). `SesjaUzytkownika` (rodzina refresh tokenów) jako agregat: `SesjaId`, `UserId`, urządzenie (user agent skrócony, nazwa nadana przez użytkownika), IP utworzenia/ostatniego użycia, `UtworzonoO`, `OstatnioUzyto`, `WygasaO` (absolutny limit życia rodziny), `Odwolana`; `RefreshToken` (hash SHA-256, `Wydano`, `Wykorzystano`, `ZastapionyPrzez`) — metoda `Rotuj(hashStary, nowyToken, teraz)` zwraca błąd `ReuseDetected` i unieważnia całą sesję przy ponownym użyciu wykorzystanego tokenu.
- **Application (`Identity/`):** komendy `ZarejestrujKonto`, `PotwierdzEmail`, `PonowWyslaniePotwierdzenia`, `Zaloguj` (zwraca access+refresh lub `MfaRequired` w 02d), `OdswiezToken`, `Wyloguj` (bieżąca sesja), `WylogujWszedzie`, `OdwolajSesje(sesjaId)`, `NazwijSesje`, `ZapomnialemHasla`, `ResetujHaslo`, `ZmienHaslo` (wymaga obecnego hasła; odwołuje inne sesje), `ZmienEmail` (potwierdzenie na nowy adres + powiadomienie na stary); zapytania `PobierzMojeKonto`, `ListaMoichSesji`. Porty: `IEmailSender` (SPEC §6), `IBreachedPasswordChecker`, `ITokenIssuer`, `ICurrentUser` (UserId, SesjaId, `amr`), `IBusinessCalendar` (konwersja instant → `DateOnly` w `Europe/Warsaw`), `IClientInfo` (IP, user agent z HttpContext — implementacja w Api). Szablony e-maili jako rejestr `IEmailTemplate` (potwierdzenie, reset, zmiana e-mail, alarm reuse tokenu).
- **Infrastructure:** ASP.NET Core Identity Core (`AddIdentityCore<AppUser>` + `AddEntityFrameworkStores` z tabelami w `AppDbContext`, nazwy tabel `identity_*`), `PasswordHasherOptions` wg ADR-014, `LockoutOptions` (próg i czas z konfiguracji), tokeny Identity (potwierdzenie/reset — jednorazowe, krótko ważne, `DataProtectorTokenProvider` z ustawionym `TokenLifespan`); `JwtTokenIssuer` (ES256, `kid`, klucze podpisu przechowywane przez ASP.NET Data Protection w bazie — `PersistKeysToDbContext` — z rotacją; po 02c klucze chronione KEK), `SmtpEmailSender` (MailKit; Mailpit lokalnie; TLS wymuszany poza Development), `HibpBreachedPasswordChecker` (k-anonymity: SHA-1 prefiks 5 znaków, `Add-Padding: true`, timeout, fail-open konfigurowalny i logowany), e-maile wysyłane **przez outbox** (zdarzenie → konsument wysyłający), Data Protection keys w tabeli `data_protection_keys`.
- **Api (`/api/v1/auth`, `/api/v1/account`):**
  - `POST /auth/register` (anonim, rate limit), `POST /auth/confirm-email`, `POST /auth/resend-confirmation`, `POST /auth/login`, `POST /auth/refresh`, `POST /auth/logout`, `POST /auth/forgot-password`, `POST /auth/reset-password`.
  - `GET /account` (moje konto), `POST /account/change-password`, `POST /account/change-email`, `POST /account/confirm-email-change`, `GET /account/sessions`, `PATCH /account/sessions/{id}` (nazwa), `DELETE /account/sessions/{id}`, `POST /account/sessions/revoke-all`.
  - JwtBearer: walidacja `iss`, `aud`, `exp`, `nbf`, algorytm na whiteliście, `ClockSkew` mały; po walidacji tokenu middleware sprawdza, czy sesja (`sid`) nie jest odwołana (cache krótkiego TTL) — odwołanie działa natychmiast.
  - Rate limiting (wbudowany): polityki `auth-strict` (per IP + per login/e-mail hash) dla login/register/forgot/reset, `default` per użytkownik.
  - Refresh token przekazywany w body (klienci API/mobile/integracje). Przeglądarka (SPA) korzysta z sesji cookie przez BFF w 02f — model `SesjaUzytkownika` projektować tak, by obsłużył oba kanały (pole `Kanal`: Token/Cookie).
- **Uprawnienia:** endpointy `auth/*` — anonimowe (whitelista w manifeście bezpieczeństwa), `account/*` — zalogowany użytkownik (bez tenantu). Rola instancji **Administrator instancji** (flaga konta, nadawana przy bootstrapie pierwszego konta lub przez CLI/konfigurację) — potrzebna w 02b do endpointów admina (dead-letter, joby).

**Baza i migracje:** `0002_Identity`: `identity_users`, `identity_user_claims` (jeśli używane), `identity_user_tokens`, `sesje_uzytkownikow`, `refresh_tokens` (indeks unikalny po hashu), `data_protection_keys`. Brak `tenant_id` (dane globalne użytkownika). Kolumny e-mail znormalizowane, unikalny indeks.
**Reguły/niezmienniki:** refresh jednorazowy; reuse → odwołanie rodziny + zdarzenie `WykrytoPonowneUzycieTokenu` (e-mail do użytkownika, wpis audytu po 02c); absolutny limit życia sesji; zmiana/reset hasła odwołuje wszystkie sesje; logowanie tylko z potwierdzonym e-mailem; odpowiedzi rejestracji/forgot/resend **identyczne** niezależnie od istnienia konta (anty-enumeracja), z wyrównaniem czasu (hash „atrapy” przy nieistniejącym koncie); blokada po N nieudanych próbach (konfiguracja) bez ujawniania, czy konto jest zablokowane, przed poprawnym hasłem.
**Bezpieczeństwo/THREAT-MODEL:** Spoofing (credential stuffing → rate limit, lockout, HIBP), Repudiation (log zdarzeń uwierzytelnienia), Information Disclosure (enumeracja), Elevation (algorytm `none`, podmiana `kid`), Tampering (refresh reuse). Brak haseł/tokenów w logach (test w 02c, tu: destrukturyzacja wyłączona dla typów komend auth).
**Rozszerzalność:** `IEmailTemplate` jako rejestr; `IEmailSender` port (adaptery chmurowe w 15a).
**Testy:**
- Domain: rotacja refresh, reuse → odwołanie, wygaśnięcie absolutne (FsCheck dla sekwencji rotacji).
- Api.IntegrationTests (Mailpit nie jest potrzebny — `IEmailSender` testowy zbierający wiadomości): pełny przepływ rejestracja → potwierdzenie → logowanie → refresh → reuse starego refresh (401 + odwołanie sesji) → wylogowanie; reset hasła odwołuje sesje; lockout; identyczne odpowiedzi dla istniejącego/nieistniejącego e-maila (status, body, nagłówki); token z `alg=none`/innym kluczem/wygasły → 401; odwołana sesja → 401 przed wygaśnięciem access tokenu; rate limit → 429.
- Security.Tests: manifest — wszystkie endpointy `auth/*` na liście anonimowych z uzasadnieniem, `account/*` wymagają uwierzytelnienia.
**Ryzyka/pytania:** czas życia access/refresh (konfiguracja; wartości domyślne do ADR-013); bootstrap pierwszego administratora (rekomendacja: pierwsze potwierdzone konto zostaje administratorem instancji tylko gdy `Instance:BootstrapAdminEmail` wskazuje ten e-mail); HIBP offline (fail-open vs fail-closed — rekomendacja fail-open z ostrzeżeniem w logu).
**DoD:** jak 3.5 + THREAT-MODEL sekcja „Uwierzytelnianie”; OPERATIONS: rotacja kluczy podpisu JWT.

---

### Etap 02b — Multi-tenancy, członkostwa, role i uprawnienia, RLS, idempotencja, harness izolacji

**Cel:** trzy warstwy izolacji tenantów (SPEC §5) + autoryzacja oparta na uprawnieniach + idempotencja; mechanizm testów izolacji obowiązkowy dla wszystkich przyszłych endpointów.
**Rozmiar:** L. **Zależności:** 02a. **ADR na starcie:** 015, 016, 017.

**Zakres:**
- **Domain (`Tenancy/`):** agregat `Tenant` (`TenantId`, nazwa robocza, status Aktywny/Zawieszony/DoUsuniecia, `UtworzonoPrzez`) — tenant = firma; profil firmy dochodzi w 03b przez reakcję na zdarzenie `TenantUtworzony`. Agregat `Czlonkostwo` (`TenantId`, `UserId`, role (lista `RolaId`), status Aktywne/Zawieszone), niezmiennik: tenant ma zawsze ≥ 1 aktywnego Ownera (nie można usunąć/zdegradować ostatniego). Agregat `Zaproszenie` (e-mail, rola, hash tokenu, `WygasaO`, status; akceptacja tylko przez zalogowanego użytkownika z potwierdzonym tym samym e-mailem; jednorazowe). Agregat `Rola` (`TenantId`, `RolaId`, nazwa (unikalna w tenancie), opis, rodzaj `Systemowa(kodSzablonu)`/`Wlasna`, zbiór kodów uprawnień; rola własna nie może zawierać uprawnień, których tworzący/zmieniający nie ma; rola systemowa nieusuwalna i niezmienialna przez użytkownika; rola przypisana do członka nie może zostać usunięta — najpierw odebranie). Role systemowe (`Owner`, `Accountant`, `Viewer`, `Auditor`) jako **szablony** w kodzie (`IRoleTemplate`) z mapowaniem na uprawnienia wyliczanym z katalogu (konwencja: Viewer = `*.odczyt`, Auditor = `*.odczyt` + uprawnienia oznaczone `[DlaAudytora]`, Accountant = wszystko poza oznaczonymi `[TylkoWlasciciel]`, Owner = cały katalog), **seedowane** jako role tenanta przy `UtworzFirme` i synchronizowane z katalogiem przy starcie (nowe uprawnienia modułów trafiają do ról systemowych zgodnie z konwencją, do ról własnych — nigdy automatycznie).
- **Katalog uprawnień (decyzja Q-05):** uprawnienie = zasób + akcja (`{zasob}.{akcja}`, np. `faktury.zatwierdz`, `kontrahenci.edytuj`); `PermissionDefinition(Kod, Zasob, Akcja, Opis, Znaczniki)`; każdy moduł rejestruje swoje definicje przez `IModule` (rejestracja `IPermissionProvider` modułu w `IModule.Register…`); `PermissionCatalog` budowany przy starcie, walidowany (unikalność kodów, format, zasób należy do modułu, który go deklaruje — błąd startu przy konflikcie). Konwencja nazw akcji ustalona w ADR-016.
- **Application:**
  - `ITenantContext` (`TenantId`, `IsSet`) — z claimu `tid`; `TenantContextBehavior` (`[PipelineOrder(400)]`): żądania oznaczone `ITenantScoped` (domyślnie wszystkie komendy/zapytania modułów biznesowych — test architektury) wymagają ustawionego tenanta i **aktywnego członkostwa** (sprawdzenie w bazie z cache HybridCache, TTL krótki, unieważnianie zdarzeniami `CzlonkostwoZmienione`).
  - `AuthorizationBehavior` (`[PipelineOrder(200)]`): atrybut `[RequiresPermission("x.y")]` na komendzie/zapytaniu **obowiązkowy** dla `ITenantScoped` (test architektury), brak uprawnienia → `Error.Forbidden`; `ICurrentPermissions` (uprawnienia członkostwa w bieżącym tenancie; dla kluczy API — przecięcie z zakresem klucza w 02d).
  - `IdempotencyBehavior` (`[PipelineOrder(500)]`) dla komend `IIdempotentCommand` (klucz przekazany z nagłówka przez endpoint). Rekord „w toku” zapisywany przed handlerem w osobnej krótkiej transakcji, wynik (status + body) zapisywany po commit (ADR-017): ten sam klucz w toku → `409`, inny hash żądania → `422`, zakończony → zwrot zapisanej odpowiedzi.
  - `IPermissionProvider` (per moduł) + `PermissionCatalog`; `IgnoreTenantFilterScope` (`using var _ = tenantFilter.Ignore("powód")`) — tylko w jobach systemowych, każde użycie audytowane (log + od 02c audyt), test architektury: użycie tylko w przestrzeniach `*.Jobs`/`*.System`.
  - Komendy: `UtworzFirme` (tworzy `Tenant` + członkostwo Owner dla twórcy; limit liczby firm na konto z konfiguracji), `PrzelaczFirme` (wydaje nowy access token z `tid` — sprawdza członkostwo), `ZaprosCzlonka`, `AnulujZaproszenie`, `AkceptujZaproszenie`, `OdrzucZaproszenie`, `ZmienRoleCzlonka`, `ZawiesCzlonka`, `UsunCzlonka`, `OpuscFirme`, `UtworzRole` (pusta lub jako kopia roli systemowej/własnej), `ZmienRole` (nazwa/opis, If-Match), `UsunRole`, `PrzypiszUprawnieniaRoli` (zbiór kodów — zamiana całości, If-Match), `DodajUprawnienieRoli`, `OdbierzUprawnienieRoli`, `PrzypiszRoleCzlonkowi`, `OdbierzRoleCzlonkowi`; zapytania `MojeFirmy`, `ListaCzlonkow`, `ListaZaproszen`, `MojeZaproszenia`, `KatalogUprawnien` (pogrupowany po module i zasobie), `ListaRol`, `PobierzRole` (z uprawnieniami i liczbą członków), `MojeUprawnienia` (efektywne w bieżącym tenancie — dla UI). Zdarzenia `RolaZmieniona`, `CzlonkostwoZmienione` unieważniają cache uprawnień.
  - Admin instancji: `ListaDeadLetterOutbox`, `PonowWiadomosc`, `ListaNieudanychJobow`, `PonowJob` (bez tenanta, wymagają flagi administratora instancji; dane wiadomości bez payloadu, tylko metadane).
- **Infrastructure:** global query filter dla wszystkich encji `ITenantOwned` (konwencja w `ConfigureConventions`/`OnModelCreating` — nowe encje dostają filtr automatycznie); `TenantSaveChangesInterceptor` (dla `Added` ustawia `TenantId` z kontekstu, gdy pusty; dla `Added/Modified/Deleted` z innym `TenantId` niż kontekst → wyjątek `CrossTenantWriteException` + log bezpieczeństwa); `TenantConnectionInterceptor` (`DbConnectionInterceptor.ConnectionOpenedAsync` → `SELECT set_config('app.current_tenant', @tid, false)`; przy braku tenanta ustawia pusty string); polityki RLS dla każdej tabeli z `tenant_id` przez helper `EnableTenantRls` (`ENABLE` + `FORCE ROW LEVEL SECURITY`, polityka `USING` i `WITH CHECK`); `HybridCache` dla członkostw; `IdempotencyStore` (tabela).
- **Api:**
  - `POST /api/v1/firmy` (utworzenie firmy — zalogowany), `GET /api/v1/me/firmy` (moje firmy i role), `POST /api/v1/auth/switch-tenant` (body: `tenantId` — **jedyne** miejsce, gdzie tenant przychodzi w body: to wybór kontekstu, weryfikowany członkostwem, wynik = nowy token).
  - `GET /api/v1/czlonkowie`, `PATCH /api/v1/czlonkowie/{userId}/role`, `POST /api/v1/czlonkowie/{userId}/zawies`, `POST /api/v1/czlonkowie/{userId}/przywroc`, `DELETE /api/v1/czlonkowie/{userId}`, `POST /api/v1/czlonkowie/opusc`.
  - `GET /api/v1/zaproszenia`, `POST /api/v1/zaproszenia` (Idempotency-Key), `DELETE /api/v1/zaproszenia/{id}`, `GET /api/v1/me/zaproszenia`, `POST /api/v1/me/zaproszenia/{token}/akceptuj`, `POST /api/v1/me/zaproszenia/{token}/odrzuc`.
  - `GET /api/v1/uprawnienia` (katalog), `GET /api/v1/me/uprawnienia`, `GET /api/v1/role`, `GET /api/v1/role/{id}`, `POST /api/v1/role` (Idempotency-Key; opcjonalnie `kopiaZ`), `PUT /api/v1/role/{id}` (If-Match), `DELETE /api/v1/role/{id}`, `PUT /api/v1/role/{id}/uprawnienia` (If-Match), `POST /api/v1/role/{id}/uprawnienia/{kod}`, `DELETE /api/v1/role/{id}/uprawnienia/{kod}`, `POST /api/v1/czlonkowie/{userId}/role/{rolaId}`, `DELETE /api/v1/czlonkowie/{userId}/role/{rolaId}`.
  - `GET /api/v1/admin/outbox/dead-letter`, `POST /api/v1/admin/outbox/{id}/ponow`, `GET /api/v1/admin/jobs/nieudane`, `POST /api/v1/admin/jobs/{id}/ponow`.
  - Polityki endpointów generowane z atrybutu (`RequirePermission("x.y")` jako metadata endpointu) — podwójna kontrola (endpoint + behavior). Rate limiting per tenant (partycja `tid`). Filtr feature flag per tenant (`ITenantFeatureFilter` — konfiguracja `FeatureManagement` + nadpisania per tenant w tabeli `tenant_feature_overrides`).
- **Uprawnienia (nowe):** `czlonkowie.odczyt`, `czlonkowie.zapros` [TylkoWlasciciel], `czlonkowie.zarzadzaj` [TylkoWlasciciel], `czlonkowie.przypisz-role` [TylkoWlasciciel], `role.odczyt`, `role.utworz` [TylkoWlasciciel], `role.edytuj` [TylkoWlasciciel], `role.usun` [TylkoWlasciciel], `firma.utworz` (globalne, każdy zalogowany). Nazwy ostatecznie wg konwencji ADR-016.

**Baza i migracje:** `0003_Tenancy`: `tenants` (tabela systemowa bez RLS — rejestr; odczyt przez członkostwo), `czlonkostwa` (RLS po `tenant_id`; dodatkowo indeks po `user_id` — zapytanie „moje firmy” wykonywane w trybie systemowym z filtrem `user_id = bieżący` w zaufanym kodzie Infrastructure), `zaproszenia` (RLS), `role` (RLS; rola systemowa z `kod_szablonu`), `role_uprawnienia` (RLS; `rola_id`, `kod_uprawnienia`), `czlonkostwa_role` (RLS), `idempotency_records` (RLS), `tenant_feature_overrides` (RLS). Test migracji: każda tabela z kolumną `tenant_id` ma włączone i wymuszone RLS oraz politykę (zapytanie do `pg_class`/`pg_policies`) — test działa dla **wszystkich przyszłych migracji**.
**Reguły/niezmienniki:** tenant tylko z tokenu; obcy zasób → 404 (handler zwraca `NotFound`, bo filtr i RLS go nie widzą); ostatni Owner nie może odejść/zostać zdegradowany; zaproszenie jednorazowe, wygasa, związane z e-mailem; rola własna ⊆ uprawnienia tworzącego/zmieniającego; role systemowe nieusuwalne i niezmienialne; nie można odebrać sobie ostatniej roli dającej `role.edytuj`, jeśli jest się jedynym Ownerem; kod uprawnienia spoza katalogu → 400; zmiana uprawnień działa natychmiast (cache unieważniany zdarzeniem, max opóźnienie = TTL cache, udokumentowane).
**Bezpieczeństwo/THREAT-MODEL:** Elevation (IDOR/BOLA — trzy warstwy), Information Disclosure (wnioskowanie istnienia — 404, liczniki), Tampering (zapis do obcego tenanta — interceptor + RLS `WITH CHECK`), Spoofing (przełączenie na firmę bez członkostwa), DoS (rate limit per tenant). Pula połączeń: `set_config` przy każdym otwarciu + test, że po zwrocie połączenia do puli i otwarciu w innym kontekście wartość jest właściwa.
**Rozszerzalność:** `IPermissionProvider` per moduł rejestrowany przez `IModule` (nowy moduł = nowe uprawnienia w katalogu bez edycji 02b; test rozszerzalności z 01c dokłada uprawnienie z osobnego assembly i sprawdza, że trafia do katalogu i ról systemowych wg konwencji, a nie do ról własnych); konwencja global filtrów i RLS dla nowych encji/tabel bez edycji istniejącego kodu; feature flags per tenant (SPEC §9.7).
**Testy:**
- Domain: niezmiennik ostatniego Ownera, zaproszenia (wygaśnięcie, e-mail, jednorazowość), rola własna ⊆ uprawnienia, rola systemowa niezmienialna/nieusuwalna, usunięcie roli przypisanej → błąd, uprawnienia efektywne = suma ról (FsCheck).
- Application: `PermissionCatalog` (rejestracja z modułów, konflikt kodów/zły format → błąd startu), szablony ról (Viewer zawiera tylko `*.odczyt`, Accountant bez `[TylkoWlasciciel]`, Owner = cały katalog), synchronizacja ról systemowych po dodaniu uprawnienia, rola własna nie dostaje nowych uprawnień automatycznie, snapshot katalogu (`docs/PERMISSIONS.md`).
- Infrastructure.IntegrationTests: **RLS bez EF** — surowe zapytanie SQL jako rola app z `app.current_tenant = A` nie widzi wierszy B i nie może wstawić wiersza z `tenant_id = B`; zapytanie bez ustawionego tenanta zwraca 0 wierszy; interceptor blokuje zapis obcego tenanta; pula połączeń nie przenosi kontekstu; `IgnoreTenantFilter` działa tylko na filtr EF (RLS nadal obowiązuje — joby iterują po tenantach).
- Security.Tests (**harness**): `EndpointSecurityManifestTests` (każdy endpoint ma `RequirePermission` lub jest na liście anonimowych/„tylko zalogowany”/„admin instancji” z uzasadnieniem); `TenantIsolationTests` — dla każdego `ITenantIsolationScenario` (klasa per zasób: `SeedAsync(tenantB)`, lista żądań do wykonania jako użytkownik tenanta A) asercje: 404 dla GET/PUT/PATCH/DELETE/akcji, listy bez rekordów B, brak różnic w odpowiedziach dla nieistniejącego ID i ID obcego tenanta; test kompletności — każdy endpoint z parametrem `{id}` ma scenariusz. Scenariusze dla członków, zaproszeń, ról.
- Api.IntegrationTests: authz (401/403/404) dla każdego endpointu; przełączanie firmy; idempotencja (powtórzenie → ta sama odpowiedź, inny body → 422, równoległe → 409); CRUD ról end-to-end: utworzenie roli własnej z podzbiorem uprawnień → przypisanie członkowi → członek ma dostęp tylko do tych akcji (403 dla pozostałych) → odebranie uprawnienia działa natychmiast (po unieważnieniu cache); próba nadania uprawnienia, którego zmieniający nie ma → 403/400; scenariusze izolacji dla ról i przypisań (rola obcego tenanta → 404).
**Ryzyka/pytania:** wydajność sprawdzania członkostwa i uprawnień per żądanie (cache); `set_config` a strategia retry Npgsql (ponowne połączenie musi znów ustawić kontekst — interceptor to zapewnia); liczba uprawnień rośnie z modułami (UI F1b grupuje katalog po module/zasobie). Role własne w v1 — rozstrzygnięte przez właściciela 2026-11-26 (Q-05).
**DoD:** jak 3.5; ADR-015/016 (model uprawnień zasób + akcja, szablony ról, role własne, rejestracja katalogu przez `IModule`, konwencja nazw akcji)/017; `docs/PERMISSIONS.md` generowany testem snapshotu; THREAT-MODEL „Izolacja tenantów” i „Eskalacja uprawnień przez role własne”.

---

### Etap 02c — Szyfrowanie kopertowe (KEK/DEK) i audit log z łańcuchem hashy, maskowanie logów

**Cel:** infrastruktura ochrony danych w spoczynku i niezaprzeczalności, z której korzystają wszystkie kolejne etapy.
**Rozmiar:** M. **Zależności:** 02b. **ADR na starcie:** 018, 019.

**Zakres:**
- **Application:** porty `IKeyProvider` (KEK: `WrapKey/UnwrapKey`, wersja klucza), `ISecretStore` (sekrety instancji), `IFieldEncryptor` (`Encrypt(plaintext, EncryptionContext)`/`Decrypt`), `IBlindIndexer` (`Compute(value, purpose)`), `IAuditLog` (zapis wpisu), atrybut `[Audytowane]` / interfejs `IAuditableCommand` (domyślnie wszystkie komendy zmieniające stan — test architektury: każda komenda `ITenantScoped` jest audytowana albo oznaczona `[NieAudytowane("powód")]`), `AuditBehavior` (`[PipelineOrder(800)]`, wewnątrz transakcji): zapisuje akcję (nazwa komendy), zasób (typ+ID z wyniku), wynik (sukces/kod błędu — porażki biznesowe też, bez danych), przed/po z `IAuditChangeCollector` (zasilany przez interceptor EF — różnice właściwości zmienionych encji, z maskowaniem pól `[Wrazliwe]`).
- **Domain:** atrybut `[Wrazliwe]` (BCL) dla pól wrażliwych (rachunki, tokeny, PESEL jeśli kiedykolwiek wystąpi).
- **Infrastructure:**
  - `LocalKeyProvider` — KEK generowany przy pierwszym starcie, przechowywany w pliku na wolumenie (`Keys:Local:Path`), chroniony ASP.NET Data Protection (klucze DP w bazie, ich ochrona: certyfikat/plik — konfiguracja w OPERATIONS); wersjonowany.
  - `EnvelopeEncryptionService` — DEK per tenant i DEK systemowy w `encryption_keys` (`tenant_id` NULL dla systemowego, `wersja`, `zaszyfrowany_dek`, `kek_wersja`, `status` Aktywny/Wycofywany); AES-256-GCM (`System.Security.Cryptography.AesGcm`), losowy nonce 96-bit, AAD z kontekstu; format zapisu z wersją DEK; cache odszyfrowanych DEK w pamięci (krótki TTL, `CryptographicOperations.ZeroMemory` przy usuwaniu).
  - Szyfrowanie **jawne** (nie przez `ValueConverter` EF, bo konwerter nie zna tenanta ani ID rekordu potrzebnych w AAD): typ `ZaszyfrowanaWartosc` (kolumna `text` w formacie z ADR-018) ustawiany w handlerach przez `IFieldEncryptor`; odczyt jawny przez ten sam port.
  - `HmacBlindIndexer` — klucz indeksu wyprowadzony z DEK tenanta (HKDF, `purpose`).
  - Rotacja: komenda admina `RotujDekTenanta` + job `ReszyfrowanieJob` (iteruje rekordy z `IReencryptable` zarejestrowanymi przez moduły — rejestr, pierwszy konsument: sekrety TOTP w 02d).
  - `AuditLogWriter` — `audit_entries` (`id`, `tenant_id` NULL dla zdarzeń instancji, `seq` per tenant, `occurred_at`, `actor_type` (user/apikey/system), `actor_id`, `ip`, `user_agent` (skrócony), `action`, `resource_type`, `resource_id`, `outcome`, `before jsonb`, `after jsonb`, `correlation_id`, `prev_hash`, `hash`); głowa łańcucha `audit_chain_heads(tenant_id PK, seq, hash)` blokowana `FOR UPDATE` w transakcji; kanoniczny JSON (posortowane klucze, bez białych znaków) do hashowania.
  - Uprawnienia DB: `REVOKE UPDATE, DELETE, TRUNCATE ON audit_entries FROM mojekpir_app` + trigger `BEFORE UPDATE OR DELETE` rzucający wyjątek (helper `MakeAppendOnly`). RLS po `tenant_id` (wpisy instancji — `tenant_id IS NULL` — widoczne tylko dla admina instancji przez ścieżkę systemową).
  - Zdarzenia uwierzytelniania z 02a/02b (logowanie, nieudane logowanie, reuse, zmiana hasła, przełączenie firmy, zmiany członkostw, `IgnoreTenantFilter`) → audyt (członkostwa i firmy w łańcuchu tenanta; zdarzenia konta — w łańcuchu instancji).
  - **Maskowanie logów:** Serilog `IDestructuringPolicy` maskujący właściwości `[Wrazliwe]` i nazwy z listy (`password`, `token`, `secret`, `iban`, `rachunek`, `authorization`), filtr nagłówków `Authorization`/`Cookie` w logach HTTP; OTel: brak treści żądań w atrybutach spanów.
- **Api:** `GET /api/v1/audyt` (filtry: zakres dat, aktor, akcja, typ zasobu, ID zasobu; kursor), `GET /api/v1/audyt/{id}`, `POST /api/v1/audyt/weryfikacja` (weryfikacja łańcucha tenanta w zakresie `seq`; wynik: OK / pierwszy uszkodzony wpis), `GET /api/v1/admin/audyt` (instancja), `POST /api/v1/admin/klucze/rotacja-dek` (admin instancji, step-up po 02d).
- **Uprawnienia:** `audyt.przegladaj` [DlaAudytora], `audyt.weryfikuj` [DlaAudytora].

**Baza i migracje:** `0004_EncryptionAudit`: `encryption_keys`, `audit_entries` (append-only, indeksy `(tenant_id, seq)` unikalny, `(tenant_id, occurred_at)`, `(tenant_id, resource_type, resource_id)`), `audit_chain_heads`. Migracja nieodwracalna dla danych audytu (Down usuwa tabele tylko w środowisku deweloperskim — udokumentowane).
**Reguły/niezmienniki:** wpis audytu w tej samej transakcji co zmiana (brak zmiany bez audytu i odwrotnie); łańcuch ciągły (`seq` bez luk, `prev_hash` = hash poprzedniego); dane wrażliwe nigdy jawnie w audycie (maskowane/hash).
**Bezpieczeństwo/THREAT-MODEL:** Repudiation (audyt), Tampering (append-only + łańcuch + trigger), Information Disclosure (szyfrowanie pól, maskowanie logów), utrata KEK = utrata danych → procedura backupu KEK w OPERATIONS.
**Rozszerzalność:** `IKeyProvider` (adapter Key Vault w 15a), `IReencryptable` rejestr, nowy audytowany typ = automatycznie przez behavior.
**Testy:** jednostkowe szyfrowania (round-trip, inny AAD/tenant → błąd deszyfrowania, modyfikacja ciphertextu → błąd, rotacja: stary rekord czytelny po rotacji, re-szyfrowanie); integracyjne audytu (UPDATE/DELETE jako app → błąd; manipulacja wpisem jako owner → weryfikacja wykrywa; równoległe komendy jednego tenanta → ciągłe `seq`; porażka komendy → brak zmian i wpis porażki); **test logów** (sink testowy: logowanie i rejestracja z hasłem/tokenem → brak tych wartości w żadnym evencie; `Iban` maskowany); authz/izolacja dla endpointów audytu (scenariusz izolacji).
**Ryzyka/pytania:** wydajność blokady głowy łańcucha (serializacja zapisów per tenant — akceptowalne dla JDG; 14b mierzy); przechowywanie KEK lokalnie (plik na wolumenie — backup!).
**DoD:** jak 3.5; ADR-018/019; OPERATIONS: backup i rotacja KEK/DEK, weryfikacja łańcucha audytu; THREAT-MODEL zaktualizowany.

---

### Etap 02d — MFA TOTP, kody odzyskiwania, step-up, klucze API

**Cel:** domknięcie SPEC 8.1 (MFA, klucze API) i polityk §7.
**Rozmiar:** M. **Zależności:** 02c. **ADR na starcie:** 020.

**Zakres:**
- **Application/Domain:** `KonfiguracjaMfa` (sekret TOTP zaszyfrowany DEK systemowym, potwierdzona/niepotwierdzona, ostatni użyty krok czasowy — ochrona przed ponownym użyciem kodu), `KodyOdzyskiwania` (N kodów, hash, jednorazowe). Komendy: `RozpocznijKonfiguracjeMfa` (zwraca URI `otpauth://` — QR generuje klient), `PotwierdzMfa` (kod), `WylaczMfa` (step-up; niedozwolone, gdy użytkownik ma rolę Owner/Accountant w jakimkolwiek tenancie), `WygenerujKodyOdzyskiwania` (step-up), `ZalogujDrugiCzynnik` (token pośredni `mfa_pending` z `Zaloguj` + kod TOTP lub kod odzyskiwania → pełne tokeny z `amr=["pwd","mfa"]`), `StepUp` (ponowne potwierdzenie kodem → nowy access token z aktualnym `auth_time`).
  - Polityka: użytkownik z rolą Owner/Accountant bez MFA dostaje token z `scope=mfa_setup` (dostęp tylko do endpointów konfiguracji MFA i wylogowania) — egzekwowane w `TenantContextBehavior`/middleware; atrybut `[RequiresStepUp]` dla operacji krytycznych (lista: rotacja DEK, odblokowanie okresu (07b), restore (13b), RODO-usunięcie (13b), zarządzanie kluczami API, eksport backupu, zmiana poświadczeń KSeF (06b), wyłączenie MFA).
  - Klucze API: agregat `KluczApi` (`TenantId`, nazwa, prefiks (8 znaków, jawny), hash SHA-256 sekretu, uprawnienia ⊆ uprawnienia twórcy w chwili utworzenia, `WygasaO` obowiązkowe (max z konfiguracji), `OstatnioUzyto`, `Odwolany`, `UtworzonyPrzez`); sekret pokazywany raz. Komendy `UtworzKluczApi`, `OdwolajKluczApi`; zapytania `ListaKluczyApi`.
- **Infrastructure:** Otp.NET (TOTP RFC 6238, okno tolerancji ±1 krok, ochrona przed powtórzeniem kodu z tego samego kroku); schemat uwierzytelniania `ApiKey` (nagłówek `Authorization: ApiKey mkp_...` lub `X-Api-Key`) — wyszukiwanie po prefiksie, porównanie hashy w czasie stałym (`CryptographicOperations.FixedTimeEquals`), `tid` z klucza, uprawnienia = zakres klucza ∩ bieżące uprawnienia twórcy (odebranie roli twórcy ogranicza klucz); `IReencryptable` dla sekretów TOTP.
- **Api:** `POST /api/v1/auth/login/mfa`, `POST /api/v1/auth/step-up`, `GET /api/v1/account/mfa`, `POST /api/v1/account/mfa/setup`, `POST /api/v1/account/mfa/confirm`, `DELETE /api/v1/account/mfa`, `POST /api/v1/account/mfa/recovery-codes`; `GET /api/v1/klucze-api`, `POST /api/v1/klucze-api` (Idempotency-Key), `DELETE /api/v1/klucze-api/{id}`. Rate limit na weryfikację kodów (per użytkownik + IP), blokada po N błędnych kodach.
- **Uprawnienia:** `klucze-api.odczyt` [TylkoWlasciciel], `klucze-api.zarzadzaj` [TylkoWlasciciel]. Klucz API **nie może** wywołać: zarządzania kluczami, członkami, rolami, MFA, step-up, restore, RODO-usunięcia (test).

**Baza i migracje:** `0005_MfaApiKeys`: `mfa_konfiguracje` (globalne per user), `mfa_kody_odzyskiwania`, `klucze_api` (RLS; indeks unikalny po prefiksie).
**Reguły/niezmienniki:** kod TOTP nie może być użyty dwukrotnie; kody odzyskiwania jednorazowe; klucz API zawsze wygasa; zakres klucza nie przekracza uprawnień twórcy (przy tworzeniu i przy użyciu).
**Bezpieczeństwo/THREAT-MODEL:** Spoofing (brute force kodów — rate limit, lockout), Elevation (klucz API eskalujący — przecięcie uprawnień, czarna lista operacji), Information Disclosure (sekret klucza tylko raz, hash w bazie).
**Rozszerzalność:** `[RequiresStepUp]` jako metadata używana przez przyszłe moduły.
**Testy:** domenowe (powtórzenie kodu, kody odzyskiwania); integracyjne pełny przepływ logowania z MFA (FakeTimeProvider dla kroków TOTP), wymuszenie MFA dla Owner (token `mfa_setup` nie ma dostępu do endpointów firmowych → 403 z `code=mfa_wymagane`), step-up wymagany i wygasający, klucz API: działa w zakresie, wygasły/odwołany → 401, eskalacja → 403, obcy tenant → 404; scenariusze izolacji dla kluczy API.
**DoD:** jak 3.5; ADR-020; THREAT-MODEL „MFA i klucze API”; BACKLOG: WebAuthn/passkeys.

---

### Etap 02e — Szablon slice'a (`dotnet new`) i domknięcie harnessu bezpieczeństwa

**Cel:** obniżyć koszt i ryzyko każdego kolejnego slice'a (dla słabszego modelu): generowany boilerplate z kompletem testów authz/izolacji/walidacji.
**Rozmiar:** S. **Zależności:** 02d.

**Zakres:**
- `tools/templates/mojekpir-slice/` — szablon `dotnet new` (`.template.config/template.json`) z parametrami: moduł, nazwa akcji, rodzaj (command/query), uprawnienie, metoda HTTP, ścieżka, czy idempotentna, czy wymaga `If-Match`. Generuje: komendę/zapytanie z `[RequiresPermission]`, walidator, handler (`internal sealed`), endpoint `IEndpoint`, testy: jednostkowy handlera, integracyjny endpointu (401/403/404/400/happy), scenariusz `ITenantIsolationScenario`.
- `tools/templates/mojekpir-module/` — szablon modułu (foldery w 4 projektach, `IModule` per warstwa, `IPermissionProvider`, plik reguł zależności modułu dla testów architektury).
- `scripts/new-slice.sh` / `scripts/new-slice.ps1` — instalacja i wywołanie szablonu.
- Dokumentacja w `docs/ARCHITECTURE.md` („Jak dodać slice/moduł”) i wzmianka w `CLAUDE.md` (sekcja Komendy — tylko 1 linia; zgoda właściciela udzielona 2026-11-26, Q-15).
- Test w CI: wygenerowanie przykładowego slice'a do katalogu tymczasowego w module testowym, build i uruchomienie wygenerowanych testów (zapobiega „gniciu” szablonu).
**Baza:** brak. **Bezpieczeństwo:** szablon domyślnie generuje uprawnienie i testy izolacji (secure by default).
**Rozszerzalność:** narzędzie dla SPEC §9 („nowy plik zamiast edycji”).
**DoD:** szablon działa na czystym repo; test CI zielony.

---

### Etap 02f — BFF dla przeglądarki (sesja cookie, CSRF), hosting SPA, nawigacja i kontekst UI

**Cel:** backendowa podstawa frontendu (sekcja 8): przeglądarka bez tokenów w JS, SPA z tego samego origin, kontrakt nawigacji/kontekstu dla backend-driven UI.
**Rozmiar:** M. **Zależności:** 02e. **ADR na starcie:** 042 (BFF), 044 (kontrakt backend-driven UI).

**Zakres:**
- **Application:** komendy BFF korzystające z istniejących przypadków użycia 02a/02b/02d (`Zaloguj`, `ZalogujDrugiCzynnik`, `StepUp`, `PrzelaczFirme`, `Wyloguj`) z kanałem `Cookie`: sesja przechowuje bieżący `tid`, `amr`, `auth_time` po stronie serwera (tabela `sesje_uzytkownikow` rozszerzona); limity bezczynności i absolutny (konfiguracja). `INavigationProvider` (per moduł: pozycje menu z kodem, etykietą, ścieżką SPA, ikoną, wymaganym uprawnieniem, kolejnością, grupą) + `NavigationCatalog`; zapytanie `KontekstUzytkownika` (użytkownik, aktywna firma, lista firm, wymagania MFA, menu przefiltrowane uprawnieniami, flagi funkcji tenanta, wersja kontraktu metadanych).
- **Infrastructure/Api:** schemat uwierzytelniania `Session` (cookie `__Host-mkp_session`, `HttpOnly; Secure; SameSite=Strict; Path=/`, wartość = losowy uchwyt, w bazie hash) obok `Bearer` i `ApiKey` (polityka wyboru schematu: nagłówek `Authorization` → Bearer/ApiKey, inaczej cookie); ochrona CSRF dla żądań cookie (antiforgery: token w odpowiedzi `/bff/csrf` i nagłówek `X-CSRF` wymagany dla POST/PUT/PATCH/DELETE; dla Bearer/ApiKey nie dotyczy); rotacja uchwytu sesji po logowaniu, MFA, step-up i przełączeniu firmy (session fixation); hosting SPA: `MapStaticAssets()` + fallback `index.html` dla ścieżek nie-`/api`, `/bff`, `/health`; serwowanie `index.html` z CSP z **nonce** per odpowiedź (`ngCspNonce`) — `default-src 'self'; script-src 'self' 'nonce-…'; style-src 'self' 'nonce-…'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'self'; require-trusted-types-for 'script'` (wartości do potwierdzenia testem z Angular w F0/F13); `Cache-Control` dla assetów z hashem (długi) i `index.html` (no-store); Dockerfile: etap `node` budujący `web/` (od F0 — do tego czasu katalog pusty i krok warunkowy).
- **Api:** `GET /bff/csrf`, `POST /bff/login`, `POST /bff/login/mfa`, `POST /bff/step-up`, `POST /bff/switch-tenant`, `POST /bff/logout`, `GET /api/v1/me/kontekst`, `GET /api/v1/me/nawigacja`.
- **Uprawnienia:** `/bff/*` — anonimowe (login) lub zalogowany; `me/*` — zalogowany.

**Baza i migracje:** `0006a_BffSesje` (kolumny kanału, `tid`, `auth_time`, hash uchwytu cookie w `sesje_uzytkownikow`). Numeracja migracji kolejnych etapów przesuwa się — nazwy migracji są opisowe, numer porządkowy nadaje sesja implementacyjna.
**Reguły/niezmienniki:** żaden endpoint nie zwraca tokenów do przeglądarki w kanale cookie; zmiana stanu przez cookie bez ważnego `X-CSRF` → 403; sesja cookie podlega tym samym regułom odwołania i MFA co tokeny.
**Bezpieczeństwo/THREAT-MODEL:** CSRF, XSS (CSP z nonce, Trusted Types), session fixation, clickjacking (`frame-ancestors 'none'`), cache poisoning `index.html`. Nowa sekcja THREAT-MODEL „Przeglądarka/BFF”.
**Rozszerzalność:** `INavigationProvider` per moduł (nowy moduł dokłada pozycję menu bez edycji SPA).
**Testy:** Api.IntegrationTests: logowanie cookie (atrybuty cookie), brak tokenów w odpowiedziach, CSRF (brak/zły nagłówek → 403; Bearer bez CSRF → OK), rotacja uchwytu, odwołanie sesji, MFA wymagane dla Owner w kanale cookie, CSP i nonce różny per odpowiedź, fallback SPA nie przechwytuje `/api/*` 404; Security.Tests: manifest obejmuje `/bff/*`; nawigacja filtrowana uprawnieniami (Viewer nie widzi pozycji edycyjnych).
**DoD:** jak 3.5; ADR-042/044.

---

### Etap 03a — Reguły podatkowe jako dane z datą obowiązywania

**Cel:** jedno źródło wartości przepisów (stawki, progi, limity, terminy) z historią i źródłem; zmiana przepisów = nowy rekord danych + test.
**Rozmiar:** M. **Zależności:** 02e. **ADR na starcie:** 021. **Weryfikacja:** V-07 (stawki VAT, limit zwolnienia — pierwsze dane), reszta danych dochodzi w etapach modułów.

**Zakres:**
- **Domain (`Reguly/`):** `RuleKey<T>` (nazwa `"{modul}.{nazwa}"`, typ wartości: `decimal`, `Money`, `Procent`, `int`, `DateOnly`, `TerminDefinicja`, `IReadOnlyList<ProgPodatkowy>`, `IReadOnlyList<string>`), `WartoscReguly` (klucz, wartość, `ObowiazujeOd`, `ObowiazujeDo?`, `Zrodlo` (URL, akt prawny/sygnatura, jednostka redakcyjna), `ZweryfikowanoDnia`, `Status` Zweryfikowana/Niezweryfikowana), niezmienniki: brak nakładania przedziałów dla klucza, rekord zweryfikowany niemutowalny. `ProgPodatkowy` (od, do?, stawka, kwota stała) — struktura ogólna dla skali/ryczałtu/zdrowotnej. `TerminDefinicja` (np. „dzień N miesiąca następującego po okresie”, „ostatni dzień miesiąca”, przesunięcie na dzień roboczy) — wyliczenia dat terminów w 12b.
- **Application:** `IRuleDefinitionProvider` (moduł deklaruje klucze: typ, opis, jednostka, walidacja zakresu), `IRuleSetResolver.For(DateOnly data)` → `IRuleSet.Get<T>(RuleKey<T>)` → `Result<T>` (`Error` gdy brak wartości lub wartość niezweryfikowana w trybie `Reguly:WymagajWeryfikacji=true` — domyślnie `true` w Production); `QueryCachingBehavior` (`[PipelineOrder(900)]`, `ICacheableQuery` z kluczem i TTL; pierwszy konsument: zapytania reguł) — HybridCache. Zapytania: `PobierzRegulyNaDzien(data, prefiks?)`, `HistoriaReguly(klucz)`, `KatalogKluczyRegul`.
- **Infrastructure:** tabele `reguly_wartosci` (globalne, bez `tenant_id`, rola app: tylko SELECT); `RuleDataSeeder` — wczytuje pliki `src/MojeKpir.Infrastructure/Reguly/Dane/{modul}/*.json` (osadzone zasoby) i wykonuje idempotentny upsert **w migratorze** (krok po migracjach w bundle: osobne polecenie `seed-rules` w obrazie migratora — rola owner); rekordy zweryfikowane już istniejące i różne od pliku → błąd seedera (wymusza nowy rekord zamiast edycji). JSON Schema dla plików danych (`Reguly/Dane/schema.json`) + test walidujący wszystkie pliki.
- **Api:** `GET /api/v1/reguly?data=YYYY-MM-DD&prefiks=vat.` , `GET /api/v1/reguly/{klucz}/historia`, `GET /api/v1/reguly/katalog`. Brak endpointów zapisu (zmiana tylko przez PR do plików danych).
- **Uprawnienia:** `reguly.odczyt` (wszystkie role).
- **Pierwsze dane (z weryfikacją V-07):** `vat.stawki` (lista dozwolonych stawek procentowych i rodzajów), `vat.limit_zwolnienia_podmiotowego`, `ue.panstwa_czlonkowskie`. Każdy kolejny moduł dodaje swoje klucze i dane w swoim etapie (OCP: nowy plik JSON + `IRuleDefinitionProvider`).

**Baza i migracje:** `0006_Reguly`: `reguly_wartosci` (PK `(klucz, obowiazuje_od)`, constraint wykluczający nakładanie — `EXCLUDE USING gist (klucz WITH =, daterange(obowiazuje_od, obowiazuje_do, '[]') WITH &&)` z rozszerzeniem `btree_gist`, przez `IDbProviderStrategy`).
**Reguły/niezmienniki:** każda wartość ma źródło i datę weryfikacji; brak wartości dla daty = błąd, nie domyślna wartość; obliczenia podatkowe zawsze z `IRuleSet` dla właściwej daty (data zdarzenia/okresu, nie „dziś”).
**Bezpieczeństwo/THREAT-MODEL:** Tampering (reguły tylko przez PR + migrator; app bez prawa zapisu), Integrity (testy wartości referencyjnych).
**Rozszerzalność:** `IRuleDefinitionProvider` per moduł; cache behavior (SPEC §9.4 — ostatni krok pipeline'u).
**Testy:** domenowe (nakładanie, niemutowalność, rozwiązywanie na granicach przedziałów `ObowiazujeOd/Do`, FsCheck: dla dowolnej daty w pokrytym zakresie dokładnie jedna wartość); seeder (idempotencja, odrzucenie zmiany zweryfikowanego rekordu); walidacja plików JSON schematem; **testy wartości referencyjnych** — każdy plik danych ma test z przykładem z treści aktu (np. „stawka podstawowa na dzień X = wartość z ZRODLA.md”); endpointy (401, happy, cache).
**Ryzyka/pytania:** pokrycie historyczne — **przyjęta rekomendacja (2026-11-26, Q-06):** dane reguł dla bieżącego i poprzedniego roku podatkowego; kolejne lata dodawalne wyłącznie jako dane (nowe rekordy JSON + weryfikacja V-xx), bez zmian kodu.
**DoD:** jak 3.5; ADR-021; ZRODLA.md z V-07; procedura „zmiana przepisu” w `docs/OPERATIONS.md`.

---

### Etap 03b — Firma: profil, ustawienia podatkowe z osią czasu, stan początkowy

**Cel:** SPEC 8.2 (poza numeracją dokumentów → 05a).
**Rozmiar:** M. **Zależności:** 03a. **ADR na starcie:** 022 (formy opodatkowania, oś czasu), 023 (historia zmian).

**Zakres:**
- **Domain (`Firma/`):** agregat `Firma` (Id = `TenantId`): `Nip`, `Regon?`, nazwa pełna i skrócona, `Adres` siedziby i opcjonalnie adres wykonywania działalności, `KodyPkd` (główny + pozostałe, format `NN.NN.X`; lista PKD obowiązująca — dane referencyjne? walidacja tylko formatu, słownik PKD → BACKLOG), e-mail/telefon kontaktowy, `RachunkiBankowe` (encja wewnętrzna: `Iban` zaszyfrowany + blind index, nazwa banku, waluta, domyślny, rachunek VAT (MPP) tak/nie), `DataRozpoczeciaDzialalnosci`, `DataRozpoczeciaEwidencjiWSystemie`.
  - `UstawieniaPodatkowe` — osie czasu (`OsCzasu<T>`: lista `(ObowiazujeOd, Wartosc)`, niezmienniki: chronologia, brak duplikatów dat, zmiany przed `DataRozpoczeciaEwidencjiWSystemie` niedozwolone; każda zmiana przechodzi przez rejestr strażników `IUstawienieFirmyGuard` — w 03b jeden strażnik (data rozpoczęcia ewidencji), w 07a moduł KPiR dokłada strażnika „okres zamknięty” bez edycji kodu Firmy (OCP)):
    - `FormaOpodatkowania` (Skala, Liniowy, Ryczalt — Ryczałt odrzucany walidatorem z komunikatem „dostępne od etapu 16” dopóki flaga `Modules:Ryczalt` wyłączona);
    - `StatusVat` (CzynnyPodatnik, ZwolnionyPodmiotowo, ZwolnionyPrzedmiotowo) + `PodstawaZwolnienia?`;
    - `OkresRozliczeniaVat` (Miesieczny, Kwartalny); `KasowyVat` (tak/nie);
    - `OkresZaliczekPit` (Miesieczny, Kwartalny — dopuszczalność zależna od formy i warunków z reguł → walidacja w 09b; tu tylko zapis z ostrzeżeniem);
    - `MetodaUjmowaniaKosztow` (Memorialowa, Uproszczona) — dla KPiR (07b);
    - `Ulgi` (lista `UlgaFirmy`: rodzaj (UlgaNaStart, PreferencyjnyZus, MalyZusPlus, inne z rejestru), od, do?) — wyliczenia i walidacja warunków w 09a;
    - `RokPodatkowy` — dla JDG rok kalendarzowy: wartość wyliczana, nie edytowalna (decyzja ADR-022; pole zachowane w modelu dla przyszłych podmiotów).
  - Niezmiennik zmiany formy opodatkowania: zmiana obowiązuje od początku roku podatkowego z wyjątkami (nowa działalność) — **wartości i wyjątki z reguł (V-08/V-14 w 09b/16)**; w 03b: walidacja „od 1 stycznia lub od daty rozpoczęcia działalności” jako reguła ostrzegawcza (`Warning` w wyniku, nie blokada), dokładna reguła do weryfikacji → BACKLOG pytanie, jeśli źródła niejednoznaczne.
  - Agregat `StanPoczatkowy` (per firma i rok wejścia): przychód i koszty narastająco do dnia wejścia, remanent początkowy (wartość; szczegółowy spis w 07b), zapłacone zaliczki PIT narastająco, nadwyżka VAT do przeniesienia, straty z lat ubiegłych (rok, kwota, kwota już odliczona), zapłacone składki ZUS narastająco (społeczne, zdrowotna), uwagi; status Roboczy/Zatwierdzony (po zatwierdzeniu zmiana tylko korektą z audytem).
  - Zdarzenia: `FirmaUtworzona`, `DaneFirmyZmienione`, `FormaOpodatkowaniaZmieniona`, `StatusVatZmieniony`, `OkresVatZmieniony`, `UlgaDodana/Zakonczona`, `StanPoczatkowyZatwierdzony`.
- **Application:** konsument `TenantUtworzony` → `Firma` w stanie „Niekompletna”; komendy `UzupelnijDaneFirmy`, `ZmienDaneFirmy` (If-Match), `DodajRachunekFirmy`, `ZmienRachunekFirmy`, `UsunRachunekFirmy`, `UstawFormeOpodatkowania(odDnia)`, `UstawStatusVat(odDnia)`, `UstawOkresVat(odDnia)`, `UstawKasowyVat(odDnia)`, `UstawOkresZaliczekPit(odDnia)`, `UstawMetodeKosztow(odDnia)`, `DodajUlge`, `ZakonczUlge`, `ZapiszStanPoczatkowy`, `ZatwierdzStanPoczatkowy`; zapytania `PobierzFirme`, `HistoriaUstawienPodatkowych`, `UstawieniaNaDzien(data)` (kontrakt publiczny `IFirmaQueries` dla innych modułów), `HistoriaZmianFirmy`, `PobierzStanPoczatkowy`. `IActionProvider<FirmaDto>`.
- **Infrastructure:** konfiguracje EF (osie czasu jako tabele podrzędne `firma_ustawienia_{rodzaj}` lub jedna tabela `firma_ustawienia(rodzaj, obowiazuje_od, wartosc jsonb)` — rekomendacja: jedna tabela z dyskryminatorem i walidacją w domenie), wersjonowanie `firmy_wersje` (ADR-023, interceptor dla `[Wersjonowany]`), szyfrowanie IBAN + blind index.
- **Api:** `GET /api/v1/firma`, `PUT /api/v1/firma` (If-Match), `GET /api/v1/firma/historia`, `GET /api/v1/firma/rachunki`, `POST /api/v1/firma/rachunki`, `PUT /api/v1/firma/rachunki/{id}`, `DELETE /api/v1/firma/rachunki/{id}`, `GET /api/v1/firma/ustawienia-podatkowe?naDzien=`, `GET /api/v1/firma/ustawienia-podatkowe/historia`, `POST /api/v1/firma/ustawienia-podatkowe/forma-opodatkowania`, `.../status-vat`, `.../okres-vat`, `.../kasowy-vat`, `.../okres-zaliczek-pit`, `.../metoda-kosztow`, `GET /api/v1/firma/ulgi`, `POST /api/v1/firma/ulgi`, `POST /api/v1/firma/ulgi/{id}/zakoncz`, `GET /api/v1/firma/stan-poczatkowy`, `PUT /api/v1/firma/stan-poczatkowy`, `POST /api/v1/firma/stan-poczatkowy/zatwierdz`.
- **Uprawnienia:** `firma.odczyt`, `firma.edycja`, `firma.ustawienia-podatkowe` , `firma.stan-poczatkowy`.

**Baza i migracje:** `0007_Firma`: `firmy`, `firma_rachunki`, `firma_ustawienia`, `firma_ulgi`, `stany_poczatkowe`, `firmy_wersje` — wszystkie z `tenant_id` + RLS.
**Reguły/niezmienniki:** oś czasu chronologiczna, bez nakładania; NIP firmy niezmienny po zatwierdzeniu pierwszego dokumentu (zmiana NIP = nowy podmiot — komunikat); rachunek domyślny dokładnie jeden per waluta; stan początkowy zatwierdzony tylko korektą.
**Bezpieczeństwo/THREAT-MODEL:** rachunki szyfrowane (Information Disclosure), historia zmian (Repudiation).
**Rozszerzalność:** rejestr rodzajów ulg (`IRodzajUlgi`), strategie form opodatkowania (ADR-022) — rejestr `IFormaOpodatkowaniaStrategy` z `Opis`/`CzyDostepna` (obliczenia w 09/16), `IUstawienieFirmyGuard` (rejestr walidatorów zmian ustawień — 07a dokłada kontrolę zamkniętych okresów bez edycji 03b).
**Testy:** domenowe osi czasu (FsCheck: `NaDzien(d)` zwraca ostatnią wartość z `ObowiazujeOd ≤ d`); walidacje NIP/REGON/IBAN na granicy; scenariusze izolacji dla wszystkich endpointów; audyt zmian ustawień; historia wersji; szyfrowanie rachunków (w bazie brak jawnego IBAN).
**Ryzyka/pytania:** zakres ulg w v1 (lista rodzajów do potwierdzenia przez właściciela); czy obsługiwać zmianę formy w trakcie roku (przypadki szczególne) — weryfikacja w 09b.
**DoD:** jak 3.5; ADR-022/023.

---

### Etap 04a — Kontrahenci: CRUD, historia, wyszukiwanie, rachunki, oznaczenia

**Cel:** SPEC 8.3 bez integracji zewnętrznych.
**Rozmiar:** M. **Zależności:** 03b.

**Zakres:**
- **Domain (`Kontrahenci/`):** agregat `Kontrahent`: `Rodzaj` (Firma, OsobaFizycznaNieprowadzacaDzialalnosci, PodmiotZagraniczny, JednostkaPubliczna), `Identyfikator` (VO z wariantami: `Nip`, `NumerVatUe`, `IdentyfikatorZagraniczny(kraj, wartość)`, `Brak` — dla konsumentów; wariant potrzebny do kolumny KPiR „identyfikator kontrahenta” i FA(3)/JPK), nazwa, `Adres`, kraj, e-mail, telefon, `Oznaczenia` (Dostawca, Odbiorca — zbiór), domyślny termin płatności (dni), domyślna kategoria kosztu (od 05c), `RachunkiBankowe` (encja: IBAN/numer zagraniczny zaszyfrowany + blind index, waluta, status Białej Listy (od 04b), data ostatniej weryfikacji), notatki, `Zarchiwizowany` (archiwizacja zamiast usunięcia — dane potrzebne do dokumentów i retencji). Niezmienniki: aktywny kontrahent z danym NIP unikalny w tenancie (duplikat → `Conflict` z ID istniejącego — UI może zaproponować przejście); osoba fizyczna nieprowadząca działalności — brak NIP dopuszczalny, oznaczona jako dane osobowe (RODO, 13b).
  - Zdarzenia: `KontrahentUtworzony`, `KontrahentZmieniony`, `KontrahentZarchiwizowany`, `RachunekKontrahentaDodany/Usuniety`.
- **Application:** komendy `UtworzKontrahenta` (Idempotency-Key), `ZmienKontrahenta` (If-Match), `ZarchiwizujKontrahenta`, `PrzywrocKontrahenta`, `DodajRachunekKontrahenta`, `UsunRachunekKontrahenta`, `UstawOznaczenia`; zapytania `SzukajKontrahentow` (fraza: nazwa/NIP/miasto; filtry: oznaczenie, kraj, zarchiwizowani; sort whitelist: nazwa, utworzono), `PobierzKontrahenta`, `HistoriaKontrahenta`, kontrakt `IKontrahenciQueries` (migawka danych do dokumentu). `IActionProvider<KontrahentDto>` (edytuj, archiwizuj/przywróć, weryfikuj — od 04b).
  - **Wprowadzenie mechanizmów metadanych UI (ADR-044, SPEC §9.3):** `Abstractions/Metadata/IFieldMetadataProvider<TResource>` + `FieldMetadata` (nazwa, typ (`text|nip|iban|money|decimal|date|enum|lookup|boolean|textarea`), etykieta PL, wymagane, min/max/maxLength/wzorzec, opcje lub źródło słownika (`lookup` → endpoint), `visible`/`editable` wyliczone dla stanu zasobu i uprawnień, deklaratywne `visibleWhen`/`requiredWhen` (pole + operator + wartość), kolejność, grupa/sekcja), `IListMetadataProvider<TResource>` (kolumny z typem i formatem, filtry, dozwolone sortowania — z tej samej whitelisty co zapytanie), `FormMetadataCatalog` (agregacja providerów — wiele providerów per zasób, np. moduł Pojazdy dokłada pole w 10b). Pierwszy konsument: `KontrahentFieldMetadataProvider`, `KontrahentListMetadataProvider`; endpointy `GET /api/v1/kontrahenci/metadane-formularza?id=` (dla nowego lub istniejącego) i `GET /api/v1/kontrahenci/metadane-listy`. Test: każdy walidator FluentValidation ma odzwierciedlenie wymagalności/limitów w metadanych (test spójności metadanych z walidatorem dla pól prostych).
- **Infrastructure:** `pg_trgm` (rozszerzenie w migracji przez `IDbProviderStrategy`) — indeks GIN na `nazwa`; NIP w kolumnie jawnej (identyfikator publiczny firm — dla osób fizycznych brak NIP); wersjonowanie `kontrahenci_wersje`.
- **Api:** `GET /api/v1/kontrahenci?q=&oznaczenie=&kraj=&zarchiwizowani=&sort=&limit=&cursor=`, `POST /api/v1/kontrahenci`, `GET /api/v1/kontrahenci/{id}`, `PUT /api/v1/kontrahenci/{id}`, `POST /api/v1/kontrahenci/{id}/archiwizuj`, `POST /api/v1/kontrahenci/{id}/przywroc`, `GET /api/v1/kontrahenci/{id}/historia`, `POST /api/v1/kontrahenci/{id}/rachunki`, `DELETE /api/v1/kontrahenci/{id}/rachunki/{rachunekId}`.
- **Uprawnienia:** `kontrahenci.odczyt`, `kontrahenci.edycja`.

**Baza i migracje:** `0008_Kontrahenci`: `kontrahenci`, `kontrahent_rachunki`, `kontrahenci_wersje` (RLS); indeksy: unikalny częściowy `(tenant_id, nip) WHERE zarchiwizowany = false AND nip IS NOT NULL`, trigram.
**Reguły/niezmienniki:** jak wyżej; walidacja NIP sumą kontrolną; dane kontrahenta w dokumencie to migawka (zmiana kontrahenta nie zmienia wystawionych dokumentów — 05a).
**Bezpieczeństwo/THREAT-MODEL:** dane osobowe osób fizycznych (RODO — oznaczenie do 13b), wyszukiwanie z frazą — ochrona przed kosztownymi zapytaniami (min. długość frazy, limit), rachunki szyfrowane.
**Rozszerzalność:** `IActionProvider`, wariant identyfikatora jako rejestr typów identyfikatorów (nowe państwo/rodzaj = nowa klasa).
**Testy:** domena (unikalność NIP, archiwizacja), wyszukiwanie (polskie znaki, częściowe NIP), izolacja (w tym wyszukiwanie nie zwraca B; konflikt NIP między tenantami **nie** występuje — ten sam NIP w A i B dozwolony), historia, audyt.
**DoD:** jak 3.5.

---

### Etap 04b — Biała Lista VAT, VIES, ostrzeżenia o rachunkach

**Cel:** weryfikacja kontrahentów i rachunków z dowodem, cache i trybem offline (SPEC 8.3).
**Rozmiar:** M. **Zależności:** 04a. **ADR na starcie:** 024. **Weryfikacja:** V-13.

**Zakres:**
- **Application:** porty `IBialaListaVatClient` (`SprawdzNip(nip, data)`, `SprawdzRachunek(nip, rachunek, data)`, `PobierzDanePodmiotu(nip)`), `IViesClient` (`SprawdzNumerVatUe(numer)`); agregat/encja `WeryfikacjaKontrahenta` (tenant, kontrahent, rodzaj (BialaLista/Vies), data, wynik (status VAT, czy rachunek na liście), identyfikator żądania z API jako dowód, źródło (Online/Cache/Offline), `Nieaktualna`); komendy `ZweryfikujKontrahentaBialaLista`, `ZweryfikujVies`, `ZweryfikujRachunek`; zapytania `HistoriaWeryfikacji`, `SprawdzPodmiot(nip)` (podpowiedź danych przy zakładaniu kontrahenta — wynik nie zapisuje kontrahenta); zdarzenie `RachunekSpozaBialejListyWykryty`. Job `ReweryfikacjaRachunkowJob` (codziennie: rachunki kontrahentów użyte w nierozliczonych zobowiązaniach — konsument w 11c; do tego czasu: rachunki oznaczone jako „do weryfikacji”).
- **Infrastructure:** klienci HTTP z `Microsoft.Extensions.Http.Resilience` (timeout, retry z jitterem dla błędów przejściowych, circuit breaker), cache globalny wyników publicznych (`biala_lista_cache`: NIP/rachunek, data, wynik, `pobrano_o` — tabela systemowa bez RLS, bo dane publiczne; TTL z konfiguracji, nie dłużej niż ten sam dzień dla dowodu), dowody per tenant (`weryfikacje_kontrahentow` z RLS); tryb `BialaLista:Tryb = Online|Offline` (offline: tylko cache + oznaczenie „nieaktualna”); limity zapytań API respektowane (licznik dzienny — wartość z V-13 w konfiguracji).
- **Api:** `POST /api/v1/kontrahenci/{id}/weryfikacje/biala-lista`, `POST /api/v1/kontrahenci/{id}/weryfikacje/vies`, `POST /api/v1/kontrahenci/{id}/rachunki/{rachunekId}/weryfikuj`, `GET /api/v1/kontrahenci/{id}/weryfikacje`, `GET /api/v1/weryfikacje/podmiot?nip=` (podpowiedź danych; rate limit).
- **Uprawnienia:** `kontrahenci.weryfikuj` (Owner, Accountant).

**Baza i migracje:** `0009_Weryfikacje`: `biala_lista_cache` (systemowa), `weryfikacje_kontrahentow` (RLS); kolumny statusu na `kontrahent_rachunki`.
**Reguły/niezmienniki:** dowód weryfikacji niemutowalny; wynik offline nigdy nie jest prezentowany jako aktualny; ostrzeżenie o rachunku spoza listy widoczne w `_actions`/polu `ostrzezenia` kontrahenta i dokumentów (05+).
**Bezpieczeństwo/THREAT-MODEL:** SSRF (adresy API tylko z konfiguracji, brak URL od użytkownika), DoS zewnętrznego API (limity, cache), integralność odpowiedzi (TLS, walidacja schematu odpowiedzi), wyciek NIP-ów w logach (NIP firm jest publiczny — dopuszczalny w logach na poziomie Debug? rekomendacja: nie logować).
**Rozszerzalność:** porty z adapterami fake do testów; nowy rejestr weryfikacji (np. GUS REGON — BACKLOG) jako nowy adapter.
**Testy:** kontraktowe na nagranych odpowiedziach (WireMock.Net — licencja do ADR-006 — lub `HttpMessageHandler` testowy), resilience (timeout → wynik z cache oznaczony), tryb offline, limity, izolacja dowodów, audyt; test ręczny/opcjonalny na prawdziwym API (oznaczony kategorią `External`, poza CI).
**Ryzyka/pytania:** limity i warunki API (V-13); VIES niedostępność per kraj.
**DoD:** jak 3.5; ADR-024; THREAT-MODEL „Integracje zewnętrzne”.

---

### Etap 05a — Dokumenty: rejestr typów, numeracja bez luk, faktura sprzedaży VAT

**Cel:** rdzeń modułu Dokumenty (SPEC 8.4) na przykładzie podstawowej faktury VAT; konfiguracja numeracji (SPEC 8.2).
**Rozmiar:** L. **Zależności:** 04a (04b dla ostrzeżeń — miękka). **ADR na starcie:** 025, 026. **Weryfikacja:** V-25 (elementy faktury, zaokrąglenia), V-01 (przegląd: jakie dane dokumentu są potrzebne we wzorze KPiR 2026 — aby model ich nie zgubił).

**Zakres:**
- **Domain (`Dokumenty/`):**
  - `NumerDokumentu` (VO), `SeriaNumeracji` (agregat: kod, typy dokumentów, wzorzec z tokenami `{NR}`, `{NR:000}`, `{MM}`, `{RRRR}`, `{KW}`, stały tekst; reset Miesięczny/Roczny/Brak; aktywna; zmiana wzorca dozwolona tylko gdy w bieżącym okresie resetu brak numerów), `LicznikSerii` (seria, okres, ostatni numer).
  - `Faktura` (agregat): `Kierunek` (Sprzedaz/Zakup), `TypDokumentu` (kod z rejestru), `Status` (Szkic, Zatwierdzona, Zaksiegowana, Rozliczona, Skorygowana, Anulowana), `StatusPlatnosci` (Nieoplacona, CzesciowoOplacona, Oplacona — od 11a z rozrachunków, w 05a ręczne oznaczenie), `Numer?` (nadany przy zatwierdzeniu), daty (`DataWystawienia`, `DataSprzedazy/Dostawy` lub okres, `TerminPlatnosci`), `Sprzedawca` i `Nabywca` (migawki: nazwa, identyfikator, adres — VO `StronaDokumentu`; plus `KontrahentId` referencyjnie), `Pozycje` (encja: Lp, nazwa, ilość `decimal(18,4)`, jm, cena jednostkowa netto lub brutto, rabat, `StawkaVat`, opcjonalnie GTU/PKWiU/CN — kody jako dane z reguł/słownika, wartości netto/VAT/brutto wyliczane), `MetodaLiczenia` (OdNetto/OdBrutto), `PodsumowanieStawek` (per stawka: netto, VAT, brutto — zaokrąglenia wg zasad potwierdzonych V-25), `Platnosc` (forma, termin, rachunek firmy — referencja + migawka IBAN), uwagi, `Waluta` (w 05a tylko PLN — waluty w 05b), `NumerKsef?`, `IdentyfikatorZrodla?`.
  - Metody: `UtworzSzkic`, `ZmienSzkic` (tylko Szkic), `DodajPozycje/ZmienPozycje/UsunPozycje`, `Zatwierdz(numer, teraz)` (walidacja kompletności wg typu, zamrożenie treści), `Anuluj` (tylko Szkic), `OznaczJakoZaplacona(data, kwota, zrodlo)` (w 05a ręcznie; zdarzenie `DokumentZaplacony` z polem `Zrodlo` — od 11a drugim źródłem są rozrachunki), `OznaczJakoZaksiegowana(wpisId)` (wywoływane przez konsumenta z 07a), `OznaczJakoSkorygowana(korektaId)` (05b).
  - Zdarzenia (kontrakty `[EventContract]`): `FakturaUtworzona`, `FakturaZatwierdzona` (dane potrzebne do księgowania: ID, typ, kierunek, daty, kontrahent ID + identyfikator, sumy per stawka, waluta, kategoria), `FakturaAnulowana`, `DokumentZaplacony`, `DokumentZaksiegowany`.
  - `DuplikatFaktury` (duplikat w rozumieniu prawa — ponowne wydanie z datą duplikatu; tylko PDF w 05d; w 05a: zdarzenie i licznik).
- **Rejestr typów (SPEC 8.4):** `IDocumentTypeDefinition` (Application): `Kod`, `Nazwa`, `Kierunek`, `Agregat` (Faktura/DowodKsiegowy), `SeriaDomyslna`, `CzyKsef`, `CzyKsiegowany` (proforma = nie), `Walidatory` (`IDocumentValidator`), `RegulaKsiegowania` (`IPostingRule` — kontrakt zdefiniowany tutaj, implementacje i konsumpcja w 07a/08a), `Pola` (`IFieldMetadataProvider` z 04a, rozszerzony o pozycje dokumentu (kolekcje wierszy) i sekcje: definicje pól formularza, wymagalność, widoczność zależna od stanu i typu dokumentu, opcje), `Akcje` (`IActionProvider<FakturaDto>` per typ). W 05a: typ `FV` (faktura VAT sprzedaży).
- **Application:** komendy `UtworzSerieNumeracji`, `ZmienSerieNumeracji`, `DezaktywujSerie`, `UtworzFakture` (szkic, Idempotency-Key), `ZmienFakture` (If-Match), `ZatwierdzFakture` (If-Match, Idempotency-Key), `AnulujSzkicFaktury`, `OznaczFaktureJakoZaplacona`; zapytania `ListaFaktur` (filtry: kierunek, typ, status, okres dat, kontrahent, numer, kwoty; sort whitelist), `PobierzFakture` (z `_actions` i metadanymi pól), `ListaSeriiNumeracji`, `PodgladNastepnegoNumeru`, `ListaTypowDokumentow` (z metadanymi pól — formularze dynamiczne). `NumeracjaService` (domain service + repozytorium z `FOR UPDATE`).
- **Api:** `GET /api/v1/typy-dokumentow`, `GET /api/v1/typy-dokumentow/{kod}`; `GET|POST /api/v1/serie-numeracji`, `PUT /api/v1/serie-numeracji/{id}`, `POST /api/v1/serie-numeracji/{id}/dezaktywuj`, `GET /api/v1/serie-numeracji/{id}/nastepny-numer`; `GET|POST /api/v1/faktury`, `GET|PUT /api/v1/faktury/{id}`, `POST /api/v1/faktury/{id}/zatwierdz`, `POST /api/v1/faktury/{id}/anuluj`, `POST /api/v1/faktury/{id}/oznacz-zaplacona`, `GET /api/v1/faktury/{id}/metadane-pol`.
- **Uprawnienia:** `faktury.odczyt`, `faktury.edycja`, `faktury.zatwierdz`, `faktury.platnosci`, `numeracja.odczyt`, `numeracja.zarzadzaj`.

**Baza i migracje:** `0010_Dokumenty`: `serie_numeracji`, `serie_numeracji_liczniki` (PK `(tenant_id, seria_id, okres)`), `faktury`, `faktura_pozycje`, `faktura_podsumowanie_stawek` (RLS wszędzie); indeks unikalny `(tenant_id, numer, typ) WHERE numer IS NOT NULL`; `xmin` jako współbieżność.
**Reguły/niezmienniki:** numer nadawany wyłącznie przy zatwierdzeniu, w transakcji z blokadą licznika → brak luk i duplikatów; zatwierdzonej faktury nie można edytować ani usunąć (tylko korekta — 05b); suma pozycji = podsumowanie stawek (z polityką zaokrągleń); stawka VAT dozwolona na dzień sprzedaży wg `IRuleSet`; zwolnienie wymaga podstawy prawnej; daty spójne (sprzedaż vs wystawienie — reguły z V-25); dokument w okresie zamkniętym nie może być zatwierdzony (kontrola po 07a przez `IDocumentValidator` z modułu KPiR — rejestr, OCP).
**Bezpieczeństwo/THREAT-MODEL:** BOLA na fakturach (izolacja), wyścig numeracji (blokada + test równoległy), mass assignment (osobne modele wejściowe), integralność zatwierdzonego dokumentu (brak edycji + audyt).
**Rozszerzalność:** rejestr typów dokumentów, `IFieldMetadataProvider`, `IActionProvider`, `IDocumentValidator`, `IPostingRule` (kontrakt). **Test rozszerzalności (§9.9):** moduł przykładowy (01c) dostaje nowy typ dokumentu `TEST-NOTA` (definicja + walidator + akcja) w osobnym assembly — test tworzy i zatwierdza taki dokument bez zmian w `src/`.
**Testy:** domena (TDD): wyliczenia netto/brutto/VAT per pozycja i per stawka (przykłady referencyjne + FsCheck: suma pozycji = suma stawek, brak ujemnych dla dodatnich, metoda od brutto vs od netto), cykl życia (niedozwolone przejścia), numeracja (wzorce, reset miesięczny/roczny, zmiana wzorca); integracyjne: 50 równoległych zatwierdzeń → numery 1..50 bez luk i duplikatów; rollback po błędzie → brak luki; authz/izolacja/walidacja wszystkich endpointów; audyt zatwierdzenia; metadane pól zależne od stanu.
**Ryzyka/pytania:** zaokrąglanie VAT (per pozycja vs per stawka — V-25; zaimplementować obie metody jako strategię, domyślna wg źródła); czy numeracja ma być wspólna dla FV i korekt (konfigurowalne serie — tak).
**DoD:** jak 3.5; ADR-025/026.

---

### Etap 05b — Korekty, zaliczkowe/końcowe, proforma, waluty + NBP, MPP, OO, WDT/WNT/eksport/import usług

**Cel:** pełne faktury sprzedaży wg SPEC 8.4.
**Rozmiar:** L. **Zależności:** 05a. **Weryfikacja:** V-12 (kursy), V-07 (MPP, OO), V-25 (korekty, zaliczki).

**Zakres:**
- **Domain:**
  - Korekta (`FVK`): `Faktura` z `KorygowanaFakturaId` + migawka (numer, data, numer KSeF korygowanej), `PrzyczynaKorekty`, pozycje „przed/po” lub różnicowe (forma zgodna z FA(3) — potwierdzić w 06a; model przechowuje stan przed i po per pozycja), typ (in plus/in minus wyliczany ze znaku różnicy), korekta korekty (łańcuch), korekta danych nieliczbowych (np. nabywca) bez zmiany kwot; `OkresUjeciaKorekty` (wyliczany wg reguł V-07/V-25 — VAT: zasady dla in minus/in plus; przekazywany do 08a).
  - Zaliczkowa (`FZAL`) i końcowa/rozliczająca (`FROZ`): zaliczkowa — kwota otrzymana, zamówienie, VAT od zaliczki; końcowa — lista zaliczkowych (ID), odliczenie sum zaliczek; niezmiennik: suma zaliczek ≤ wartość zamówienia; korekta zaliczkowej.
  - Proforma (`PRO`): własna seria, nie księgowana, nie wysyłana do KSeF, nie wpływa na VAT; akcja „Wystaw fakturę na podstawie proformy” (kopiuje dane do nowego szkicu FV).
  - Waluty: `Waluta`, `KursWaluty` (VO: waluta, kurs `numeric(18,6)`, data tabeli, numer tabeli NBP, źródło), przeliczenie VAT na PLN wg kursu z dnia poprzedzającego (reguła dnia z V-12 — jako dana konfiguracyjna reguł, nie kod), możliwość kursu ręcznego z uzasadnieniem (audyt).
  - Procedury: `MechanizmPodzielonejPlatnosci` (flaga + wymagany adnotacja, gdy spełnione warunki z reguł: próg i towary/usługi z listy — ostrzeżenie i blokada zatwierdzenia bez adnotacji), `OdwrotneObciazenie` (stawka/oznaczenie `oo`, adnotacja), `Wdt` (stawka 0% WDT, wymagany `NumerVatUe` nabywcy z weryfikacją VIES — ostrzeżenie bez weryfikacji), `EksportTowarow` (0% eksport), `SwiadczenieUslugPozaKrajem/ImportUslug` (np, art. podstawy — kody z reguł), `Wnt`/`ImportUslug` po stronie zakupu (w 05c), `KodyProcedur` jako dane (lista do potwierdzenia w 08b — tu przechowywane jako zbiór kodów).
- **Application:** komendy `WystawKorekte(fakturaId)` (tworzy szkic korekty z danymi źródła), `WystawFaktureZaliczkowa`, `WystawFaktureKoncowa(zaliczkoweIds)`, `WystawProforme`, `KonwertujProformeNaFakture`, `UstawKursRecznie`; porty `IKursyWalutProvider` (NBP); zdarzenia `KorektaZatwierdzona` (z różnicami per stawka i okresem ujęcia), `ProformaSkonwertowana`. Konsument `KorektaZatwierdzona` → `OznaczJakoSkorygowana` na fakturze źródłowej.
- **Infrastructure:** `NbpKursyWalutProvider` (api.nbp.pl, tabela A; cofanie do poprzedniego dnia roboczego przy braku tabeli; resilience; cache globalny `kursy_walut` — tabela systemowa: waluta, data, tabela, kurs), job `PobierzKursyNbpJob` (dzienny, rozgrzewa cache).
- **Api:** `POST /api/v1/faktury/{id}/korekty`, `POST /api/v1/faktury/zaliczkowe`, `POST /api/v1/faktury/koncowe`, `POST /api/v1/proformy`, `GET /api/v1/proformy`, `GET|PUT /api/v1/proformy/{id}`, `POST /api/v1/proformy/{id}/wystaw-fakture`, `GET /api/v1/kursy-walut?waluta=&data=` (kurs do podpowiedzi), `POST /api/v1/faktury/{id}/kurs` (ręczny, If-Match).
- **Uprawnienia:** `faktury.korekty`, `proformy.odczyt`, `proformy.edycja`.

**Baza i migracje:** `0011_DokumentyRozszerzenia`: kolumny korekt i walut w `faktury`, `faktura_pozycje_przed` (stan przed korektą), `faktura_zaliczki` (powiązania końcowa↔zaliczkowe), `kursy_walut` (systemowa), indeks po `korygowana_faktura_id`.
**Reguły/niezmienniki:** korekta tylko dla zatwierdzonej faktury; korekta nie zmienia dokumentu źródłowego (poza statusem i powiązaniem); suma zaliczek ≤ zamówienie; proforma nigdy nie generuje zdarzeń księgowych; kurs z właściwego dnia (test z dniami wolnymi); MPP — adnotacja obowiązkowa gdy reguła spełniona.
**Bezpieczeństwo/THREAT-MODEL:** manipulacja kursem (ręczny kurs tylko z uprawnieniem i audytem), API NBP — integralność (TLS, walidacja).
**Rozszerzalność:** nowe typy dokumentów przez rejestr (`FVK`, `FZAL`, `FROZ`, `PRO` — każdy osobna definicja, bez `switch`); strategie wyliczania okresu ujęcia korekty (rejestr).
**Testy:** domena: korekty in plus/in minus/zerowe/danych, korekta korekty, zaliczki (suma, wiele zaliczek, korekta zaliczki), przeliczenie walut (zaokrąglenia PLN), MPP (próg i lista z reguł — dane testowe), WDT bez numeru UE → błąd; integracyjne NBP na nagranych odpowiedziach (weekend/święto → poprzedni dzień); authz/izolacja/walidacja; audyt.
**Ryzyka/pytania:** forma korekty w FA(3) (różnicowa vs przed/po) — potwierdzić w 06a; jeżeli różna od modelu → dostosować w 06a (model przechowuje oba stany, więc mapowanie jest możliwe).
**DoD:** jak 3.5.

---

### Etap 05c — Dokumenty zakupu i inne dowody, kategorie kosztów, wykrywanie duplikatów

**Cel:** SPEC 8.4 „Dokumenty zakupu” + duplikaty.
**Rozmiar:** M. **Zależności:** 05b. **Weryfikacja:** V-25 (paragon z NIP jako faktura uproszczona — próg, rachunki), V-07 (WNT/import usług — samonaliczenie).

**Zakres:**
- **Domain:**
  - `Faktura` (kierunek Zakup, typ `FZ`): numer dostawcy (zewnętrzny, nie z serii), numer wewnętrzny z serii (opcjonalny, konfigurowalny), data wpływu (istotna dla VAT/KPiR), `ProcentOdliczeniaVat` per pozycja (domyślnie 100; 50/0 ręcznie; automatycznie z pojazdów od 10b), `KategoriaKosztu`, `CzyKosztUzyskaniaPrzychodu` (domyślnie tak; klasyfikacja szczegółowa w 07b), oznaczenie WNT/import usług (samonaliczenie VAT — dane dla 08a), `Zrodlo` (Reczne/Ksef/Import/Ai).
  - `DowodKsiegowy` (agregat dla dowodów innych niż faktury VAT): typy w rejestrze — `RACH` (rachunek), `PAR` (paragon z NIP), `DW` (dowód wewnętrzny — np. koszty bez dokumentu zewnętrznego, z uzasadnieniem i osobą sporządzającą), `NOTA` (nota księgowa obciążeniowa/uznaniowa), `WB` (wyciąg/dowód bankowy jako dowód kosztu, np. opłaty), `UZ` (umowa zlecenia jako dowód kosztu), `UD` (umowa o dzieło jako dowód kosztu); pola wspólne (numer, daty, kontrahent, kwota, waluta, opis, kategoria) + atrybuty specyficzne typu w `jsonb` walidowane definicją typu (`IDocumentTypeDefinition.Pola` + walidator).
  - `KategoriaKosztu` (agregat tenanta: nazwa, kod, domyślna kolumna KPiR — referencja do kodu kolumny (07a), aktywna; słownik startowy tworzony przy zakładaniu firmy).
  - `WykrywaczDuplikatow` (domain service): kryteria — identyczny numer KSeF (twardo: unikalny indeks), ten sam kontrahent (NIP) + numer dostawcy (twardo w obrębie roku), ta sama kwota brutto + data ± N dni + kontrahent (miękko → ostrzeżenie `MozliwyDuplikat` z listą kandydatów); użytkownik może potwierdzić „to nie duplikat” (audyt).
- **Application:** komendy `ZarejestrujFaktureZakupu`, `ZmienFaktureZakupu`, `ZatwierdzFaktureZakupu`, `ZarejestrujDowod(typ)`, `ZmienDowod`, `ZatwierdzDowod`, `AnulujSzkicDowodu`, `OznaczNieDuplikat`, `UtworzKategorieKosztu`, `ZmienKategorieKosztu`, `DezaktywujKategorie`; zapytania `ListaDokumentowZakupu`, `ListaDowodow`, `PobierzDowod`, `KandydaciDuplikatow(dokumentId)`, `ListaKategoriiKosztow`. Zdarzenia `DowodZatwierdzony` (kontrakt analogiczny do `FakturaZatwierdzona` — wspólny kontrakt `DokumentZatwierdzony v1` publikowany dla każdego typu; ADR-025).
- **Api:** `GET|POST /api/v1/faktury-zakupu`, `GET|PUT /api/v1/faktury-zakupu/{id}`, `POST /api/v1/faktury-zakupu/{id}/zatwierdz`, `GET /api/v1/faktury-zakupu/{id}/duplikaty`, `POST /api/v1/faktury-zakupu/{id}/nie-duplikat`; `GET|POST /api/v1/dowody`, `GET|PUT /api/v1/dowody/{id}`, `POST /api/v1/dowody/{id}/zatwierdz`, `POST /api/v1/dowody/{id}/anuluj`, `GET /api/v1/dowody/{id}/duplikaty`; `GET|POST /api/v1/kategorie-kosztow`, `PUT /api/v1/kategorie-kosztow/{id}`, `POST /api/v1/kategorie-kosztow/{id}/dezaktywuj`.
  - Decyzja: wspólny widok `GET /api/v1/dokumenty?kierunek=&typ=&status=` (lista wszystkich dokumentów — read model) dla UI i raportów.
- **Uprawnienia:** `zakupy.odczyt`, `zakupy.edycja`, `zakupy.zatwierdz`, `dowody.odczyt`, `dowody.edycja`, `dowody.zatwierdz`, `kategorie.zarzadzaj`.

**Baza i migracje:** `0012_DokumentyZakupu`: kolumny zakupowe w `faktury`, `dowody_ksiegowe` (+ `atrybuty jsonb`), `dowod_pozycje` (jeśli typ ma pozycje), `kategorie_kosztow`, `duplikaty_potwierdzenia`; indeksy unikalne: `(tenant_id, numer_ksef) WHERE numer_ksef IS NOT NULL`, `(tenant_id, kontrahent_nip, numer_zewnetrzny, rok)`.
**Reguły/niezmienniki:** duplikat twardy blokuje zatwierdzenie; miękki wymaga potwierdzenia; atrybuty `jsonb` zawsze walidowane definicją typu (nie dopuszczać nieznanych kluczy); dowód wewnętrzny wymaga opisu i uzasadnienia.
**Bezpieczeństwo/THREAT-MODEL:** `jsonb` — walidacja schematem (brak wstrzykiwania struktur), limity rozmiaru.
**Rozszerzalność:** nowy rodzaj dowodu = nowa klasa definicji typu (dowód: `UZ`/`UD` dodane bez zmian w agregacie); kryteria duplikatów jako rejestr `IKryteriumDuplikatu` (AI w 17b dokłada kolejne).
**Testy:** domena (duplikaty — kryteria twarde/miękkie, FsCheck dla odległości dat), walidacja atrybutów per typ, authz/izolacja (duplikaty nie wykrywają dokumentów innego tenanta!), audyt.
**DoD:** jak 3.5.

---

### Etap 05d — Załączniki (rdzeń), IFileStorage, PDF + szablony, wysyłka e-mail

**Cel:** pliki źródłowe przy dokumentach, PDF faktur, wysyłka faktury e-mailem (SPEC 8.4, część 8.15).
**Rozmiar:** L. **Zależności:** 05c. **ADR na starcie:** 027 (storage), 028 (PDF). **Weryfikacja:** V-21 (licencja PDF), V-25 (elementy wizualizacji faktury).

**Zakres:**
- **Application:** porty `IFileStorage` (`PutAsync(stream, key)`, `GetAsync(key)`, `DeleteAsync(key)`, `ExistsAsync`; strumieniowo), `IMalwareScanner` (`ScanAsync(stream)` → Czysty/Zainfekowany/Nieprzeskanowany), `IContentTypeDetector` (magic bytes), `IPdfRenderer` + rejestr `IPdfTemplate<TModel>` (`Kod`, `Nazwa`, `Render(model, opcje)`), `IDocumentEmailComposer`.
  - Agregat `Zalacznik` (`TenantId`, `KluczObiektu` (losowy), `NazwaOryginalna` (sanityzowana, tylko do wyświetlenia), `TypTresci` (wykryty), `Rozmiar`, `Sha256`, `StatusSkanu`, `DodanyPrzez`, `DodanoO`); powiązanie `ZalacznikDokumentu` (dokumentId, rodzaj dokumentu, rola: Skan/Oryginał/Inny).
  - Komendy `DodajZalacznik` (upload), `PowiazZalacznik`, `OdlaczZalacznik`, `UsunZalacznik` (tylko niepowiązany i nie objęty retencją — retencja w 13a), `UstawSzablonPdf` (per tenant: wybrany szablon, logo jako załącznik, stopka), `WyslijFaktureEmailem` (Idempotency-Key; odbiorcy, temat i treść z szablonu z możliwością edycji; załącznik PDF; zapis historii wysyłek); zapytania `PobierzZalacznik` (metadane), `PobierzTrescZalacznika` (strumień), `PodgladPdfFaktury`, `HistoriaWysylek`.
  - `DuplikatFaktury` (z 05a): PDF z oznaczeniem „DUPLIKAT” i datą.
- **Infrastructure:** `FileSystemStorage` (katalog z konfiguracji, ścieżki tylko z klucza — ochrona przed path traversal), `S3FileStorage` (MinIO/S3 — AWSSDK.S3 lub Minio SDK wg ADR-006), szyfrowanie po stronie aplikacji (`EncryptingFileStorage` dekorator: AES-GCM w porcjach z DEK tenanta, nagłówek wersji), `NoOpMalwareScanner` (status `Nieprzeskanowany`, ostrzeżenie w UI; ClamAV w 13a), `MagicBytesDetector` (whitelista: PDF, JPEG, PNG, XML (tylko dla KSeF/JPK), CSV/TXT (import); XLSX niedozwolony w v1; whitelista definiowana per kontekst uploadu), PDF: adapter `QuestPdfRenderer : IPdfRenderer` (QuestPDF Community — decyzja właściciela Q-02/Q-03; typy QuestPDF wyłącznie w `Infrastructure/Pdf/QuestPdf/`), szablony `FakturaStandardowa`, `FakturaKorygujaca`, `Proforma`, `Duplikat`, fonty osadzone z licencją pozwalającą na osadzanie (polskie znaki); e-mail przez `IEmailSender` z outboxa.
- **Api:** `POST /api/v1/zalaczniki` (multipart, streaming, limit rozmiaru z konfiguracji na endpoint, rate limit), `GET /api/v1/zalaczniki/{id}`, `GET /api/v1/zalaczniki/{id}/tresc` (`Content-Disposition: attachment`, `X-Content-Type-Options: nosniff`, `Content-Type` z wykrycia, CSP `sandbox`), `DELETE /api/v1/zalaczniki/{id}`; `POST /api/v1/faktury/{id}/zalaczniki`, `DELETE /api/v1/faktury/{id}/zalaczniki/{zalacznikId}` (analogicznie `/faktury-zakupu/{id}/zalaczniki`, `/dowody/{id}/zalaczniki`); `GET /api/v1/faktury/{id}/pdf?szablon=&duplikat=`, `POST /api/v1/faktury/{id}/wyslij-email`, `GET /api/v1/faktury/{id}/wysylki`; `GET /api/v1/szablony-pdf`, `PUT /api/v1/firma/ustawienia-pdf`.
- **Uprawnienia:** `zalaczniki.odczyt`, `zalaczniki.dodaj`, `zalaczniki.usun`, `faktury.wysylka`, `firma.edycja` (ustawienia PDF).

**Baza i migracje:** `0013_Zalaczniki`: `zalaczniki`, `zalaczniki_powiazania`, `wysylki_dokumentow`, `firma_ustawienia_pdf` (RLS).
**Reguły/niezmienniki:** plik identyfikowany kluczem losowym, nigdy nazwą użytkownika; treść weryfikowana po sygnaturze (rozszerzenie i deklarowany `Content-Type` ignorowane); hash SHA-256 zapisywany przy uploadzie i weryfikowany przy odczycie (wykrycie manipulacji); PDF zatwierdzonej faktury generowany deterministycznie z danych dokumentu (ten sam wynik przy ponownym wygenerowaniu — test); wysyłka tylko dla zatwierdzonych.
**Bezpieczeństwo/THREAT-MODEL:** upload (malware, polyglot files, zip bomb — brak rozpakowywania archiwów, limit rozmiaru, timeout), path traversal, XSS przez serwowane pliki (attachment + nosniff + sandbox), izolacja storage per tenant (prefiks + DEK), e-mail (header injection — walidacja adresów, brak CRLF w temacie), spoofing nadawcy (SPF/DKIM w OPERATIONS).
**Rozszerzalność:** rejestr szablonów PDF, adaptery storage, skaner jako port; biblioteka PDF wymienialna (nowy adapter `IPdfRenderer`).
**Testy:** upload (pliki o złej sygnaturze, za duże, puste, z nazwą `../../x`), szyfrowanie storage (plik w MinIO nieczytelny bez DEK; inny tenant nie odszyfruje), integralność (zmieniony obiekt → błąd odczytu), PDF (golden PDF → porównanie tekstu wyciągniętego lub snapshot modelu renderowania; polskie znaki), e-mail (treść, załącznik, idempotencja), izolacja wszystkich endpointów (w tym treści załącznika), Testcontainers MinIO dla `S3FileStorage`; **test architektury `PdfLibraryIsolationTests`**: żaden typ spoza `MojeKpir.Infrastructure.Pdf.QuestPdf` nie zależy od `QuestPDF.*`, projekty Domain/Application/Api nie referencują pakietu QuestPDF; test kontraktowy `IPdfRenderer` (wspólny zestaw dla każdego adaptera — przy podmianie biblioteki nowy adapter musi go przejść).
**Ryzyka/pytania:** licencja QuestPDF Community zaakceptowana przez właściciela 2026-11-26 (próg przychodu — przegląd przy zmianie modelu dystrybucji, ADR-028); deterministyczność PDF (znaczniki czasu w metadanych PDF — wyłączyć).
**DoD:** jak 3.5; ADR-027/028; THREAT-MODEL „Upload i pliki”.

---

### Etap 06a — KSeF: model FA(3), mapowanie, walidacja XSD, golden files

**Cel:** dwukierunkowe mapowanie domena ↔ FA(3) zgodne z oficjalną schemą, zanim powstanie integracja sieciowa; wykrycie luk w modelu dokumentu.
**Rozmiar:** M. **Zależności:** 05d. **ADR na starcie:** 029 (XML). **Weryfikacja:** V-05 (XSD FA(3), broszura), V-26 (harmonogram obowiązku), V-06 (format numeru KSeF).

**Zakres:**
- `schemas/ksef/FA3/{wersja}/` — oficjalne XSD (+ importowane schemy typów wspólnych), `schemas/SOURCES.md` (URL, data pobrania, SHA-256).
- **Domain:** `NumerKsef` (VO; format i suma kontrolna wg dokumentacji V-06), `XmlZrodlowy` (referencja do niemutowalnego pliku: klucz storage, SHA-256, schema, wersja).
- **Infrastructure (`Ksef/Fa3/`):** klasy wygenerowane z XSD (XmlSchemaClassGenerator; skrypt generacji `scripts/gen/ksef-fa3.sh` w repo, kod wygenerowany commitowany w `Generated/` z wyłączonymi analizatorami dla tego folderu), `Fa3Mapper` (domena → FA(3): nagłówek, Podmiot1/Podmiot2, Fa (pozycje, podsumowania stawek, adnotacje: MPP, OO, zwolnienie, metoda kasowa, samofakturowanie (BACKLOG), korekty, zaliczki, waluta i kurs), płatność, stopka), `Fa3Parser` (FA(3) → `FakturaZakupuDraft`: walidacja XSD, mapowanie, nieznane/nieobsługiwane elementy → lista ostrzeżeń, nie utrata danych — XML źródłowy zawsze przechowywany), `XsdValidator` (cache `XmlSchemaSet`, `XmlReaderSettings` z `DtdProcessing.Prohibit`, `XmlResolver = null` — ochrona XXE, limit rozmiaru).
- **Application:** port `IFa3Serializer` (`Serialize(Faktura) → Result<XmlDocumentBytes>`, `Parse(bytes) → Result<FakturaImportDto>`), komenda `PodgladXmlFa3(fakturaId)`; walidator typu dokumentu `KsefKompletnoscValidator` (rejestr `IDocumentValidator`) — przy zatwierdzaniu faktury sprzedaży sprawdza, czy dane wystarczają do FA(3) (ostrzeżenie/błąd zależnie od ustawienia „wysyłaj do KSeF”).
- **Api:** `GET /api/v1/faktury/{id}/fa3` (podgląd XML, tylko dla zatwierdzonych, `faktury.odczyt`), `POST /api/v1/ksef/walidacja` (walidacja dowolnego XML FA(3) użytkownika — debug/pomoc; limit rozmiaru, rate limit; `ksef.odczyt`).
- **Uprawnienia:** `ksef.odczyt`.

**Baza i migracje:** `0014_KsefModel`: kolumny `numer_ksef`, `xml_zrodlowy_klucz`, `xml_sha256` w `faktury` (jeśli nie istnieją).
**Reguły/niezmienniki:** XML wysyłany = XML zapisany = XML, z którego liczony hash (niemutowalny); każdy wygenerowany XML przechodzi walidację XSD przed zapisem; parser nigdy nie odrzuca faktury zakupowej tylko dlatego, że nie zna elementu (zapisuje i ostrzega).
**Bezpieczeństwo/THREAT-MODEL:** XXE, billion laughs (DTD zabronione), duże pliki (limit), XML jako niezaufane wejście (zakupy z KSeF).
**Rozszerzalność:** mapowanie adnotacji/procedur przez rejestr `IFa3SectionMapper` (nowa adnotacja = nowa klasa).
**Testy (golden files — Verify):** scenariusze: FV krajowa 23/8/5/0/zw/np, MPP, OO, WDT, eksport, waluta obca z kursem, zaliczkowa, końcowa, korekta in minus/in plus, korekta danych nabywcy, proforma (brak XML — błąd); każdy golden walidowany XSD; round-trip (domena → XML → parser → porównanie istotnych pól); parser na przykładach z dokumentacji MF (jeśli licencja dokumentacji pozwala je umieścić w repo — inaczej własne przykłady); testy XXE/DTD/rozmiaru.
**Ryzyka/pytania:** rozbieżności modelu 05a/05b z FA(3) (np. forma korekty) — poprawki modelu w tym etapie (dozwolone, z migracją) i wpis w PROGRESS; wersja schemy w momencie implementacji.
**DoD:** jak 3.5; ADR-029; golden files zielone; ZRODLA.md (V-05, V-26).

---

### Etap 06b — KSeF: uwierzytelnianie, wysyłka, sesje, UPO, retry/dead-letter, wizualizacja

**Cel:** wysyłka faktur sprzedaży do KSeF 2.0 z pełną obsługą sesji, statusów i UPO; środowiska przełączane konfiguracją (SPEC 8.5).
**Rozmiar:** L. **Zależności:** 06a, 02c/02d (szyfrowanie poświadczeń, step-up). **ADR na starcie:** 030. **Weryfikacja:** V-06.
**Decyzja właściciela 2026-11-26 (Q-10):** brak tokenu KSeF do środowiska testowego — zakres obowiązkowy etapu to `FakeKsefGateway` (tryb fake/offline) + klient KSeF 2.0 zbudowany i pokryty testami kontraktowymi na nagranych/dokumentacyjnych odpowiedziach. **Warunkowo** (dopiero po otrzymaniu tokenu od właściciela, może to być osobna sesja `06b-cd`): uruchomienie testów `External` na środowisku testowym MF i poprawki wynikające z rzeczywistych odpowiedzi. Brak tokenu nie blokuje DoD 06b ani kolejnych etapów; `Production` z adapterem fake jest blokowane walidacją konfiguracji.

**Zakres:**
- **Domain (`Ksef/`):** agregat `PolaczenieKsef` (per tenant: środowisko (Test/Demo/Prod — z konfiguracji instancji, tenant wybiera tylko w ramach dozwolonych), metoda uwierzytelnienia (TokenKsef / Certyfikat), poświadczenie (zaszyfrowane DEK; certyfikat + klucz prywatny jako PKCS#12 z hasłem zaszyfrowanym), NIP kontekstu, status (Aktywne/Nieaktywne/Błąd), ostatni test połączenia); agregat `WysylkaKsef` (per faktura: status Oczekuje → WSesji → Przetwarzana → Przyjeta(numer KSeF, data przyjęcia) | Odrzucona(kod, opis) | DeadLetter; liczba prób, następna próba, referencja sesji, referencja elementu); agregat `SesjaKsef` (rodzaj Interaktywna/Wsadowa, referencja, status, otwarta/zamknięta, UPO (klucz storage + hash)).
  - Zdarzenia: `FakturaWyslanaDoKsef`, `FakturaPrzyjetaPrzezKsef` (numer KSeF → konsument w Dokumentach ustawia `NumerKsef`; od 07a konsument KPiR uzupełnia kolumnę), `FakturaOdrzuconaPrzezKsef`, `UpoPobrane`, `WysylkaKsefDeadLetter`.
- **Application:** port `IKsefGateway` (SPEC §6: `Uwierzytelnij`, `OtworzSesje`, `WyslijFakture`, `StatusSesji`, `StatusFaktury`, `ZamknijSesje`, `PobierzUpo`, `PobierzFakture`, `ZapytajOMetadane` (06c)); port `IBackgroundJobs` (pierwszy konsument — wysyłka jednorazowa „teraz”); komendy `SkonfigurujPolaczenieKsef` (step-up), `TestujPolaczenieKsef`, `WyslijDoKsef(fakturaId)` (Idempotency-Key; dozwolone tylko dla zatwierdzonych faktur sprzedaży z XML), `WyslijOczekujaceDoKsef` (wsadowo), `PonowWysylke`, `PobierzUpo`; konsument `FakturaZatwierdzona` → automatyczne zlecenie wysyłki, jeśli ustawienie firmy `Ksef:AutoWysylka`; joby `KsefWysylkaJob` (pobiera oczekujące, grupuje w sesje, wysyła), `KsefStatusJob` (odpytuje statusy z backoffem), oba iterują po tenantach z kontekstem tenanta. Retry: wykładniczy backoff z jitterem dla błędów przejściowych (HTTP 5xx, 429 z `Retry-After`, timeout), brak ponowień dla błędów walidacji (Odrzucona); po N próbach → DeadLetter (widoczny w API, powiadomienie w 12b).
  - Wizualizacja KSeF: szablon PDF `WizualizacjaKsef` (rejestr 05d) z numerem KSeF i kodami QR wg wymagań (V-06; generator QR — biblioteka do ADR-006, np. QRCoder MIT).
- **Infrastructure (`Ksef/Klient/`):** klient KSeF 2.0 (oficjalny lub własny wg ADR-030), szyfrowanie treści faktur zgodnie z wymaganiami API (klucz symetryczny sesji szyfrowany kluczem publicznym MF — szczegóły V-06), obsługa podpisu XAdES dla uwierzytelnienia certyfikatem (jeśli wymagane), `FakeKsefGateway` (deterministyczny symulator stanów do testów i trybu demo), adresy środowisk z konfiguracji (`Ksef:Environments:{Test,Demo,Prod}:BaseUrl`), resilience, limity zapytań (V-06), logi bez treści faktur i tokenów; UPO i XML w `IFileStorage` (niemutowalne — brak operacji usuwania w API).
- **Api:** `GET /api/v1/ksef/polaczenie`, `PUT /api/v1/ksef/polaczenie` (step-up, If-Match), `POST /api/v1/ksef/polaczenie/test`, `POST /api/v1/faktury/{id}/ksef/wyslij` (Idempotency-Key), `POST /api/v1/ksef/wyslij-oczekujace` (Idempotency-Key), `GET /api/v1/ksef/wysylki?status=`, `GET /api/v1/ksef/wysylki/{id}`, `POST /api/v1/ksef/wysylki/{id}/ponow`, `GET /api/v1/ksef/sesje`, `GET /api/v1/ksef/sesje/{id}`, `GET /api/v1/ksef/sesje/{id}/upo` (plik), `GET /api/v1/faktury/{id}/wizualizacja-ksef` (PDF).
- **Uprawnienia:** `ksef.odczyt`, `ksef.wysylka`, `ksef.konfiguracja` [TylkoWlasciciel].

**Baza i migracje:** `0015_KsefWysylka`: `ksef_polaczenia`, `ksef_wysylki`, `ksef_sesje` (RLS; indeksy po statusie i `nastepna_proba`).
**Reguły/niezmienniki:** faktura wysyłana co najwyżej raz z sukcesem (unikalność przyjętego numeru KSeF; idempotencja po stronie systemu przez stan `WysylkaKsef` + sprawdzenie statusu przed ponowieniem — bez dubli w KSeF); po przyjęciu przez KSeF faktura nie może być anulowana (tylko korekta); poświadczenia nigdy nie opuszczają Infrastructure w postaci jawnej i nie są zwracane przez API (tylko metadane: typ, data ważności certyfikatu, odcisk).
**Bezpieczeństwo/THREAT-MODEL:** kradzież tokenu/certyfikatu KSeF (szyfrowanie DEK, step-up przy zmianie, brak w logach), podszycie pod API (TLS, adresy z konfiguracji, pinning opcjonalny — BACKLOG), wysyłka na złe środowisko (środowisko instancji + ostrzeżenie w odpowiedzi API), DoS przez masowe wysyłki (rate limit, kolejka).
**Rozszerzalność:** `IKsefGateway` (prawdziwe API, test, fake — SPEC §6); szablon wizualizacji w rejestrze PDF.
**Testy:** `FakeKsefGateway` w testach integracyjnych: pełny przepływ (zatwierdzenie → wysyłka → status → przyjęcie → numer KSeF na fakturze → UPO), odrzucenie (bez ponowień), błędy przejściowe (backoff, `Retry-After`), dead-letter po N próbach, restart w trakcie (stan odtwarzany, brak dubli), idempotencja endpointów; testy kontraktowe klienta na nagranych odpowiedziach z dokumentacji; test na środowisku testowym MF — kategoria `External` (**warunkowy**: ręcznie, dopiero gdy właściciel dostarczy token testowy, nigdy w CI); izolacja (wysyłki/sesje innego tenanta), authz, audyt (konfiguracja, wysyłka).
**Ryzyka/pytania:** dostępność oficjalnego klienta .NET i jego licencja; zmiany API KSeF; brak tokenu/certyfikatu do środowiska testowego (Q-10, stan na 2026-11-26) — klient prawdziwy niezweryfikowany na żywym API do czasu jego otrzymania (wpis w PROGRESS/BACKLOG).
**DoD:** jak 3.5; ADR-030; THREAT-MODEL „KSeF”; OPERATIONS: konfiguracja środowisk KSeF, procedura w razie awarii KSeF.

---

### Etap 06c — KSeF: pobieranie zakupów, offline24/awaryjny, uzgodnienia

> **Podział (2026-12-24):** 06c-1 pobieranie zakupów (zrobione, ADR-097; trasy pod `/ksef/zakupy`), 06c-2 tryby offline i awaryjny (zrobione, ADR-099; trasy pod `/ksef/offline`), 06c-3 uzgodnienia (zrobione, ADR-101; trasy pod `/ksef/uzgodnienie`).

**Cel:** inkrementalny import faktur zakupowych, tryby offline/awaryjne, rozbieżności KSeF vs księga (SPEC 8.5).
**Rozmiar:** L. **Zależności:** 06b. **Weryfikacja:** V-06 (pobieranie przyrostowe, offline24, tryb awaryjny, certyfikaty offline, QR KOD II, terminy dosłania).

**Zakres:**
- **Domain:** `ImportKsef` (per tenant: znacznik postępu/kontynuacji (high-water mark wg mechanizmu API), ostatnie uruchomienie, status), `FakturaKsefMetadane` (numer KSeF, NIP sprzedawcy, data, kwoty, hash, status pobrania: Wykryta/Pobrana/Zaimportowana/Pominieta); tryby: `TrybWystawiania` (Online, Offline24, Offline (niedostępność), Awaryjny) — faktura wystawiona offline ma kody QR (KOD I/KOD II wg V-06) i termin dosłania; maszyna stanów `FakturaOffline` (Wystawiona → Oczekuje na dosłanie → Wysłana → Przyjęta | Przeterminowana (alarm)).
- **Application:** komendy `UruchomImportKsef` (ręcznie, Idempotency-Key), `ZaimportujFaktureKsef(numerKsef)` (tworzy szkic `Faktura` zakupu ze źródłem `Ksef`, XML źródłowy w storage, kontrahent dopasowany po NIP albo utworzony jako szkic do zatwierdzenia), `PominFaktureKsef` (z uzasadnieniem), `WystawFaktureOffline` (z certyfikatem offline — klucz w `PolaczenieKsef`), `WlaczTrybAwaryjny/WylaczTrybAwaryjny` (komunikat MF jako podstawa — pole uzasadnienia); job `KsefImportJob` (cyklicznie per tenant, kontynuacja od znacznika, stronicowanie, limit), `KsefOfflineDoslanieJob` (wysyła oczekujące offline, alarmuje przed terminem). Zapytania `ListaFakturKsefDoImportu`, `UzgodnienieKsef(okres)` — porównanie: faktury w KSeF (sprzedaż i zakup) ↔ dokumenty w systemie (stan: brak w systemie, w systemie bez numeru KSeF, różnica kwot, nie zaksięgowane — status księgowania dostępny od 07a; do tego czasu kolumna „zaksięgowano” pusta).
- **Infrastructure:** wywołania API metadanych/pobierania (V-06), deduplikacja po numerze KSeF (unikalny indeks z 05c), generator QR (KOD I/II), podpis kodu offline certyfikatem (V-06).
- **Api:** `POST /api/v1/ksef/import` (Idempotency-Key), `GET /api/v1/ksef/import/status`, `GET /api/v1/ksef/faktury-do-importu?status=`, `POST /api/v1/ksef/faktury-do-importu/{numerKsef}/importuj`, `POST /api/v1/ksef/faktury-do-importu/{numerKsef}/pomin`, `POST /api/v1/faktury/{id}/ksef/wystaw-offline`, `GET /api/v1/ksef/offline?status=`, `POST /api/v1/ksef/tryb-awaryjny` (step-up), `DELETE /api/v1/ksef/tryb-awaryjny`, `GET /api/v1/ksef/uzgodnienie?okres=`.
- **Uprawnienia:** `ksef.import`, `ksef.wysylka`, `ksef.konfiguracja` (tryb awaryjny), `ksef.odczyt`.

**Baza i migracje:** `0016_KsefImport`: `ksef_importy`, `ksef_faktury_metadane`, `ksef_offline` (RLS).
**Reguły/niezmienniki:** ta sama faktura KSeF zaimportowana najwyżej raz; XML zakupowy przechowywany niezmieniony; faktura offline musi zostać dosłana w terminie (z reguł) — alarm przed upływem; tryb awaryjny tylko z uzasadnieniem i audytem.
**Bezpieczeństwo/THREAT-MODEL:** XML od kontrahentów jako niezaufany (XXE — 06a), masowy import (limity, stronicowanie), fałszywy tryb awaryjny (step-up + audyt).
**Rozszerzalność:** reguły dopasowania kontrahenta do NIP jako rejestr; uzgodnienia jako definicja raportu (rejestr w 12a podłączy je bez zmian).
**Testy:** import przyrostowy z kontynuacją (Fake: 3 strony, przerwanie po 2 → wznowienie bez dubli), deduplikacja, tworzenie kontrahenta, offline (termin, przeterminowanie → alarm z FakeTimeProvider), uzgodnienia (każdy rodzaj rozbieżności), izolacja (import jednego tenanta nie tworzy danych w innym), authz, audyt.
**Ryzyka/pytania:** szczegóły trybów offline i awaryjnego mogą się zmieniać (V-06); czy właściciel chce automatycznego importu (domyślnie: job co N minut, konfigurowalny per tenant).
**DoD:** jak 3.5; THREAT-MODEL zaktualizowany.

---

### Etap 07a — KPiR: wpisy, bufor, okresy, auto-księgowanie, storno

> **Aktualizacja 2026-12-15 (V-01, V-02, V-18 zweryfikowane):** szczegółowy podział 07a–07c (07a-0 dane wzoru, 07a-1 rdzeń księgi niezależny od faktur, 07a-2 auto-księgowanie, 07b-1 ewidencje towarzyszące, 07b-2 spis i zamknięcia, 07c JPK_PKPIR **roczny + na żądanie**) — `docs/ANALIZA-KPIR-2026.md` §8. Ma pierwszeństwo przed opisem poniżej tam, gdzie się różni (m.in. JPK_PKPIR nie jest miesięczny; wzór ma 19 kolumn; numeracja K_n JPK ≠ numery kolumn wzoru 2026).

**Cel:** rdzeń księgi wg wzoru obowiązującego od 2026 r. (SPEC 8.6).
**Rozmiar:** L. **Zależności:** 06c (numer KSeF), 05c. **ADR na starcie:** 031. **Weryfikacja:** **V-01 (obowiązkowo przed kodem)** — pełna lista kolumn wzoru, opisy, zasady wypełniania, kolumna numeru KSeF i identyfikatora kontrahenta.

**Zakres:**
- **Domain (`Kpir/`):**
  - `WzorKpir` (dane: wersja, `ObowiazujeOd/Do`, lista `KolumnaKpir` (kod, numer kolumny, nazwa, rodzaj: Data/Tekst/Kwota/Identyfikator, czy sumowana, grupa: Przychód/Koszt/Inne)) — ładowany jako reguła (03a, klucz `kpir.wzor`), **nie** jako kod; wzór 2026 zweryfikowany V-01.
  - Agregat `WpisKpir`: `Status` (Roboczy — bufor, Zaksiegowany), `Lp?` (ciągła w roku, nadawana przy księgowaniu — mechanizm jak numeracja 05a), `DataZdarzenia`, `NumerDowodu`, `NumerKsef?`, kontrahent (migawka: nazwa, adres, identyfikator), `OpisZdarzenia`, `Kwoty` (słownik kod kolumny → `Money` PLN), `Uwagi`, `DokumentZrodlowyId?` + typ, `Rodzaj` (Zwykly, Storno, Korekta, Amortyzacja (10a), Remanent? (wg wzoru), Inny), `StornowanyWpisId?`, `OkresId`; niezmienniki: zaksięgowany wpis niemodyfikowalny; kwoty w kolumnach zgodnych z grupą (np. przychód tylko w kolumnach przychodu); wpis w okresie zamkniętym niedozwolony.
  - Agregat `OkresKpir` (miesiąc): `Otwarty`, `Zamkniety`, `Zablokowany` (np. po wysłaniu JPK/deklaracji — blokada twarda); `Odblokuj(uzasadnienie, kto)` tylko z `Zamkniety` (z `Zablokowany` wyłącznie przez Owner + step-up i z ostrzeżeniem o konieczności korekty JPK); zdarzenia `OkresZamkniety`, `OkresOdblokowany`, `OkresZablokowany`. Rok `RokKpir` (otwarcie roku: przeniesienie Lp na 1, remanent początkowy — 07b).
  - `IPostingRule` (kontrakt z 05a) — implementacje per typ dokumentu: FV → kolumna przychodu ze sprzedaży (netto), FZ → zakup towarów / koszty uboczne / pozostałe wydatki wg `KategoriaKosztu.DomyslnaKolumna` i ustawień, korekty → wpis korygujący, dowody → wg definicji typu; reguły zwracają `PropozycjaWpisu` (może być kilka wpisów z jednego dokumentu) — wynik do bufora.
  - Domain service `KsiegowanieDokumentu` (stosuje regułę, kontroluje okres, migawkuje kontrahenta i numer KSeF).
- **Application:** konsumenci `DokumentZatwierdzony v1` → wpis(y) w buforze (lub od razu w księdze, jeśli ustawienie firmy `Kpir:KsiegujBezBufora`) — idempotentnie (inbox + unikalność `(dokument_id, regula)`); konsument `FakturaPrzyjetaPrzezKsef` → uzupełnienie numeru KSeF w wpisie roboczym (w zaksięgowanym — wpis korygujący danych lub, jeśli wzór dopuszcza, adnotacja — rozstrzygnąć po V-01); komendy `UtworzWpisReczny`, `ZmienWpisRoboczy` (ręczna korekta kolumn — tylko bufor), `UsunWpisRoboczy`, `ZaksiegujWpisy(ids | okres)` (przeniesienie bufor → księga, nadanie Lp), `StornujWpis(id, data, uzasadnienie)` (nowy wpis z kwotami przeciwnymi), `KorygujWpis(id, noweKwoty)` (storno + nowy wpis), `ZamknijOkres`, `OdblokujOkres` (step-up), `ZablokujOkres`; zapytania `ListaWpisow(okres, status, filtr)`, `PobierzWpis`, `PodsumowanieOkresu` (sumy kolumn miesiąc i narastająco — kontrakt `IKpirQueries` dla PIT/ZUS), `StatusOkresow(rok)`. Strażnik `IUstawienieFirmyGuard` „okres zamknięty” (03b) i `IDocumentValidator` „okres zamknięty” (05a) — nowe klasy w module KPiR. Konsument `DokumentZaksiegowany` → status dokumentu.
- **Api:** `GET /api/v1/kpir/wzor?naDzien=`, `GET /api/v1/kpir/wpisy?okres=&status=&q=&cursor=`, `POST /api/v1/kpir/wpisy` (ręczny, Idempotency-Key), `GET /api/v1/kpir/wpisy/{id}`, `PUT /api/v1/kpir/wpisy/{id}` (tylko roboczy, If-Match), `DELETE /api/v1/kpir/wpisy/{id}` (tylko roboczy), `POST /api/v1/kpir/wpisy/zaksieguj` (lista ID lub okres), `POST /api/v1/kpir/wpisy/{id}/storno`, `POST /api/v1/kpir/wpisy/{id}/korekta`, `GET /api/v1/kpir/okresy?rok=`, `POST /api/v1/kpir/okresy/{okres}/zamknij`, `POST /api/v1/kpir/okresy/{okres}/odblokuj` (step-up), `POST /api/v1/kpir/okresy/{okres}/zablokuj`, `GET /api/v1/kpir/podsumowanie?okres=`.
- **Uprawnienia:** `kpir.odczyt`, `kpir.edycja` (bufor), `kpir.ksieguj`, `kpir.storno`, `kpir.okresy`, `kpir.odblokuj` [TylkoWlasciciel], `import.stan-otwarcia`.
- **Import stanu otwarcia (przeniesiony z dawnego 13c — decyzja właściciela 2026-11-26, Q-12; import z innych programów odłożony do BACKLOG):** mechanizm `SesjaImportu` (cel, plik CSV z 05d, wykryte kolumny + próbka, mapowanie kolumna → pole (transformacje: format daty, separator dziesiętny, kodowanie UTF-8/Windows-1250), wynik walidacji per wiersz, status Wgrany → Zmapowany → Zwalidowany → Zatwierdzony | Anulowany) i rejestr `IImportTarget` (pola docelowe z metadanymi, walidacja wiersza, wykonanie przez **istniejące komendy** — te same reguły i audyt). Cele w 07a: `StanPoczatkowy` (03b, wynik w statusie Roboczy) i sumy KPiR narastająco do dnia rozpoczęcia ewidencji. Kolejne cele dokładają moduły jako nowe klasy (OCP): 07b — pozycje spisu z natury (remanent początkowy), 10a — środki trwałe z dotychczasowym umorzeniem, 11a — otwarte rozrachunki. Bez profili mapowań innych programów (BACKLOG). Komendy `UtworzSesjeImportu`, `UstawMapowanie`, `WalidujImport` (dry-run), `ZatwierdzImport` (porcjami, idempotentnie per wiersz), `AnulujImport`; zapytania `PodgladImportu`, `BledyImportu`, `ListaCelowImportu`. Api: `POST /api/v1/importy` (plik lub ID załącznika), `GET /api/v1/importy/{id}`, `PUT /api/v1/importy/{id}/mapowanie` (If-Match), `POST /api/v1/importy/{id}/waliduj`, `GET /api/v1/importy/{id}/bledy`, `POST /api/v1/importy/{id}/zatwierdz` (Idempotency-Key), `POST /api/v1/importy/{id}/anuluj`, `GET /api/v1/importy/cele`. Uprawnienie `import.stan-otwarcia` + uprawnienie modułu docelowego. Jeżeli etap przekroczy sesję, import stanu otwarcia jest pierwszym kandydatem do kontynuacji `07a-cd`.

**Baza i migracje:** `0017_Kpir` (+ `sesje_importu`, `import_wiersze` — RLS): `kpir_wpisy` (kolumny stałe + `kwoty jsonb` lub tabela `kpir_wpisy_kwoty(wpis_id, kolumna, kwota)` — rekomendacja: tabela kwot dla raportów SQL i sum), `kpir_okresy`, `kpir_lp_liczniki`; indeksy `(tenant_id, rok, lp)` unikalny, `(tenant_id, dokument_id)`; trigger blokujący UPDATE/DELETE wierszy ze statusem `zaksiegowany` (defense-in-depth poza domeną; zaksięgowany wpis jest finalny — jedyna dozwolona zmiana to przejście `roboczy → zaksiegowany`).
**Reguły/niezmienniki:** append-only po zaksięgowaniu (domena + trigger); Lp ciągła bez luk w roku; storno dokładnie odwraca kwoty; brak wpisów w okresie zamkniętym; każdy wpis zaksięgowany ma dowód (dokument lub dowód wewnętrzny) albo uzasadnienie (wpisy techniczne np. remanent wg wzoru).
**Bezpieczeństwo/THREAT-MODEL:** Tampering (append-only w bazie), Repudiation (audyt każdego księgowania/storna/odblokowania), Elevation (odblokowanie tylko Owner + step-up).
**Rozszerzalność:** wzór jako dane (nowy wzór = nowy rekord reguły + test); `IPostingRule` per typ dokumentu (nowy typ = nowa reguła); strażnicy okresów jako rejestry.
**Testy:** domena (TDD): reguły księgowania dla każdego typu (FV, FVK, FZAL, FROZ, FZ, RACH, PAR, DW, NOTA, WB, UZ, UD), storno/korekta (FsCheck: suma po stornie = 0), Lp (równoległe księgowanie → ciągłość), okresy (przejścia, odblokowanie); integracyjne: zdarzenie z Dokumentów → wpis w buforze (idempotencja przy podwójnym dostarczeniu), trigger append-only (UPDATE jako app → błąd), zamknięty okres blokuje zatwierdzenie dokumentu i zmianę ustawień firmy; izolacja wszystkich endpointów; audyt; import stanu otwarcia: kreator end-to-end dla obu celów, błędy wierszy, idempotencja zatwierdzenia, kodowania (UTF-8, Windows-1250), CSV injection/rozmiar/liczba wierszy, import nigdy nie omija walidacji domenowej.
**Ryzyka/pytania:** szczegóły wzoru 2026 (V-01) mogą wymusić zmianę modelu kolumn — dlatego kolumny jako dane; aktualizacja numeru KSeF w już zaksięgowanym wpisie (rozstrzygnięcie po V-01, zapis w ADR-031).
**DoD:** jak 3.5; ADR-031; ZRODLA.md V-01.

---

### Etap 07b — KPiR: zamknięcia, spis z natury/remanent, metody ujęcia kosztów, uznawalność kosztów, wydruk/eksport

**Cel:** domknięcie SPEC 8.6 (poza JPK).
**Rozmiar:** L. **Zależności:** 07a. **Weryfikacja:** V-17 (memoriał/uproszczona), V-18 (spis z natury), V-01 (wydruk wg wzoru).

**Zakres:**
- **Domain:**
  - Zamknięcie miesiąca — lista kontroli (`IKontrolaZamknieciaOkresu` rejestr): bufor pusty, dokumenty zatwierdzone a niezaksięgowane, ciągłość Lp, dokumenty bez załącznika (ostrzeżenie), KSeF rozbieżności (06c), wynik: blokujące/ostrzeżenia; zamknięcie z ostrzeżeniami wymaga potwierdzenia.
  - Zamknięcie roku: wymaga zamkniętych 12 miesięcy, spisu z natury na koniec roku (lub oświadczenia o braku), przeniesienia remanentu końcowego jako początkowego roku następnego; zdarzenie `RokKpirZamkniety`.
  - Agregat `SpisZNatury` (data, przyczyna (koniec roku, rozpoczęcie działalności, zmiana wspólnika/likwidacja, inna), pozycje (nazwa, jm, ilość, cena, wartość — wycena wg metody), suma, osoby sporządzające, status Roboczy/Zatwierdzony); remanent początkowy/końcowy jako wynik spisu powiązany z rokiem (wpływa na dochód w 09b — różnica remanentów).
  - Metody ujęcia kosztów: strategia `IMetodaUjeciaKosztow` (Memoriałowa, Uproszczona) — wyznacza okres ujęcia kosztu w KPiR na podstawie dokumentu (data wystawienia/otrzymania, okres, którego dotyczy) — wg V-17; ustawienie firmy z 03b.
  - Uznawalność kosztów: `IKosztUznawalnySpecification` (rejestr specyfikacji): wynik per pozycja dokumentu = uznawalny w X% + uzasadnienie (np. ręczne wyłączenie, limity samochodowe (dokłada 10b), płatność gotówkowa powyżej limitu (dokłada 11a), reprezentacja (kategoria)); niepodatkowe części trafiają do raportów, nie do kolumn kosztowych (wg V-17/V-01).
- **Application:** komendy `ZamknijMiesiac` (z wynikiem kontroli), `ZamknijRok`, `UtworzSpisZNatury`, `ZmienSpis`, `ZatwierdzSpis`, `ImportujPozycjeSpisu` (CSV), `UstawUznawalnoscKosztu(dokumentId, pozycja, procent, uzasadnienie)`; zapytania `KontrolaZamkniecia(okres)`, `PobierzSpis`, `ListaSpisow`, `EksportKsiegi(okres|rok, format)`.
- **Infrastructure:** szablon PDF `KsiegaPrzychodowIRozchodow` (układ kolumn wg wzoru V-01, orientacja pozioma, sumy strony/miesiąca/narastająco wg zasad wzoru), eksport CSV (kolumny wzoru, UTF-8 z BOM dla Excela, separator `;`), `SpisZNatury` PDF.
- **Api:** `GET /api/v1/kpir/okresy/{okres}/kontrola`, `POST /api/v1/kpir/lata/{rok}/zamknij`, `GET|POST /api/v1/kpir/spisy-z-natury`, `GET|PUT /api/v1/kpir/spisy-z-natury/{id}`, `POST /api/v1/kpir/spisy-z-natury/{id}/zatwierdz`, `POST /api/v1/kpir/spisy-z-natury/{id}/import`, `GET /api/v1/kpir/spisy-z-natury/{id}/pdf`, `GET /api/v1/kpir/eksport?okres=&rok=&format=pdf|csv`, `PUT /api/v1/dokumenty/{id}/uznawalnosc` (pozycje).
- **Uprawnienia:** `kpir.okresy`, `kpir.spis`, `kpir.eksport`, `kpir.edycja`.

**Baza i migracje:** `0018_KpirZamkniecia`: `kpir_lata`, `spisy_z_natury`, `spis_pozycje`, `uznawalnosc_kosztow` (RLS).
**Reguły/niezmienniki:** rok zamykany tylko po 12 miesiącach i spisie; spis zatwierdzony niemodyfikowalny (korekta = nowy spis z odwołaniem); wydruk odzwierciedla dokładnie zaksięgowane wpisy (bez bufora).
**Bezpieczeństwo/THREAT-MODEL:** eksport danych (uprawnienie, audyt eksportu), CSV injection (prefiks `'` dla komórek zaczynających się od `=`, `+`, `-`, `@` — z zachowaniem liczb ujemnych w kolumnach kwot jako liczby).
**Rozszerzalność:** rejestry kontroli zamknięcia, metod ujęcia kosztów, specyfikacji uznawalności; cel importu stanu otwarcia `PozycjeSpisuZNaturyImportTarget` (remanent początkowy) jako nowa klasa `IImportTarget` (07a).
**Testy:** domena (metody ujęcia — przykłady z V-17; spis i remanent; kontrole), integracyjne (zamknięcie miesiąca/roku pełny scenariusz roku na danych syntetycznych), PDF/CSV snapshot (Verify), CSV injection, izolacja, audyt.
**DoD:** jak 3.5.

---

### Etap 07c — JPK_PKPIR

**Cel:** generowanie, walidacja XSD i archiwizacja JPK_PKPIR (SPEC 8.6).
**Rozmiar:** M. **Zależności:** 07b. **Weryfikacja:** V-02. Wysyłka do MF jest w v1 (decyzja właściciela 2026-11-26, Q-01), ale realizuje ją osobny etap **07d**; tu: generacja + walidacja + archiwizacja + ręczne oznaczenie wysłania (pozostaje w v1 jako tryb awaryjny, gdy bramka MF jest niedostępna lub plik wysłano innym kanałem).

**Zakres:**
- `schemas/jpk/PKPIR/{wersja}/` + SOURCES.md.
- **Domain (`Jpk/`):** agregat `PlikJpk` (wspólny dla wszystkich rodzin JPK: rodzaj (PKPIR, V7M, V7K, ST, EWP), wersja schemy, okres, cel złożenia (złożenie/korekta, numer korekty), status (Wygenerowany → Zatwierdzony do wysyłki → Wysłany (z numerem referencyjnym/UPO wprowadzonym przez użytkownika) | Zastąpiony; 07d dokłada stany wysyłki elektronicznej przez osobny agregat `WysylkaJpk`, bez zmiany tego cyklu), klucz pliku w storage, SHA-256, kto/kiedy); niezmiennik: plik niemutowalny; korekta = nowy plik z celem korekty.
- **Application:** `IJpkGenerator` (rejestr per rodzaj — **pierwszy konsument**: PKPIR); komendy `GenerujJpkPkpir(okres|rok, cel)`, `ZatwierdzJpk`, `OznaczJpkJakoWyslany(numerReferencyjny, upoZalacznikId?)`; zapytania `ListaPlikowJpk`, `PobierzPlikJpk` (plik), `WalidujPlikJpk`. Po oznaczeniu jako wysłany → `ZablokujOkres` (07a).
- **Infrastructure:** klasy z XSD (XmlSchemaClassGenerator — jak 06a), mapper KPiR → JPK_PKPIR (nagłówek z danymi firmy, wiersze, sumy kontrolne, spis z natury jeśli w strukturze), walidacja XSD, zapis w storage.
- **Api:** `POST /api/v1/jpk/pkpir` (Idempotency-Key), `GET /api/v1/jpk?rodzaj=&okres=`, `GET /api/v1/jpk/{id}`, `GET /api/v1/jpk/{id}/plik`, `POST /api/v1/jpk/{id}/zatwierdz`, `POST /api/v1/jpk/{id}/oznacz-wyslany`.
- **Uprawnienia:** `jpk.odczyt`, `jpk.generuj`, `jpk.zatwierdz`.

**Baza i migracje:** `0019_Jpk`: `pliki_jpk` (RLS).
**Reguły/niezmienniki:** generacja tylko z zamkniętych okresów; plik zawsze zgodny z XSD (inaczej błąd, brak zapisu); sumy kontrolne zgodne z sumami KPiR (test).
**Bezpieczeństwo/THREAT-MODEL:** integralność archiwum (hash, brak usuwania), eksport danych (audyt).
**Rozszerzalność:** `IJpkGenerator` rejestr (V7, ST, EWP dochodzą jako nowe klasy).
**Testy:** golden files (Verify) dla scenariuszy: miesiąc typowy, korekty/storno, rok ze spisem, pusta księga; walidacja XSD każdego golden; zgodność sum z `PodsumowanieOkresu`; izolacja, authz, audyt.
**DoD:** jak 3.5; ZRODLA.md V-02.

---

### Etap 07d — Wysyłka JPK do MF: `IJpkGateway`, bramka MF, autoryzacja, UPO, statusy

**Cel:** elektroniczna wysyłka plików JPK do MF w v1 (decyzja właściciela 2026-11-26, Q-01): JPK_PKPIR (pierwszy konsument), JPK_V7 (08b), JPK_ST (10c), później JPK_EWP (16b) — bez zmian w tym etapie przy dokładaniu kolejnych rodzajów.
**Rozmiar:** L. **Zależności:** 07c (`PlikJpk`), 02c (szyfrowanie DEK), 02d (step-up), 05d (`IFileStorage`), 01c (outbox, joby). **ADR na starcie:** 045. **Weryfikacja:** **V-28** (API bramki MF, autoryzacja, szyfrowanie, UPO — BACKLOG P-03), V-02/V-04 (tryb przesyłania poszczególnych rodzajów).
**Uzasadnienie osobnego etapu (zamiast rozszerzenia 07c):** wysyłka to osobna integracja sieciowa o złożoności porównywalnej z 06b (podpis/autoryzacja, szyfrowanie z kluczem publicznym MF, wieloetapowy protokół, odpytywanie statusów, UPO, retry/dead-letter, poświadczenia per tenant). Dołożenie jej do 07c (M) dałoby etap > L; rozdzielenie pozwala domknąć generację (07c) niezależnie od dostępności dokumentacji i środowiska testowego MF. Port jest niezależny od rodzaju JPK, więc 08b/10c/16b tylko korzystają z gotowego mechanizmu.

**Zakres:**
- **Domain (`Jpk/Wysylka/`):** agregat `WysylkaJpk` (per `PlikJpk`: status Oczekuje → Zainicjowana → Przeslana → Przetwarzana → Przyjeta(UPO: numer referencyjny, data, klucz pliku UPO + SHA-256) | Odrzucona(kod, opis) | DeadLetter; liczba prób, następna próba, środowisko, sposób autoryzacji, kto zlecił); agregat `PolaczenieBramkiJpk` (per tenant: sposób autoryzacji wg V-28 (np. podpis kwalifikowany/certyfikat, dane autoryzujące), poświadczenia zaszyfrowane DEK, status, ostatni test). Zdarzenia `JpkWyslany`, `JpkPrzyjety` (konsument 07c → `PlikJpk` = Wysłany z UPO i blokada okresu jak przy ręcznym oznaczeniu), `JpkOdrzucony`, `WysylkaJpkDeadLetter` (→ powiadomienia 12b).
- **Application:** port **`IJpkGateway`** (`Zainicjuj(plik, autoryzacja)`, `Przeslij`, `Zakoncz`, `Status(numerReferencyjny)`, `PobierzUpo`) — niezależny od rodzaju JPK; port `IJpkSigner`/`IDaneAutoryzujaceProvider` (wg V-28); komendy `SkonfigurujBramkeJpk` (step-up), `TestujBramkeJpk`, `WyslijJpk(plikId)` (Idempotency-Key, step-up; tylko dla `PlikJpk` Zatwierdzony do wysyłki, zgodny z XSD), `PonowWysylkeJpk`, `PobierzUpoJpk`; job `JpkStatusJob` (odpytywanie z backoffem, iteracja po tenantach z kontekstem); retry tylko dla błędów przejściowych, odrzucenie merytoryczne bez ponowień; po N próbach → DeadLetter.
- **Infrastructure (`Jpk/Bramka/`):** `FakeJpkGateway` (deterministyczny symulator: przyjęcie, odrzucenie, błędy przejściowe, opóźnione UPO — testy, CI, tryb demo); `MfJpkGateway` (klient HTTP bramki MF wg V-28: dokument inicjujący, kompresja + szyfrowanie symetryczne z kluczem szyfrowanym kluczem publicznym MF, upload, zakończenie, status, UPO; adresy środowisk `Jpk:Bramka:Environments:{Test,Prod}:BaseUrl`; resilience ADR-024; logi bez treści plików i poświadczeń); UPO i wysłany (zaszyfrowany) pakiet w `IFileStorage`, niemutowalne. Wybór adaptera konfiguracją (`Jpk:Bramka:Provider` = `Fake`/`Mf`; `Production` wymaga `Mf`).
- **Api:** `GET /api/v1/jpk/bramka`, `PUT /api/v1/jpk/bramka` (step-up, If-Match), `POST /api/v1/jpk/bramka/test`, `POST /api/v1/jpk/{id}/wyslij` (Idempotency-Key, step-up), `GET /api/v1/jpk/{id}/wysylki`, `GET /api/v1/jpk/wysylki?status=`, `GET /api/v1/jpk/wysylki/{id}`, `POST /api/v1/jpk/wysylki/{id}/ponow`, `GET /api/v1/jpk/wysylki/{id}/upo` (plik).
- **Uprawnienia:** `jpk.wyslij`, `jpk.wysylki-odczyt`, `jpk.bramka-konfiguruj` [TylkoWlasciciel] (nazwy wg ADR-016).

**Baza i migracje:** `0019b_JpkWysylka`: `jpk_wysylki`, `jpk_bramka_polaczenia` (RLS; indeksy po statusie i `nastepna_proba`).
**Reguły/niezmienniki:** wysyłany plik = zarchiwizowany plik (ten sam SHA-256); plik przyjęty co najwyżej raz (sprawdzenie statusu przed ponowieniem — brak dubli w MF); korekta = nowy `PlikJpk` z celem korekty i nowa wysyłka; poświadczenia nigdy nie wracają przez API (tylko metadane); środowisko instancji (Test/Prod) widoczne w odpowiedzi i UI.
**Bezpieczeństwo/THREAT-MODEL:** kradzież poświadczeń/danych autoryzujących (DEK, step-up, brak w logach), wysyłka na złe środowisko, podszycie pod bramkę (TLS, adresy z konfiguracji), repudiation (audyt + UPO), DoS (kolejka, rate limit).
**Rozszerzalność:** `IJpkGateway` (fake, MF; przyszłe zmiany API = nowy adapter); nowy rodzaj JPK nie wymaga zmian w 07d.
**Testy:** `FakeJpkGateway` end-to-end (zatwierdzenie → wysyłka → status → UPO → `PlikJpk` Wysłany → blokada okresu), odrzucenie, błędy przejściowe i backoff, dead-letter, restart w trakcie (brak dubli), idempotencja; testy kontraktowe `MfJpkGateway` na nagranych/przykładowych odpowiedziach z dokumentacji (V-28); test na środowisku testowym MF w kategorii `External` (ręcznie, nigdy w CI, warunkowo — jeśli środowisko i dane testowe są dostępne); izolacja, authz, audyt.
**Ryzyka/pytania:** aktualność i dostępność specyfikacji bramki oraz środowiska testowego (V-28); sposób autoryzacji może wymagać podpisu kwalifikowanego, którego aplikacja nie może złożyć bez udziału użytkownika (wtedy: podpis zewnętrzny + upload podpisanego dokumentu inicjującego — wariant do opisania w ADR-045).
**DoD:** jak 3.5; ADR-045; ZRODLA.md V-28; THREAT-MODEL „Wysyłka JPK”; OPERATIONS: konfiguracja bramki, procedura przy niedostępności MF (tryb awaryjny z 07c).

---

### Etap 08a — VAT: ewidencje, odliczenia, kasowy VAT, korekty, rozliczenie, limit zwolnienia

**Cel:** SPEC 8.7 poza plikiem JPK.
**Rozmiar:** L. **Zależności:** 07a (okresy, dokumenty zaksięgowane — VAT ma własne okresy zależne od ustawień M/K), 05c. **ADR na starcie:** 032. **Weryfikacja:** V-07 (kasowy VAT, korekty, limit zwolnienia, zasady odliczeń 50%).

**Zakres:**
- **Domain (`Vat/`):** `ZapisVat` (agregat per dokument × okres ujęcia: rejestr Sprzedaz/Zakup, okres VAT, podstawa i podatek per stawka, oznaczenia (GTU, procedury, typ dokumentu dla JPK — jako zbiory kodów), procent odliczenia, kwota odliczenia, dokument źródłowy, kontrahent (migawka: NIP/identyfikator, nazwa, kraj), numer KSeF, status (Oczekujacy — np. kasowy VAT przed zapłatą, Ujety, Skorygowany)); `RozliczenieVat` (agregat per okres VAT: VAT należny, naliczony (bieżący, z przeniesienia, korekty), nadwyżka z poprzedniego okresu, kwota do wpłaty / do zwrotu / do przeniesienia, wybór zwrotu (termin — z reguł) vs przeniesienia, wersja (korekta deklaracji = nowa wersja), status Robocze/Zatwierdzone/Zablokowane); `MonitorLimituZwolnienia` (sprzedaż narastająco w roku vs limit z reguł, z proporcją dla rozpoczynających działalność wg V-07; progi ostrzeżeń konfigurowalne, np. 80/90/100%).
  - Strategia `IOkresUjeciaVat` (rejestr): zasada ogólna, kasowy VAT (należny po zapłacie, naliczony po zapłacie wg V-07), WNT/import usług (samonaliczenie: należny i naliczony), korekty (in minus/in plus wg V-07).
  - `IProcentOdliczeniaProvider` (rejestr): domyślnie z pozycji dokumentu (05c); 10b dokłada dostawcę z pojazdów.
- **Application:** konsumenci `DokumentZatwierdzony` → `ZapisVat` (lub `Oczekujacy` przy kasowym), `DokumentZaplacony` → ujęcie zapisów kasowych, `KorektaZatwierdzona` → zapis korygujący; komendy `PrzeliczRozliczenieVat(okres)`, `ZatwierdzRozliczenieVat` (If-Match), `UstawDyspozycjeNadwyzki(zwrot|przeniesienie, termin)`, `KorygujRozliczenieVat(okres)` (nowa wersja), `ZmienOznaczeniaJpk(zapisId, gtu, procedury)` (tylko dla niezablokowanych okresów); zapytania `EwidencjaSprzedazy(okres)`, `EwidencjaZakupow(okres)`, `PobierzRozliczenieVat(okres)`, `StanLimituZwolnienia(rok)`; zdarzenia `LimitZwolnieniaVatZblizaSie`, `LimitZwolnieniaVatPrzekroczony` (→ powiadomienia 12b), `RozliczenieVatZatwierdzone`.
- **Api:** `GET /api/v1/vat/ewidencja-sprzedazy?okres=`, `GET /api/v1/vat/ewidencja-zakupow?okres=`, `GET /api/v1/vat/zapisy/{id}`, `PATCH /api/v1/vat/zapisy/{id}/oznaczenia` (If-Match), `GET /api/v1/vat/rozliczenia?rok=`, `GET /api/v1/vat/rozliczenia/{okres}`, `POST /api/v1/vat/rozliczenia/{okres}/przelicz`, `POST /api/v1/vat/rozliczenia/{okres}/zatwierdz`, `POST /api/v1/vat/rozliczenia/{okres}/korekta`, `PUT /api/v1/vat/rozliczenia/{okres}/nadwyzka`, `GET /api/v1/vat/limit-zwolnienia?rok=`.
- **Uprawnienia:** `vat.odczyt`, `vat.edycja`, `vat.zatwierdz`.

**Baza i migracje:** `0020_Vat`: `vat_zapisy`, `vat_zapisy_stawki`, `vat_rozliczenia` (wersje), `vat_monitor_limitu` (RLS).
**Reguły/niezmienniki:** każdy zapis VAT ma dokument źródłowy; suma ewidencji = rozliczenie; zatwierdzone rozliczenie niemodyfikowalne (korekta = nowa wersja); odliczenie 50% wyliczane z zaokrągleniem wg polityki; podmiot zwolniony nie generuje VAT należnego (ale monitoruje limit); przekroczenie limitu → zdarzenie i blokada wystawiania faktur „zw” po dacie przekroczenia (ostrzeżenie, decyzja użytkownika — zapis do BACKLOG jeśli przepisy wymagają automatyki).
**Bezpieczeństwo/THREAT-MODEL:** integralność rozliczeń (wersjonowanie + audyt), ręczne oznaczenia JPK (audyt).
**Rozszerzalność:** rejestry strategii okresu ujęcia i procentu odliczenia; nowe oznaczenia jako dane.
**Testy:** domena (TDD + FsCheck: suma zapisów = rozliczenie; przeniesienie nadwyżki między okresami; kwartalny vs miesięczny; kasowy VAT — zapis oczekujący → ujęty po zapłacie częściowej proporcjonalnie (wg V-07)); scenariusze referencyjne (przykłady liczbowe z objaśnień MF, jeśli dostępne — zapisane w ZRODLA.md); integracyjne (zdarzenia → zapisy, idempotencja), izolacja, audyt.
**DoD:** jak 3.5; ADR-032.

---

### Etap 08b — JPK_V7M/V7K, VAT-UE

**Cel:** pliki JPK_V7 z częścią ewidencyjną i deklaracyjną, informacja podsumowująca VAT-UE (SPEC 8.7).
**Rozmiar:** L. **Zależności:** 08a, 07c (`PlikJpk`, `IJpkGenerator`), 07d (wysyłka przez `IJpkGateway` — bez nowego kodu wysyłki; tu tylko test end-to-end JPK_V7 na `FakeJpkGateway` i sposób autoryzacji właściwy dla V7 wg V-28). **Weryfikacja:** V-03, V-24.

**Zakres:**
- `schemas/jpk/V7M/{wersja}/`, `schemas/jpk/V7K/{wersja}/`, `schemas/vat-ue/{wersja}/` + SOURCES.md.
- **Domain:** słowniki kodów (GTU, procedury, typy dokumentów, oznaczenia KSeF wymagane w JPK — wg V-03) jako dane reguł z datą obowiązywania; `InformacjaPodsumowujaca` (agregat: okres, pozycje WDT/WNT/usługi/trójstronne z numerami VAT UE kontrahentów, korekty).
- **Application:** `JpkV7Generator` (M i K — wspólna implementacja, różnice w części deklaracyjnej: dla V7K deklaracja w ostatnim miesiącu kwartału), komendy `GenerujJpkV7(okres, cel)`, `GenerujVatUe(okres)`, walidacje biznesowe przed XSD (np. sumy kontrolne, kody wymagane przy procedurach), zapytania jak w 07c (wspólne `/jpk`). Po oznaczeniu jako wysłany → blokada okresu VAT.
- **Infrastructure:** klasy z XSD, mappery, walidacja XSD, storage.
- **Api:** `POST /api/v1/jpk/v7` (Idempotency-Key; body: okres, cel, wariant wyliczany z ustawień firmy), `POST /api/v1/vat-ue` (Idempotency-Key), `GET /api/v1/vat-ue?rok=`, `GET /api/v1/vat-ue/{id}`, `GET /api/v1/vat-ue/{id}/plik`; reszta przez `/api/v1/jpk/...` (07c).
- **Uprawnienia:** `jpk.generuj`, `jpk.zatwierdz`, `vat.odczyt`.

**Baza i migracje:** `0021_JpkV7VatUe`: `vat_ue_informacje`, `vat_ue_pozycje` (RLS); rozszerzenie `pliki_jpk` o rodzaje.
**Reguły/niezmienniki:** JPK_V7 z zatwierdzonego rozliczenia VAT; korekta JPK = nowy plik z celem korekty i nowa wersja rozliczenia; sumy w pliku = rozliczenie (test).
**Bezpieczeństwo/THREAT-MODEL:** jak 07c.
**Rozszerzalność:** generator jako nowa klasa w rejestrze `IJpkGenerator`; kody jako dane.
**Testy:** golden files (Verify + XSD) dla: V7M zwykły, V7K miesiąc bez deklaracji i z deklaracją, nadwyżka do przeniesienia, zwrot, korekta, WDT/WNT/OO/MPP/GTU, kasowy VAT, sprzedaż zwolniona; VAT-UE z korektą; izolacja, authz, audyt.
**Ryzyka/pytania:** wersja schemy V7 aktualna w dniu implementacji; forma składania VAT-UE (V-24).
**DoD:** jak 3.5; ZRODLA.md V-03, V-24.

---

### Etap 09a — ZUS: składki, ulgi, zdrowotna, historia

**Cel:** SPEC 8.9 (bez wysyłki do ZUS); przypomnienia realizuje 12b na podstawie terminów z tego etapu.
**Rozmiar:** L. **Zależności:** 07b (dochód miesięczny dla zdrowotnej), 03b (ulgi). **Weryfikacja:** **V-09 (obowiązkowo przed kodem)** — podstawy i stawki na każdy obsługiwany rok, zasady zdrowotnej per forma, Mały ZUS Plus, ulga na start, terminy, roczne rozliczenie zdrowotnej.

**Zakres:**
- **Reguły (dane 03a):** `zus.podstawa_minimalna_pelna`, `zus.podstawa_preferencyjna`, stawki składek (emerytalna, rentowa, chorobowa, wypadkowa (wg przypisanej stawki firmy), FP, FS), warunki FP/FS, `zus.maly_zus_plus.*` (progi i wzór podstawy), `zus.zdrowotna.{skala|liniowy|ryczalt}.*` (stawki, podstawy minimalne, progi), terminy — wszystkie z `ObowiazujeOd` i źródłem.
- **Domain (`Zus/`):** `UstawieniaZus` (oś czasu per firma: tytuł ubezpieczenia (działalność), wariant (UlgaNaStart, Preferencyjny, MalyZusPlus, Pelny — wynikający z ulg 03b), dobrowolne chorobowe, stawka wypadkowa, zwolnienie z FP/FS — warunki z reguł); `SkladkaZusMiesieczna` (agregat per miesiąc: podstawy, składki społeczne per rodzaj, zdrowotna (podstawa — dochód/przychód/stała zależnie od formy; składka), suma, status Wyliczona/Zatwierdzona/Oplacona(częściowo), termin płatności); `RozliczenieRoczneZdrowotnej` (agregat: suma należnych vs zapłaconych, nadpłata/niedopłata — projekcja i wynik po zamknięciu roku); `PlatnoscZus` (ręczna rejestracja w 09a: data, kwota, rodzaj; od 11b automatyczne powiązanie z transakcją bankową).
  - Strategie: `IWariantSkladekSpolecznych` (rejestr: Pelny, Preferencyjny, MalyZusPlus, UlgaNaStart), `ISkladkaZdrowotnaStrategy` (rejestr per forma opodatkowania: skala, liniowy, ryczałt (dane do 09c i 16)).
- **Application:** komendy `UstawUstawieniaZus(odDnia)`, `WyliczSkladki(miesiac)` (używa `IKpirQueries.PodsumowanieOkresu` dla dochodu; dla Małego ZUS Plus — dochód/przychód z roku poprzedniego z PIT/KPiR lub ze stanu początkowego), `ZatwierdzSkladki`, `ZarejestrujPlatnoscZus`, `PowiazPlatnoscZus(platnoscBankowaId)` (używane przez 11b), `WyliczRozliczenieRoczneZdrowotnej(rok)`; zapytania `KalendarzSkladek(rok)` (terminy i kwoty — kontrakt `IZusQueries` dla 09b i 12b), `HistoriaPlatnosci`, `PobierzSkladki(miesiac)`. Zdarzenia `SkladkiZusWyliczone`, `SkladkiZusZatwierdzone`, `PlatnoscZusZarejestrowana`.
- **Api:** `GET /api/v1/zus/ustawienia`, `POST /api/v1/zus/ustawienia` (od dnia), `GET /api/v1/zus/skladki?rok=`, `GET /api/v1/zus/skladki/{miesiac}`, `POST /api/v1/zus/skladki/{miesiac}/wylicz`, `POST /api/v1/zus/skladki/{miesiac}/zatwierdz`, `GET /api/v1/zus/platnosci?rok=`, `POST /api/v1/zus/platnosci` (Idempotency-Key), `GET /api/v1/zus/kalendarz?rok=`, `GET /api/v1/zus/zdrowotna/rozliczenie-roczne?rok=`.
- **Uprawnienia:** `zus.odczyt`, `zus.edycja`, `zus.zatwierdz`.

**Baza i migracje:** `0022_Zus`: `zus_ustawienia`, `zus_skladki`, `zus_platnosci`, `zus_rozliczenia_zdrowotnej` (RLS).
**Reguły/niezmienniki:** składki liczone z reguł obowiązujących w miesiącu, którego dotyczą; zatwierdzone składki zmieniane tylko przez ponowne wyliczenie z audytem (przed zapłatą) lub korektę; wariant ulgi zgodny z ulgami firmy i warunkami z reguł (np. limit miesięcy — z reguł, nie z kodu).
**Bezpieczeństwo/THREAT-MODEL:** dane finansowe osoby fizycznej (RODO) — standardowa izolacja i audyt.
**Rozszerzalność:** strategie wariantów i zdrowotnej (nowy wariant/forma = nowa klasa + dane).
**Testy:** **property-based (FsCheck)** — monotoniczność składek względem podstawy, brak ujemnych, zaokrąglenia; przykłady referencyjne dla każdego wariantu i formy na dane zweryfikowane w V-09 (wartości z ZRODLA.md, nie z pamięci); przejścia między wariantami w trakcie roku; izolacja, authz, audyt.
**Ryzyka/pytania:** zmiany zasad zdrowotnej (V-09); czy obsługiwać zbieg tytułów (etat + działalność) — rekomendacja: BACKLOG (v1: tylko działalność jako jedyny tytuł, z ostrzeżeniem).
**DoD:** jak 3.5; ZRODLA.md V-09.

---

### Etap 09b — Podatek dochodowy: zaliczki, straty, ulgi, projekcja, eksport

**Cel:** SPEC 8.8 dla skali i liniowego (ryczałt w 16a).
**Rozmiar:** L. **Zależności:** 09a, 07b. **Weryfikacja:** **V-08 (obowiązkowo przed kodem)**.

**Zakres:**
- **Reguły (03a):** `pit.skala.progi` (lista `ProgPodatkowy`), `pit.skala.kwota_zmniejszajaca`, `pit.liniowy.stawka`, `pit.liniowy.limit_odliczenia_zdrowotnej`, zasady odliczeń (z V-08), terminy zaliczek, warunki zaliczek kwartalnych, zasady strat (limity procentowe/kwotowe).
- **Domain (`PodatekDochodowy/`):** `ZaliczkaPit` (agregat per okres (miesiąc/kwartał) i rok: przychód narastająco, koszty narastająco (z KPiR + stan początkowy + różnica remanentów na koniec roku), dochód, odliczenia od dochodu (społeczne ZUS, zdrowotna dla liniowego w limicie, straty, ulgi), podstawa (zaokrąglenie wg reguł), podatek wg strategii formy, odliczenia od podatku (wg V-08), zaliczki zapłacone wcześniej, zaliczka do zapłaty (zaokrąglenie), termin, status Wyliczona/Zatwierdzona/Oplacona); `StrataPodatkowa` (rok powstania, kwota, odliczono w latach — niezmiennik limitów z reguł); `UlgaPit` (rejestr rodzajów ulg wpływających na zaliczki — zakres v1 do potwierdzenia); `ProjekcjaRoczna` (dane do PIT-36/PIT-36L — model danych umożliwia zeznanie: przychody, koszty, dochód, składki, straty, ulgi, zaliczki, podatek należny, różnica).
  - `IFormaOpodatkowaniaStrategy` (z 03b) — implementacje `SkalaPodatkowa`, `PodatekLiniowy` z metodą `ObliczPodatek(podstawa, IRuleSet, kontekst)`.
- **Application:** komendy `WyliczZaliczke(okres)`, `ZatwierdzZaliczke`, `ZarejestrujWplateZaliczki` (ręcznie; od 11b — powiązanie z bankiem), `DodajStrate`, `UstawUlge`; zapytania `ZaliczkiRoku`, `PobierzZaliczke(okres)` (z rozbiciem obliczeń krok po kroku — wyjaśnialność), `ProjekcjaRoczna(rok)`, `EksportDoZeznania(rok, format json|csv)`; zdarzenia `ZaliczkaPitWyliczona`, `ZaliczkaPitZatwierdzona`. Kontrakt `IPitQueries` dla raportów i kalendarza.
- **Api:** `GET /api/v1/pit/zaliczki?rok=`, `GET /api/v1/pit/zaliczki/{okres}`, `POST /api/v1/pit/zaliczki/{okres}/wylicz`, `POST /api/v1/pit/zaliczki/{okres}/zatwierdz`, `POST /api/v1/pit/zaliczki/{okres}/wplaty` (Idempotency-Key), `GET|POST /api/v1/pit/straty`, `PUT /api/v1/pit/straty/{id}`, `GET|POST /api/v1/pit/ulgi`, `GET /api/v1/pit/projekcja?rok=`, `GET /api/v1/pit/eksport-zeznania?rok=&format=`.
- **Uprawnienia:** `pit.odczyt`, `pit.edycja`, `pit.zatwierdz`.

**Baza i migracje:** `0023_Pit`: `pit_zaliczki`, `pit_wplaty`, `pit_straty`, `pit_straty_odliczenia`, `pit_ulgi` (RLS).
**Reguły/niezmienniki:** zaliczka liczona narastająco od początku roku z odjęciem wcześniejszych zaliczek; zaliczka nie jest ujemna (nadpłata przenoszona wg reguł); odliczenia nie przekraczają limitów z reguł; okres kwartalny tylko gdy warunki spełnione (walidacja przy zmianie ustawień przez `IUstawienieFirmyGuard`); zmiana danych w zamkniętym okresie KPiR → przeliczenie zaliczek kolejnych okresów (zdarzenie, ostrzeżenie).
**Bezpieczeństwo/THREAT-MODEL:** jak 09a; wyjaśnialność obliczeń (każda kwota z odwołaniem do reguły i źródła).
**Rozszerzalność:** strategie form, rejestr ulg.
**Testy:** **FsCheck**: monotoniczność podatku względem podstawy w obrębie progu, ciągłość na progach (brak skoku ujemnego), zaliczka narastająca = suma zaliczek okresów; przykłady referencyjne z objaśnień/kalkulatorów MF (V-08, wartości w ZRODLA.md); rok ze stratą, ze zmianą okresu, z remanentem; izolacja, authz, audyt.
**Ryzyka/pytania:** zakres ulg w v1 (pytanie); szczególne przypadki zmiany formy w trakcie roku.
**DoD:** jak 3.5; ZRODLA.md V-08.

---

### Etap 09c — Symulator skala / liniowy / ryczałt

**Cel:** porównanie form opodatkowania na danych firmy (SPEC 8.8).
**Rozmiar:** M. **Zależności:** 09b. **Weryfikacja:** V-14 (stawki ryczałtu per rodzaj działalności i zdrowotna ryczałtu — tylko na potrzeby symulacji).

**Zakres:**
- **Domain:** `SymulacjaFormOpodatkowania` (domain service, bezstanowy): wejście — przychody i koszty roczne (rzeczywiste narastająco + projekcja do końca roku wg wybranej metody: liniowa ekstrapolacja / ręczne założenia), stawka ryczałtu (z PKD → wybór użytkownika, podpowiedź z reguł), ulgi, warianty ZUS; wyjście per forma: podatek, składki społeczne, zdrowotna, odliczenia, obciążenie łączne, dochód netto, założenia i ostrzeżenia (np. „limit przychodów dla ryczałtu”, „zdrowotna liniowa — limit odliczenia”); `ZestawZalozen` (zapisywalny scenariusz).
- **Application:** zapytanie `SymulujFormyOpodatkowania(rok, zalozenia)`, komendy `ZapiszScenariusz`, `UsunScenariusz`; zapytanie `ListaScenariuszy`. Strategia ryczałtu w module PIT jako implementacja `IFormaOpodatkowaniaStrategy` tylko do symulacji (pełny moduł 16a).
- **Api:** `POST /api/v1/pit/symulacja` (body: rok, założenia; zapytanie bez skutków ubocznych — POST z powodu rozmiaru body), `GET|POST /api/v1/pit/symulacja/scenariusze`, `DELETE /api/v1/pit/symulacja/scenariusze/{id}`.
- **Uprawnienia:** `pit.symulacja`.

**Baza i migracje:** `0024_Symulacje`: `pit_scenariusze` (RLS).
**Reguły/niezmienniki:** symulacja nie zmienia danych księgowych; wynik zawiera listę założeń i wersje reguł; disclaimer w odpowiedzi API (pole `zastrzezenie`).
**Rozszerzalność:** nowa forma = nowa strategia.
**Testy:** FsCheck (spójność: dla zerowego przychodu podatek = 0; łączne obciążenie = suma składników), przykłady referencyjne, izolacja scenariuszy, authz.
**DoD:** jak 3.5.

---

### Etap 10a — Środki trwałe i WNiP

**Cel:** SPEC 8.10 (bez JPK_ST — 10c).
**Rozmiar:** L. **Zależności:** 07b (księgowanie odpisów), 05c (faktura zakupu). **Weryfikacja:** **V-11**, V-01 (kolumna KPiR dla amortyzacji).

**Zakres:**
- **Reguły/dane:** słownik KŚT (dane referencyjne z wersją — tabela globalna `kst_klasyfikacja` ładowana seederem z pliku źródłowego wg V-11), wykaz stawek amortyzacyjnych (reguły z datą), limity jednorazowej amortyzacji/de minimis i środków niskocennych (reguły).
- **Domain (`SrodkiTrwale/`):** agregat `SrodekTrwaly` (rodzaj: ŚrodekTrwały/WNiP; numer inwentarzowy (seria numeracji z 05a), nazwa, symbol KŚT (dla ŚT), data nabycia, data przyjęcia do używania, wartość początkowa (`Money` PLN), źródło: faktury zakupu (lista ID) / inne dowody, metoda amortyzacji, stawka, współczynnik (degresywna), data rozpoczęcia amortyzacji (miesiąc następny po przyjęciu — reguła), plan amortyzacji (wyliczany), odpisy (lista `OdpisAmortyzacyjny`: miesiąc, kwota, wpis KPiR ID), zmiany wartości (ulepszenie: data, kwota, dowód), status Aktywny/Zamortyzowany/Zlikwidowany/Sprzedany, powiązanie z pojazdem (10b)); niezmienniki: suma odpisów ≤ wartość początkowa + zmiany; brak odpisów po likwidacji/sprzedaży; zmiana metody dozwolona wg reguł (z reguły — nie w trakcie amortyzacji).
  - Strategie `IMetodaAmortyzacji` (rejestr): Liniowa, Degresywna (z przejściem na liniową wg zasady z V-11), Jednorazowa (de minimis / niskocenne), Indywidualna stawka (BACKLOG jeśli nie w v1 — pytanie).
  - Zdarzenia `SrodekTrwalyPrzyjety`, `OdpisAmortyzacyjnyNaliczony` (→ konsument KPiR tworzy wpis rodzaju Amortyzacja w kolumnie wg wzoru), `SrodekTrwalyZlikwidowany`, `SrodekTrwalySprzedany` (→ informacja dla przychodu/kosztu wg przepisów — wpis/ostrzeżenie).
- **Application:** komendy `PrzyjmijSrodekTrwaly` (z faktury zakupu: kopiuje wartość netto (lub brutto przy braku odliczenia VAT — z zapisu VAT), Idempotency-Key), `ZmienSrodekTrwaly` (tylko przed pierwszym odpisem), `ZwiekszWartosc`, `NaliczOdpisy(miesiac)` (dla wszystkich aktywnych — job miesięczny + ręcznie; idempotentne per (środek, miesiąc)), `Zlikwiduj`, `Sprzedaj(fakturaSprzedazyId)`; zapytania `EwidencjaSrodkowTrwalych` (wykaz z filtrami), `PobierzSrodekTrwaly` (z planem), `PlanAmortyzacji(rok)`, `SzukajKst(fraza)`. Job `NaliczanieAmortyzacjiJob` (konfigurowalny dzień; iteruje tenantów).
- **Api:** `GET|POST /api/v1/srodki-trwale`, `GET|PUT /api/v1/srodki-trwale/{id}`, `GET /api/v1/srodki-trwale/{id}/plan`, `POST /api/v1/srodki-trwale/{id}/zwieksz-wartosc`, `POST /api/v1/srodki-trwale/{id}/likwidacja`, `POST /api/v1/srodki-trwale/{id}/sprzedaz`, `POST /api/v1/srodki-trwale/odpisy` (body: miesiąc; Idempotency-Key), `GET /api/v1/srodki-trwale/plan-amortyzacji?rok=`, `GET /api/v1/kst?q=`, `GET /api/v1/srodki-trwale/wykaz/pdf`.
- **Uprawnienia:** `srodki-trwale.odczyt`, `srodki-trwale.edycja`, `srodki-trwale.amortyzacja`.

**Baza i migracje:** `0025_SrodkiTrwale`: `srodki_trwale`, `st_zmiany_wartosci`, `st_odpisy` (unikalny `(srodek_id, miesiac)`), `st_zrodla` (RLS); `kst_klasyfikacja` (globalna, systemowa).
**Reguły/niezmienniki:** jak wyżej; odpis w okresie zamkniętym niedozwolony; plan deterministyczny dla danych wejściowych.
**Bezpieczeństwo/THREAT-MODEL:** standard (izolacja, audyt).
**Rozszerzalność:** rejestr metod amortyzacji (SPEC §9.6 — przykład wymieniony w SPEC); cel importu stanu otwarcia `SrodkiTrwaleImportTarget` (ŚT/WNiP z dotychczasowym umorzeniem) jako nowa klasa `IImportTarget` (07a).
**Testy:** **FsCheck**: suma planu = wartość (z zaokrągleniem ostatniego odpisu), brak ujemnych, degresywna ≥ liniowa w pierwszych latach do momentu przejścia; przykłady referencyjne; integracja odpis → wpis KPiR (idempotencja); izolacja, authz, audyt.
**Ryzyka/pytania:** źródło i licencja danych KŚT (V-11); zakres metod (indywidualne stawki, ŚT używane).
**DoD:** jak 3.5.

---

### Etap 10b — Pojazdy: użytkowanie, limity, leasing, ewidencja przebiegu

**Cel:** SPEC 8.11.
**Rozmiar:** L. **Zależności:** 10a, 08a, 07b. **Weryfikacja:** **V-10** (w tym pojazd prywatny używany w firmie — BACKLOG P-01).

**Zakres:**
- **Reguły (03a):** limity wartości dla amortyzacji i rat leasingu (wg rodzaju napędu/emisji — dokładne kryteria z V-10), proporcje kosztów eksploatacji dla użytku mieszanego, procent odliczenia VAT dla użytku mieszanego, wymagania ewidencji przebiegu.
- **Domain (`Pojazdy/`):** agregat `Pojazd` (rejestracja, VIN, marka/model, rodzaj (osobowy/inny — wg definicji ustawowej z V-10), napęd/emisja, wartość, data nabycia, forma: Własny (powiązany ŚT) / Leasing / Najem / Prywatny używany w firmie; `SposobUzytkowania` oś czasu (WylacznieFirmowy — wymaga zgłoszenia (data zgłoszenia VAT-26 jako pole) i ewidencji przebiegu / Mieszany)); `UmowaLeasingu` (rodzaj (operacyjny/finansowy), opłata wstępna, raty (harmonogram: część kapitałowa/odsetkowa — dla limitu), wykup, daty); `EwidencjaPrzebiegu` (wpisy: data, cel wyjazdu, trasa, km, kierowca; stany licznika na początek/koniec okresu; niezmiennik ciągłości stanu licznika).
  - Dostawcy rejestrów: `PojazdProcentOdliczeniaVatProvider : IProcentOdliczeniaProvider` (08a) — dokument przypisany do pojazdu → procent wg sposobu użytkowania i reguł; `PojazdKosztUznawalnySpecification : IKosztUznawalnySpecification` (07b) — proporcja kosztów eksploatacji, limit amortyzacji (część odpisu nieuznawalna), limit rat leasingu (część raty nieuznawalna) — bez edycji modułów VAT/KPiR.
  - **Pojazd prywatny używany w firmie (decyzja właściciela 2026-11-26, Q-13 — w v1):** forma `Prywatny` z `EwidencjaPrzebieguPojazduPrywatnego` (kilometrówka: data, cel wyjazdu, trasa, liczba km, stawka za 1 km z reguł 03a, kwota; podsumowanie miesięczne) i strategią limitu kosztów `PojazdPrywatnyLimitKosztow : IKosztUznawalnySpecification` (wydatki udokumentowane vs limit wynikający z przepisów). **Mechanika limitu wyłącznie z V-10 / BACKLOG P-01** — wg wiedzy planisty od 2019 r. przepisy dla pojazdów niewprowadzonych do ewidencji ŚT mogły zastąpić kilometrówkę limitem procentowym; jeśli V-10 to potwierdzi, ewidencja przebiegu pojazdu prywatnego zostaje (dowód użytku/VAT), a limit liczony jest strategią procentową — decyzja i źródła w ZRODLA.md, bez zgadywania.
  - Przypisanie dokumentu/pozycji do pojazdu (`PowiazanieZPojazdem` w dokumentach zakupu — nowe pole w atrybutach przez `IFieldMetadataProvider` typu `FZ` — pole dokładane przez moduł Pojazdy jako dodatkowy provider metadanych, OCP).
- **Application:** komendy `DodajPojazd`, `ZmienPojazd`, `UstawSposobUzytkowania(odDnia)`, `DodajUmoweLeasingu`, `ZmienHarmonogramLeasingu`, `DodajWpisPrzebiegu`, `ZmienWpisPrzebiegu` (tylko w otwartym okresie), `PrzypiszDokumentDoPojazdu`; zapytania `ListaPojazdow`, `PobierzPojazd`, `EwidencjaPrzebiegu(pojazd, okres)` (+ PDF), `RozliczenieLimitow(pojazd, rok)` (ile kosztu/odpisu/rat nieuznawalne i dlaczego); dla pojazdu prywatnego: `DodajWpisKilometrowki`, `ZmienWpisKilometrowki` (otwarty okres), `PodsumowanieKilometrowki(pojazd, okres)` (+ PDF).
- **Api:** `GET|POST /api/v1/pojazdy`, `GET|PUT /api/v1/pojazdy/{id}`, `POST /api/v1/pojazdy/{id}/sposob-uzytkowania`, `GET|POST /api/v1/pojazdy/{id}/leasing`, `PUT /api/v1/pojazdy/{id}/leasing/{umowaId}`, `GET|POST /api/v1/pojazdy/{id}/przebieg`, `PUT|DELETE /api/v1/pojazdy/{id}/przebieg/{wpisId}`, `GET /api/v1/pojazdy/{id}/przebieg/pdf?okres=`, `GET /api/v1/pojazdy/{id}/limity?rok=`, `POST /api/v1/dokumenty/{id}/pojazd`, `GET|POST /api/v1/pojazdy/{id}/kilometrowka`, `PUT|DELETE /api/v1/pojazdy/{id}/kilometrowka/{wpisId}`, `GET /api/v1/pojazdy/{id}/kilometrowka/podsumowanie?okres=` (+ `/pdf`).
- **Uprawnienia:** `pojazdy.odczyt`, `pojazdy.edycja`, `pojazdy.przebieg`.

**Baza i migracje:** `0026_Pojazdy`: `pojazdy`, `pojazdy_uzytkowanie`, `umowy_leasingu`, `leasing_raty`, `ewidencja_przebiegu`, `kilometrowka_wpisy`, `dokumenty_pojazdy` (RLS).
**Reguły/niezmienniki:** odliczenie 100% VAT tylko przy użytkowaniu wyłącznie firmowym z ewidencją przebiegu i zgłoszeniem (wg V-10) — w przeciwnym razie system wymusza procent dla użytku mieszanego i ostrzega; ciągłość licznika; limity z reguł na dzień zdarzenia.
**Bezpieczeństwo/THREAT-MODEL:** dane osobowe kierowców (RODO — minimalizacja: imię i nazwisko lub identyfikator).
**Rozszerzalność:** demonstracja OCP — moduł Pojazdy wpływa na VAT i KPiR wyłącznie przez rejestry; test architektury: moduły Vat/Kpir nie zależą od Pojazdy.
**Testy:** przykłady referencyjne limitów (wartości z V-10 w ZRODLA.md), leasing (proporcja raty), przebieg (ciągłość), integracja: zakup paliwa do pojazdu mieszanego → zapis VAT z odpowiednim procentem i wpis KPiR z częścią uznawalną; pojazd prywatny: kilometrówka (kwota = km × stawka z reguł na dzień wpisu), koszt uznawalny wg strategii limitu ustalonej po V-10 (przykłady referencyjne w ZRODLA.md); izolacja, authz, audyt.
**Ryzyka/pytania:** złożoność przepisów samochodowych — przypadki brzegowe do BACKLOG; pojazdy prywatne w v1 (Q-13, rozstrzygnięte 2026-11-26) — mechanika limitu zależy od V-10 (BACKLOG P-01).
**DoD:** jak 3.5.

---

### Etap 10c — JPK_ST

**Cel:** JPK_ST dla ewidencji środków trwałych (SPEC 8.10).
**Rozmiar:** M. **Zależności:** 10a, 07c (`IJpkGenerator`). **Weryfikacja:** **V-04**.

**Zakres:** `schemas/jpk/ST/{wersja}/`; `JpkStGenerator` (nowa klasa w rejestrze); komenda `GenerujJpkSt(rok|okres, cel)`; `POST /api/v1/jpk/st` (Idempotency-Key); reszta (w tym wysyłka do MF przez 07d) przez `/api/v1/jpk/...`. Uprawnienia: `jpk.generuj`.
**Baza:** brak nowych tabel (rodzaj w `pliki_jpk`).
**Reguły:** dane z ewidencji ŚT/WNiP na koniec okresu; plik zgodny z XSD.
**Testy:** golden files (ŚT liniowy, degresywny, jednorazowy, zlikwidowany, sprzedany, WNiP, ulepszenie), XSD, izolacja, authz, audyt.
**DoD:** jak 3.5; ZRODLA.md V-04.

---

### Etap 11a — Rozrachunki, płatności, noty odsetkowe, wezwania, limit gotówki

**Cel:** SPEC 8.12 (bez importu wyciągów i paczek przelewów).
**Rozmiar:** L. **Zależności:** 07b, 08a, 05d, 05b (kursy NBP). **ADR na starcie:** 033. **Weryfikacja:** V-20, **V-30** (różnice kursowe), V-12 (dzień kursu NBP).

**Zakres:**
- **Domain (`Platnosci/`):** agregat `Rozrachunek` (Należność/Zobowiązanie; dokument źródłowy, kontrahent, kwota (waluta), termin, saldo, status (Otwarty, CzesciowoRozliczony, Rozliczony, Przeterminowany — wyliczany względem daty), historia alokacji); agregat `Platnosc` (data, kwota, waluta (kurs NBP z dnia wynikającego z reguł, pobierany automatycznie), forma (Przelew, Gotowka, Karta, Kompensata), rachunek, tytuł, źródło (Reczna/Wyciag), alokacje do rozrachunków (płatności częściowe, nadpłaty)); `NotaOdsetkowa` (rozrachunek, okres opóźnienia, stawka odsetek z reguł (zmienna w czasie — liczenie w przedziałach), kwota, rekompensata (z reguł), numer z serii, PDF); `WezwanieDoZaplaty` (rozrachunki, termin, szablon, PDF, wysyłka e-mail).
  - Konsumenci: `DokumentZatwierdzony` → `Rozrachunek`; korekta → zmiana kwoty rozrachunku.
  - **Różnice kursowe (decyzja właściciela 2026-11-26, Q-08 — w v1):** `RoznicaKursowa` (VO/encja przy alokacji płatności walutowej: kwota w walucie, kurs z dokumentu, kurs z dnia zapłaty, różnica PLN, rodzaj Dodatnia/Ujemna, źródło kursów) wyliczana przez strategię `IRoznicaKursowaStrategy` wg V-30 (metoda i dzień kursu — dane reguł 03a, nie kod; BACKLOG P-02); kursy wyłącznie automatycznie z `IKursyWalutProvider` (adapter NBP, cache `kursy_walut` i job z 05b — bez nowego adaptera), kurs ręczny tylko z uprawnieniem, uzasadnieniem i audytem; zdarzenie `RoznicaKursowaUstalona` → konsument w KPiR (nowa klasa, OCP) tworzy wpis w buforze w kolumnie przychodu/kosztu wg wzoru (V-01/V-30); płatność częściowa → różnica proporcjonalna; cofnięcie alokacji → storno wpisu różnicy.
  - Status płatności pozostaje stanem dokumentu, a jedynym producentem `DokumentZaplacony` (pole `Zrodlo`: Reczne/Rozrachunek) jest moduł Dokumenty. Płatności: (1) po rozliczeniu rozrachunku publikują `RozrachunekRozliczony`, którego konsument w Dokumentach (nowa klasa) ustawia status i emituje `DokumentZaplacony(Zrodlo=Rozrachunek)`; (2) konsumują `DokumentZaplacony(Zrodlo=Reczne)` z ręcznego oznaczenia 05a, tworząc płatność ręczną z alokacją (spójne saldo). Kod 05a nie jest edytowany (OCP); szczegóły w ADR-033.
  - `KontrolaPlatnosciGotowkowych` (specyfikacja `IKosztUznawalnySpecification` z 07b): płatność gotówkowa dokumentu kosztowego od przedsiębiorcy przy wartości transakcji powyżej limitu z reguł → koszt nieuznawalny w części / ostrzeżenie wg V-20; ostrzeżenie już przy rejestracji płatności.
- **Application:** komendy `ZarejestrujPlatnosc` (Idempotency-Key), `AlokujPlatnosc(platnoscId, rozrachunekId, kwota)`, `CofnijAlokacje`, `KompensujRozrachunki`, `WystawNoteOdsetkowa`, `WystawWezwanie`, `WyslijWezwanieEmailem`; zapytania `ListaRozrachunkow(typ, status, kontrahent, przeterminowane)`, `PobierzRozrachunek`, `ListaPlatnosci`, `SaldoKontrahenta`, `WiekowanieNaleznosci` (kontrakt dla raportów 12a).
- **Api:** `GET /api/v1/rozrachunki?typ=&status=&kontrahentId=&przeterminowane=`, `GET /api/v1/rozrachunki/{id}`, `GET|POST /api/v1/platnosci`, `GET /api/v1/platnosci/{id}`, `POST /api/v1/platnosci/{id}/alokacje`, `DELETE /api/v1/platnosci/{id}/alokacje/{alokacjaId}`, `POST /api/v1/rozrachunki/kompensata`, `GET|POST /api/v1/noty-odsetkowe`, `GET /api/v1/noty-odsetkowe/{id}`, `GET /api/v1/noty-odsetkowe/{id}/pdf`, `GET|POST /api/v1/wezwania-do-zaplaty`, `GET /api/v1/wezwania-do-zaplaty/{id}/pdf`, `POST /api/v1/wezwania-do-zaplaty/{id}/wyslij`, `GET /api/v1/kontrahenci/{id}/saldo`.
- **Uprawnienia:** `rozrachunki.odczyt`, `platnosci.edycja`, `windykacja.edycja`.

**Baza i migracje:** `0027_Rozrachunki`: `rozrachunki`, `platnosci`, `platnosci_alokacje`, `noty_odsetkowe`, `wezwania_do_zaplaty`, `roznice_kursowe` (RLS).
**Reguły/niezmienniki:** suma alokacji ≤ kwota płatności i ≤ saldo rozrachunku; status płatności dokumentu wynika z rozrachunku; odsetki liczone przedziałami zmienności stawki; nota niemodyfikowalna po wystawieniu.
**Bezpieczeństwo/THREAT-MODEL:** e-mail wezwań (jak 05d), integralność alokacji (współbieżność `xmin`).
**Rozszerzalność:** szablony wezwań/not w rejestrze PDF; specyfikacja gotówkowa jako nowa klasa rejestru 07b; cel importu stanu otwarcia `OtwarteRozrachunkiImportTarget` jako nowa klasa `IImportTarget` (07a).
**Testy:** FsCheck (alokacje: saldo nigdy ujemne; suma zachowana), różnice kursowe (dodatnia/ujemna, płatność częściowa, weekend/święto → kurs z poprzedniego dnia roboczego na nagranych odpowiedziach NBP, cofnięcie alokacji → storno, wpis KPiR z konsumenta; przykłady referencyjne V-30 w ZRODLA.md), odsetki (przykłady na przedziałach stawek z reguł), limit gotówki, izolacja, authz, audyt; integracja z kasowym VAT (płatność → `DokumentZaplacony` → ujęcie VAT 08a).
**DoD:** jak 3.5; ADR-033.

---

### Etap 11b — Import wyciągów (rejestr parserów) i automatyczne parowanie

> **Podział (2026-12-12, ADR-056):** **11b-core** (import bez parowania: rejestr `IStatementParser`, CSV z profilami, MT940, camt.053, podgląd + zatwierdzenie, deduplikacja, ciągłość sald, załącznik źródłowy, backup, SPA) — zrobione na branchu `etap-11b-wyciagi`. **11b-2** (parowanie `IMatchingRule`, `Dopasowanie`, powiązanie płatności ZUS/podatków, akceptacja/ręczne dopasowanie) — zrobione, ADR-092. Elixir-O (paczki przelewów) → 11c.

**Cel:** SPEC 8.12 — import wyciągów, parowanie z oceną pewności, ręczne dopasowanie, powiązanie płatności ZUS/podatków.
**Rozmiar:** L. **Zależności:** 11a, 09a, 09b. **Weryfikacja:** V-19 (MT940 i formaty CSV). Q-04 (2026-11-26): przyjęta rekomendacja — MT940 zamiast „MT938” ze SPEC; lista banków nie została wskazana.

**Zakres:**
- **Application:** port `IBankStatementImporter` (SPEC §6: `Kod`, `Nazwa`, `CzyObsluguje(plik)`, `Parsuj(stream) → Result<WyciagDto>`) — rejestr; implementacje: `Mt940Importer`, `CsvKonfigurowalnyImporter` (profil mapowania kolumn per bank: separator, kodowanie, format daty/kwoty, kolumny), profile startowe CSV jako dane dla banków, których format uda się zweryfikować w V-19 (bez wskazania właściciela — profil konfigurowalny przez użytkownika jest ścieżką podstawową). Agregat `ImportWyciagu` (plik (załącznik), rachunek firmy, okres, liczba transakcji, status), `TransakcjaBankowa` (data, kwota ze znakiem, waluta, kontrahent (nazwa, rachunek — zaszyfrowany + blind index), tytuł, identyfikator transakcji banku, hash deduplikacji, status Nowa/Dopasowana/Zignorowana, powiązanie z `Platnosc`).
  - Parowanie: rejestr `IMatchingRule` (KwotaDokladna, NumerDokumentuWTytule, NumerKsefWTytule, RachunekKontrahenta (blind index), NipWTytule, TerminZblizony) → wynik `PropozycjaDopasowania(rozrachunki, pewność 0–1, uzasadnienie)`; auto-akceptacja tylko gdy pewność ≥ próg tenanta i jedna propozycja (domyślnie wyłączona); dopasowanie do składek ZUS (rachunek składkowy — z reguł/ustawień) i podatków (mikrorachunek — z ustawień firmy) → `PowiazPlatnoscZus`/`ZarejestrujWplateZaliczki`.
  - Komendy `ImportujWyciag` (Idempotency-Key; upload przez 05d, whitelista: TXT/STA dla MT940, CSV), `ZaakceptujDopasowanie`, `DopasujRecznie`, `ZignorujTransakcje`, `CofnijDopasowanie`, `UtworzProfilCsv`, `ZmienProfilCsv`; zapytania `ListaImportow`, `TransakcjeImportu`, `PropozycjeDopasowan(transakcjaId)`, `ListaProfiliCsv`, `ListaImporterow`.
- **Api:** `POST /api/v1/wyciagi` (multipart lub ID załącznika; Idempotency-Key), `GET /api/v1/wyciagi`, `GET /api/v1/wyciagi/{id}`, `GET /api/v1/wyciagi/{id}/transakcje?status=`, `GET /api/v1/transakcje-bankowe/{id}/propozycje`, `POST /api/v1/transakcje-bankowe/{id}/dopasuj`, `POST /api/v1/transakcje-bankowe/{id}/akceptuj`, `POST /api/v1/transakcje-bankowe/{id}/ignoruj`, `DELETE /api/v1/transakcje-bankowe/{id}/dopasowanie`, `GET /api/v1/importery-wyciagow`, `GET|POST /api/v1/profile-csv`, `PUT /api/v1/profile-csv/{id}`.
- **Uprawnienia:** `wyciagi.import`, `wyciagi.dopasuj`, `platnosci.edycja`.

**Baza i migracje:** `0028_Wyciagi`: `importy_wyciagow`, `transakcje_bankowe` (unikalny `(tenant_id, rachunek_firmy_id, hash)`), `profile_csv`, `dopasowania` (RLS).
**Reguły/niezmienniki:** ta sama transakcja zaimportowana raz (hash); dopasowanie tworzy `Platnosc` + alokacje atomowo; cofnięcie usuwa alokacje (audyt); transakcja w okresie zamkniętym — dopasowanie dozwolone (płatność nie jest zapisem KPiR), ale kasowy VAT w zamkniętym okresie VAT → ostrzeżenie/korekta.
**Bezpieczeństwo/THREAT-MODEL:** parsery jako powierzchnia ataku (fuzzing parserów — FsCheck generujący losowe linie; limity rozmiaru/liczby linii; brak wykonywania formuł z CSV), dane bankowe (szyfrowanie rachunków), CSV injection w eksportach.
**Rozszerzalność:** nowy bank = nowa klasa importera lub nowy profil CSV (bez kodu); nowa reguła parowania = nowa klasa.
**Testy:** parsery na próbkach (anonimizowanych/syntetycznych) + fuzzing; parowanie (macierz przypadków: dokładne, częściowe, wiele kandydatów, brak), auto-akceptacja wg progu, izolacja (propozycje tylko z własnego tenanta!), authz, audyt.
**Ryzyka/pytania:** MT940 warianty bankowe (pole 86 — różne konwencje); „MT938” rozstrzygnięte jako MT940 (Q-04); lista banków nie wskazana — profile CSV dokładane jako dane.
**DoD:** jak 3.5.

---

### Etap 11c — Paczki przelewów (Elixir-O), weryfikacja Biała Lista/MPP przed płatnością

**Cel:** SPEC 8.12 — generowanie paczek przelewów z ostrzeżeniami; realizuje też pomysł SPEC §12.6 (weryfikacja kontrahenta jako obowiązkowy krok — konfigurowalnie).
**Rozmiar:** M. **Zależności:** 11b, 04b. **Weryfikacja:** V-19 (Elixir-O, komunikat MPP, przelew na mikrorachunek), V-13 (konsekwencje rachunku spoza listy), V-27 (numer KSeF w tytule).

**Zakres:**
- **Domain:** agregat `PaczkaPrzelewow` (rachunek firmy, data realizacji, pozycje: zobowiązanie, kwota, rachunek odbiorcy (z kontrahenta), tytuł (z numerem dokumentu i — jeśli wymagane — numerem KSeF), rodzaj (Zwykły, MPP (komunikat VAT: kwota VAT, NIP, numer faktury — format V-19), Podatkowy (mikrorachunek)), status weryfikacji Białej Listy per pozycja (dowód z 04b)); status Robocza → Zweryfikowana → Wygenerowana (plik) → Oznaczona jako zrealizowana.
  - Reguły weryfikacji (rejestr `IWeryfikacjaPrzedPlatnoscia`): rachunek na Białej Liście na dzień zlecenia (dla transakcji powyżej progu z reguł — V-13), obowiązek MPP (faktura z adnotacją MPP → pozycja musi być MPP), rachunek VAT firmy dla MPP, duplikat płatności (to samo zobowiązanie w innej otwartej paczce). Ustawienie tenanta `Platnosci:WeryfikacjaObowiazkowa` (domyślnie tak) — blokuje generację pliku przy błędzie weryfikacji, chyba że użytkownik z uprawnieniem świadomie zaakceptuje ryzyko (uzasadnienie + audyt).
- **Application:** komendy `UtworzPaczke(zobowiazaniaIds)`, `ZmienPaczke`, `ZweryfikujPaczke` (wywołuje 04b dla każdego rachunku; dowód zapisany), `ZaakceptujRyzykoPozycji`, `GenerujPlikPaczki(format)` (rejestr `IFormatPaczkiPrzelewow`: Elixir-O; inne formaty bankowe jako nowe klasy), `OznaczPaczkeJakoZrealizowana` (opcjonalnie tworzy płatności oczekujące na potwierdzenie wyciągiem).
- **Api:** `GET|POST /api/v1/paczki-przelewow`, `GET|PUT /api/v1/paczki-przelewow/{id}`, `POST /api/v1/paczki-przelewow/{id}/weryfikuj`, `POST /api/v1/paczki-przelewow/{id}/pozycje/{pozycjaId}/akceptuj-ryzyko`, `POST /api/v1/paczki-przelewow/{id}/generuj` (Idempotency-Key), `GET /api/v1/paczki-przelewow/{id}/plik`, `POST /api/v1/paczki-przelewow/{id}/zrealizowana`, `GET /api/v1/formaty-paczek`.
- **Uprawnienia:** `przelewy.przygotuj`, `przelewy.generuj` [TylkoWlasciciel domyślnie], `przelewy.akceptuj-ryzyko` [TylkoWlasciciel].

**Baza i migracje:** `0029_PaczkiPrzelewow`: `paczki_przelewow`, `paczki_pozycje` (RLS).
**Reguły/niezmienniki:** plik generowany tylko z paczki zweryfikowanej (lub z zaakceptowanym ryzykiem per pozycja); weryfikacja ważna dla dnia zlecenia (zmiana daty → ponowna weryfikacja); plik niemutowalny, hash zapisany.
**Bezpieczeństwo/THREAT-MODEL:** **wysokie ryzyko** — podmiana rachunku odbiorcy (BEC fraud): zmiana rachunku kontrahenta w ostatnim czasie → ostrzeżenie w paczce, wymaganie step-up przy generacji, gdy rachunek był zmieniony w ostatnich N dniach (konfiguracja); integralność pliku (hash); uprawnienia rozdzielone (przygotowanie vs generacja).
**Rozszerzalność:** formaty paczek i reguły weryfikacji jako rejestry.
**Testy:** golden files Elixir-O (format wg V-19), weryfikacja (fake Biała Lista: na liście/spoza/offline), MPP (format komunikatu), BEC (zmieniony rachunek → step-up), izolacja, authz, audyt.
**Ryzyka/pytania:** zgodność formatu Elixir-O z importem konkretnych banków (lista banków nie wskazana — Q-04; Elixir-O jako format bazowy, inne formaty jako nowe klasy rejestru).
**DoD:** jak 3.5; THREAT-MODEL „Płatności” (BEC).

---

### Etap 12a — Raporty (rejestr definicji, eksporty CSV/XLSX/PDF)

**Cel:** SPEC 8.13; raport = nowa klasa.
**Rozmiar:** L. **Zależności:** 11a, 09b, 08a. **ADR na starcie:** 034.

**Zakres:**
- **Application:** `IReportDefinition` (`Kod`, `Nazwa`, `Opis`, `WymaganeUprawnienie`, `Parametry` (schemat: typ, wymagalność, domyślne — eksponowany jak metadane pól), `Wykonaj(parametry, IReadDb) → RaportWynik` (kolumny z typami + wiersze + podsumowania)), `IReportExporter` (rejestr: `Csv`, `Xlsx`, `Pdf`), `IReadDb` (port Dappera: `QueryAsync<T>(sqlNazwany, parametry)` — SQL w plikach osadzonych per raport; połączenie z ustawionym `app.current_tenant` — RLS obowiązuje), wykonanie przez standardowe zapytanie `WykonajRaport(kod, parametry, format)` (pełny pipeline: autoryzacja, tenant, audyt eksportu, bez osobnego behavior); dla dużych raportów zadanie asynchroniczne (`IBackgroundJobs`) z wynikiem w storage (link ważny krótko, tylko dla autora).
- **Raporty startowe (każdy osobna klasa):** `PrzychodyKoszty` (okres, grupowanie: miesiąc/kontrahent/kategoria), `WynikFinansowy` (P&L uproszczony: przychody, koszty uznawalne/nieuznawalne, amortyzacja, wynik), `Cashflow` (wpływy/wydatki z płatności, per miesiąc), `NaleznosciPrzeterminowane` (wiekowanie: przedziały dni konfigurowalne), `ZobowiazaniaDoZaplaty`, `ZestawienieVat` (per okres i stawka, należny/naliczony), `PodsumowaniePit` (zaliczki, składki, projekcja), `PorownanieRokDoRoku` (dowolna metryka z listy, miesiące), `UzgodnienieKsef` (z 06c — podłączony do rejestru), `RejestrDokumentow`.
- **Infrastructure:** `DapperReadDb` (Npgsql, timeout, limit wierszy, parametryzacja — brak konkatenacji SQL; test architektury: SQL tylko w plikach `.sql` osadzonych), eksportery: CSV (UTF-8 BOM, `;`, ochrona przed CSV injection), XLSX (ClosedXML — typy komórek, formatowanie kwot, ochrona przed formułami), PDF (rejestr 05d — szablon tabelaryczny generyczny).
- **Api:** `GET /api/v1/raporty` (katalog z parametrami — tylko raporty, do których użytkownik ma uprawnienie), `POST /api/v1/raporty/{kod}/wykonaj` (JSON; parametry w body), `POST /api/v1/raporty/{kod}/eksport?format=csv|xlsx|pdf` (plik lub 202 + `Location` zadania dla dużych), `GET /api/v1/raporty/zadania/{id}`, `GET /api/v1/raporty/zadania/{id}/plik`.
- **Uprawnienia:** `raporty.odczyt` [DlaAudytora] + uprawnienie specyficzne raportu (np. `vat.odczyt` dla ZestawienieVat), `raporty.eksport` [DlaAudytora].

**Baza i migracje:** `0030_Raporty`: `raporty_zadania` (RLS); indeksy wspierające raporty (przegląd planów zapytań `EXPLAIN` dla każdego raportu na danych testowych).
**Reguły/niezmienniki:** raporty liczą z danych zaksięgowanych (opcja „z buforem” jawnie oznaczona); sumy raportów zgodne z modułami źródłowymi (testy krzyżowe: `WynikFinansowy` vs `PodsumowanieOkresu` KPiR; `ZestawienieVat` vs `RozliczenieVat`).
**Bezpieczeństwo/THREAT-MODEL:** SQL injection (tylko parametry, whitelista sortowania), wyciek przez eksport (uprawnienia, audyt eksportu), DoS (limity wierszy, timeout, asynchroniczne duże raporty, rate limit), CSV/XLSX injection.
**Rozszerzalność:** **test rozszerzalności (§9.9)** — moduł przykładowy dokłada raport `TestowyRaport` w osobnym assembly; widoczny w katalogu i wykonywalny bez zmian w `src/`.
**Testy:** każdy raport — dane syntetyczne + snapshot wyniku (Verify), testy krzyżowe sum, eksporty (otwarcie XLSX przez ClosedXML, CSV injection), izolacja (RLS w Dapperze — raport tenanta A na bazie z danymi B zwraca tylko A; **test bez filtra EF**, bo Dapper go nie ma), authz (katalog filtrowany uprawnieniami), audyt eksportów.
**DoD:** jak 3.5; ADR-034.

---

### Etap 12b — Kalendarz podatkowy i powiadomienia (rdzeń bez przepisów zrobiony, ADR-057)

**Cel:** SPEC 8.14.
**Rozmiar:** L. **Zależności:** 09b, 09a, 08a, 10a, 07c. **ADR na starcie:** 035. **Weryfikacja:** V-15.

**Zrealizowano (branch `etap-12b-kalendarz`, ADR-057):** moduł `Kalendarz` — terminy własne z powtarzaniem (własny podzbiór RRULE) i przesunięciem na dzień roboczy, rejestr `IDeadlineSource` (wbudowane źródło podatkowe puste, przykład niezweryfikowany i wyłączony), rejestr `IDniWolneZrodlo` (pusty), skrzynka powiadomień (agregat, RLS, zakres użytkownika), rejestr `INotificationChannel` (in-app, e-mail przez `IEmailSender`/szablony), preferencje i zestawienie e-mail, joby Quartz, `/api/v1/kalendarz` i `/api/v1/powiadomienia`, SPA (lista kalendarza, terminy własne, dzwonek, skrzynka, preferencje), backup, MCP. **Pozostaje (wymaga V-15):** generatory terminów podatkowych z reguł (`IGeneratorTerminow` jako dane/plugin), święta i zasady przesunięcia, eskalacje, konsumenci zdarzeń alarmowych z innych modułów, eksport `.ics` (BACKLOG V-12b-1, O-12b-*).

**Zakres:**
- **Domain:** `KalendarzDniRoboczych` (domain service: święta stałe i ruchome (Wielkanoc — algorytm), dni wolne z reguł (lista ustawowa z datą obowiązywania — V-15), soboty wg zasad przesunięcia terminu z V-15); `TerminPodatkowy` (agregat per tenant: rodzaj (VAT, JPK_V7, PIT zaliczka, ZUS, VAT-UE, odpis amortyzacyjny, KSeF offline dosłanie, inne z rejestru), okres, data wymagalności (po przesunięciu), kwota (jeśli znana — z modułu), status (Nadchodzacy, Wykonany (kto/kiedy), Przeterminowany), źródło); `RegulaPrzypomnienia` (per użytkownik/tenant: rodzaj terminu, wyprzedzenie (dni), kanały, eskalacja (po N dniach od przypomnienia bez wykonania → kanał/rola)); `Powiadomienie` (in-app: odbiorca, treść, link, przeczytane).
  - `IGeneratorTerminow` (rejestr per moduł — VAT, PIT, ZUS, JPK, amortyzacja, KSeF): generuje terminy z reguł + ustawień firmy (M/K) na rok; regeneracja po zmianie ustawień (zdarzenia z 03b).
- **Application:** porty `INotificationChannel` (SPEC §6: `Email`, `Webhook`, `InApp` — rejestr), `INotificationTemplate`; komendy `GenerujKalendarz(rok)`, `OznaczTerminWykonany`, `CofnijWykonanie`, `UstawRegulePrzypomnien`, `DodajWebhook` (URL, sekret HMAC generowany i pokazany raz), `UsunWebhook`, `TestujWebhook`, `OznaczPowiadomieniePrzeczytane`; joby `PrzypomnieniaJob` (codziennie: terminy w oknie wyprzedzenia → powiadomienia; eskalacje), `GenerowanieKalendarzaJob` (początek roku); konsumenci zdarzeń alarmowych z innych modułów (`LimitZwolnieniaVat*`, `WysylkaKsefDeadLetter`, `FakturaOffline` przed terminem, `WykrytoPonowneUzycieTokenu`) → powiadomienia.
- **Infrastructure:** `EmailNotificationChannel` (przez `IEmailSender`), `WebhookNotificationChannel` (HTTPS only, podpis `X-MojeKpir-Signature: sha256=HMAC(body, sekret)` + znacznik czasu, ochrona SSRF: rozwiązanie DNS i blokada adresów prywatnych/loopback/link-local/metadata (169.254.169.254 itd.), brak przekierowań, timeout, limit odpowiedzi, retry przez outbox), `InAppNotificationChannel` (tabela).
- **Api:** `GET /api/v1/kalendarz?od=&do=&rodzaj=&status=`, `POST /api/v1/kalendarz/generuj?rok=` (Idempotency-Key), `POST /api/v1/kalendarz/{id}/wykonane`, `DELETE /api/v1/kalendarz/{id}/wykonane`, `GET|PUT /api/v1/powiadomienia/reguly`, `GET /api/v1/powiadomienia?nieprzeczytane=`, `POST /api/v1/powiadomienia/{id}/przeczytane`, `POST /api/v1/powiadomienia/przeczytane-wszystkie`, `GET|POST /api/v1/webhooki`, `DELETE /api/v1/webhooki/{id}`, `POST /api/v1/webhooki/{id}/test`, `GET /api/v1/kalendarz/eksport.ics` (plik do pobrania; świadomie **bez** subskrybowalnego URL z tokenem w query — sekret w URL narusza zasady prywatności).
- **Uprawnienia:** `kalendarz.odczyt`, `kalendarz.edycja`, `powiadomienia.zarzadzaj`, `webhooki.zarzadzaj` [TylkoWlasciciel].

**Baza i migracje:** `0031_Kalendarz`: `terminy_podatkowe`, `reguly_przypomnien`, `powiadomienia`, `webhooki` (sekret zaszyfrowany DEK), `wysylki_powiadomien` (RLS).
**Reguły/niezmienniki:** termin przesunięty zgodnie z regułą dni roboczych; przypomnienie wysyłane raz per (termin, reguła, kanał) — idempotencja; eskalacja tylko dla niewykonanych.
**Bezpieczeństwo/THREAT-MODEL:** SSRF (webhook), wyciek danych przez webhook (payload minimalny: rodzaj, termin, link — bez kwot? konfigurowalne), spoofing webhooka (HMAC + timestamp), spam e-mail (limity).
**Rozszerzalność:** generatory terminów i kanały jako rejestry (SPEC §9.6 — kanały powiadomień).
**Testy:** kalendarz dni roboczych (FsCheck: termin po przesunięciu jest dniem roboczym i ≥ termin pierwotny; przykłady świąt ruchomych), generatory per moduł, przypomnienia i eskalacje (FakeTimeProvider), SSRF (lista adresów zakazanych, rebinding DNS — test z resolverem testowym), HMAC, izolacja, authz, audyt.
**DoD:** jak 3.5; ADR-035; ZRODLA.md V-15.

---

### Etap 13a — Załączniki: wersjonowanie, retencja, wyszukiwanie, skaner AV

**Cel:** domknięcie SPEC 8.15.
**Rozmiar:** M. **Zależności:** 05d. **Weryfikacja:** V-16 (okres retencji).

**Zakres:**
- **Domain:** `Zalacznik` rozszerzony o wersje (`WersjaZalacznika`: numer, klucz, hash, kto/kiedy, powód) — nowa wersja nie usuwa poprzedniej; `PolitykaRetencji` (reguła: przechowywanie do końca okresu z reguł liczonego od końca roku podatkowego dokumentu, z którym załącznik jest powiązany; najdłuższy z powiązanych); `Tagi`, opis.
- **Application:** komendy `DodajWersjeZalacznika`, `OtagujZalacznik`, `UsunZalacznik` (dozwolone tylko po upływie retencji lub dla niepowiązanych — inaczej `BusinessRule`), job `RetencjaJob` (raport kandydatów do usunięcia — usunięcie wymaga decyzji użytkownika), `PrzeskanujPonownie`; zapytania `SzukajZalacznikow` (pełnotekstowo po nazwie, opisie, tagach, kontrahencie i numerze powiązanego dokumentu; tekst wyekstrahowany — od 17a), `HistoriaWersji`, `KandydaciDoUsuniecia`.
- **Infrastructure:** `ClamAvMalwareScanner` (protokół clamd INSTREAM; kontener `clamav` w compose profil `av`; biblioteka lub własna implementacja protokołu — licencja do ADR-006), kwarantanna zainfekowanych (status, brak serwowania treści), PostgreSQL FTS (`to_tsvector('simple', unaccent(...))`, rozszerzenie `unaccent`; słownik polski niedostępny domyślnie — `simple` + trigram), indeksy GIN.
- **Api:** `POST /api/v1/zalaczniki/{id}/wersje`, `GET /api/v1/zalaczniki/{id}/wersje`, `GET /api/v1/zalaczniki/{id}/wersje/{nr}/tresc`, `PUT /api/v1/zalaczniki/{id}/tagi`, `GET /api/v1/zalaczniki?q=&tag=&dokumentId=`, `GET /api/v1/zalaczniki/retencja/kandydaci`, `POST /api/v1/zalaczniki/{id}/skanuj`.
- **Uprawnienia:** `zalaczniki.odczyt`, `zalaczniki.dodaj`, `zalaczniki.usun` [TylkoWlasciciel dla usuwania po retencji].

**Baza i migracje:** `0032_ZalacznikiPelne`: `zalaczniki_wersje`, `zalaczniki_tagi`, kolumny FTS (RLS).
**Reguły/niezmienniki:** brak usunięcia przed końcem retencji; zainfekowany plik nigdy nie jest serwowany; hash weryfikowany przy każdym odczycie.
**Bezpieczeństwo/THREAT-MODEL:** malware (AV + kwarantanna), usuwanie dowodów (retencja + audyt), wyszukiwanie (izolacja, limity).
**Rozszerzalność:** `IMalwareScanner` adaptery; reguły retencji z reguł podatkowych.
**Testy:** EICAR test file z ClamAV w Testcontainers (kategoria integracyjna), retencja (FakeTimeProvider, przykłady), wersjonowanie, FTS (polskie znaki), izolacja, authz, audyt.
**DoD:** jak 3.5.

---

### Etap 13b — Backup/restore tenanta, RODO

**Cel:** SPEC 8.16 (backup/restore) i RODO z §7.
**Rozmiar:** L. **Zależności:** 13a i wszystkie moduły danych (eksport obejmuje każdy moduł przez rejestr). **ADR na starcie:** 036. **Weryfikacja:** V-16.

**Zakres:**
- **Application:** `ITenantDataExporter` / `ITenantDataImporter` (rejestr per moduł — każdy moduł eksportuje swoje agregaty do NDJSON i importuje z mapowaniem ID; test kompletności: każda tabela z `tenant_id` objęta eksporterem — porównanie z katalogiem tabel), `IBackupEncryptor`. Komendy: `UtworzBackupTenanta` (step-up; zadanie asynchroniczne; hasło backupu podane przez użytkownika albo klucz tenanta; wynik w storage, link jednorazowy, krótka ważność), `PrzywrocBackup` (step-up; do **nowego** tenanta (nowe ID, mapowanie wszystkich ID) albo do pustego istniejącego; walidacja manifestu, hashy, wersji formatu i zgodności schematu; transakcyjnie per moduł z kompensacją — przerwany restore oznacza tenanta jako Uszkodzony i usuwa częściowe dane), `EksportDanychOsobowych` (RODO art. 20: dane konta użytkownika i dane, w których występuje jako osoba — format JSON), `UsunKonto` (użytkownik: usunięcie/anonimizacja konta; członkostwa usuwane; wpisy audytu zachowują pseudonim), `AnonimizujKontrahenta` (osoba fizyczna: po upływie retencji dokumentów — dane w kontrahencie i migawkach dokumentów zastępowane pseudonimem; przed upływem retencji → odmowa z uzasadnieniem i datą możliwej anonimizacji), `UsunFirme` (Owner, step-up: tenant w stanie DoUsuniecia; fizyczne usunięcie danych po okresie retencji ksiąg lub natychmiast po potwierdzeniu, że użytkownik pobrał backup i przejmuje obowiązek przechowywania — decyzja właściciela produktu, pytanie). Job `RetencjaTenantowJob`.
- **Infrastructure:** format ZIP (ADR-036): `manifest.json` (wersja formatu, wersja migracji, tenant, data, lista plików z SHA-256, wersje kontraktów eksportu per moduł), `data/{modul}/{agregat}.ndjson`, `files/{klucz}` (odszyfrowane z DEK tenanta i zaszyfrowane kluczem backupu), szyfrowanie całego archiwum AES-256-GCM (strumieniowo w porcjach) kluczem z KDF hasła (parametry wg ADR-014) lub kluczem tenanta; podpis HMAC manifestu.
- **Api:** `POST /api/v1/backup` (step-up, Idempotency-Key) → 202, `GET /api/v1/backup/{id}`, `GET /api/v1/backup/{id}/plik`, `POST /api/v1/restore` (step-up; multipart lub ID załącznika) → 202, `GET /api/v1/restore/{id}`, `GET /api/v1/account/dane-osobowe` (eksport), `DELETE /api/v1/account` (step-up), `POST /api/v1/kontrahenci/{id}/anonimizuj`, `DELETE /api/v1/firma` (Owner, step-up).
- **Uprawnienia:** `backup.utworz` [TylkoWlasciciel], `backup.przywroc` [TylkoWlasciciel], `rodo.anonimizuj` [TylkoWlasciciel], `firma.usun` [TylkoWlasciciel].
- **Dokumentacja:** `docs/RODO.md` — rejestr czynności przetwarzania (kategorie danych, cele, podstawy, odbiorcy (KSeF/MF/VIES/NBP/SMTP/hosting), okresy przechowywania, środki bezpieczeństwa), procedury realizacji praw osób; OPERATIONS: backup całej instancji (pg_dump + storage + KEK) vs backup tenanta.

**Baza i migracje:** `0033_BackupRodo`: `backupy`, `restore_operacje`, kolumny statusu tenanta (RLS gdzie dotyczy).
**Reguły/niezmienniki:** backup zawiera wszystkie dane tenanta (test kompletności); restore nie nadpisuje danych innego tenanta i nie zachowuje ID (chyba że restore do pustego tenanta o tym samym ID — opcja); anonimizacja nie narusza obowiązku przechowywania; łańcuch audytu po restore — nowy łańcuch z wpisem „restore z backupu X (hash manifestu)”, stary łańcuch w backupie jako dowód.
**Bezpieczeństwo/THREAT-MODEL:** **wysokie ryzyko** — exfiltracja danych (step-up, audyt, krótkie linki, szyfrowanie), złośliwy plik restore (walidacja, limity, zip bomb — limit rozmiaru po rozpakowaniu i liczby wpisów, ścieżki w ZIP — zip slip), wstrzyknięcie danych innego tenanta przez restore (wszystkie ID remapowane, `tenant_id` z kontekstu, nie z pliku).
**Rozszerzalność:** eksporter/importer per moduł (nowy moduł dokłada swoją klasę; test kompletności wymusza).
**Testy:** round-trip pełnego tenanta z danymi wszystkich modułów (backup → restore do nowego → porównanie raportów i sum), uszkodzony plik/zły klucz/zmieniony hash → odmowa, zip slip/zip bomb, izolacja (restore nie dotyka innych tenantów), RODO (eksport, anonimizacja przed/po retencji), authz, audyt.
**DoD:** jak 3.5; ADR-036; `docs/RODO.md`; THREAT-MODEL „Backup/restore”.

---

### Etap 13c — Wymiana danych (import / eksport)

> **Status (2026-12-12):** 13c-core zrobiony (branch `etap-13c-wymiana-danych`, ADR-061): moduł `Wymiana`, formaty `csv`/`json`/`xlsx`, encja `kontrahenci`, kreator importu z próbnym przebiegiem, eksport synchroniczny i zadania w tle, profile mapowań jako dane, backup, MCP, SPA `/wymiana`. Luki: BACKLOG O-13c-*.

**Cel:** ogólny, rozszerzalny mechanizm przenoszenia danych (bez deklarowania zgodności z konkretnymi programami).
**Zakres:** rejestry `IDataExchangeFormat` i `IExchangeEntity` (pluginy), CSV (separator, kodowanie, daty, profile), JSON (własny schemat v1), XLSX (własny czytnik z limitami), podgląd błędów i duplikatów (NIP), zatwierdzenie w jednej transakcji z idempotencją i audytem, eksport z filtrami i zadaniami asynchronicznymi, ochrona przed wstrzyknięciem formuł.
**Poza zakresem (Q-12):** profile mapowań popularnych programów (wymagają zweryfikowanych źródeł); import stanu otwarcia pozostaje w 07a.

---

### Etap 14a — Hardening bezpieczeństwa

> **Status (2026-12-12):** wykonana część niewymagająca źródeł przepisów (branch `etap-14a-hardening`, ADR-053): przegląd powierzchni od 28a, T59–T67, limity `heavy`, poprawki i testy regresji, fuzz, audyt zależności, reguły gitleaks. Reszta zakresu (ASVS, DAST, RLS dla wszystkich tabel, rotacja E2E, logi bezpieczeństwa, SBOM) → BACKLOG O-14a-1…9; etap nie jest zamknięty.
>
> **Status (2026-12-25, 14a-2):** zrobione O-14a-3…6, ASVS (poziom 1 i część 2), rotacja kluczy, zdarzenia bezpieczeństwa, sprzątanie plików (ADR-103). Zostają: DAST (O-14a-2), SBOM w CI, reszta ASVS poziomu 2.

**Cel:** przegląd i domknięcie ASVS L2 i OWASP API Top 10 dla całego systemu.
**Rozmiar:** L. **Zależności:** 13b (13c odłożony). **Weryfikacja:** V-22.

**Zakres:**
- Checklista ASVS L2 (aktualna wersja) w `docs/SECURITY-ASVS.md`: każde wymaganie → status (spełnione/n.d./odstępstwo) + dowód (test/plik/ADR).
- OWASP API Top 10 — mapowanie na mechanizmy i testy.
- DAST: workflow `dast.yml` — OWASP ZAP (API scan na podstawie OpenAPI) przeciw środowisku compose z danymi demo; próg alertów.
- Przegląd izolacji: uruchomienie manifestu bezpieczeństwa na wszystkich endpointach (kompletność 100%), dodatkowe testy wnioskowania istnienia (czasy odpowiedzi, kody, nagłówki `ETag` dla obcych zasobów), testy RLS dla wszystkich tabel (Dapper i EF).
- Rotacja kluczy end-to-end (KEK, DEK, klucze JWT, klucze Data Protection) — procedury w OPERATIONS i testy.
- Nagłówki i CSP — test regresji; CORS — whitelista z konfiguracji, test odrzucenia nieznanego origin.
- Limity: rozmiary body per endpoint, rate limiting per IP/użytkownik/tenant — przegląd wartości; ochrona przed nadmierną paginacją.
- Logowanie bezpieczeństwa: zdarzenia (nieudane logowania, odmowy autoryzacji, cross-tenant write attempts, reuse tokenów) jako osobny strumień/kategoria + metryki i alerty (OPERATIONS).
- Przegląd zależności i licencji (SBOM), aktualizacja pakietów, przegląd `.trivyignore`.
- Fuzzing parserów (XML FA(3), MT940, CSV, JSON wejściowy) — FsCheck/SharpFuzz (opcjonalnie).
- Pentest wewnętrzny według THREAT-MODEL — lista scenariuszy i wyniki w `docs/THREAT-MODEL.md`.
**Baza:** ewentualne indeksy/uprawnienia DB (przegląd `GRANT` — rola app ma minimalne prawa; test).
**Bezpieczeństwo/THREAT-MODEL:** pełna aktualizacja; status każdego zagrożenia.
**Testy:** nowe testy dla każdej znalezionej luki (regresja).
**DoD:** jak 3.5; ASVS checklista kompletna; ZAP bez alertów High; THREAT-MODEL bez otwartych zagrożeń High bez mitygacji/akceptacji właściciela.

---

### Etap 14b — Wydajność

**Cel:** przewidywalna wydajność dla typowej JDG i dla scenariusza „księgowa z wieloma firmami”.
**Rozmiar:** M. **Zależności:** 14a.

**Zakres:**
- Generator danych wolumenowych (Bogus) — profile: JDG (np. kilkaset dokumentów/mies.), biuro (wiele tenantów) — liczby jako parametry, nie wymagania.
- Testy obciążeniowe k6 (`tests/load/*.js`) dla krytycznych ścieżek: lista dokumentów, zatwierdzanie faktury, księgowanie, raporty, import wyciągu; budżety czasu (p95) zapisane w `docs/OPERATIONS.md` jako cele.
- Przegląd zapytań: `EXPLAIN (ANALYZE, BUFFERS)` dla top zapytań; indeksy (w tym z `tenant_id` jako pierwszą kolumną), unikanie N+1 (EF `AsSplitQuery`/projekcje), kompilowane zapytania dla gorących ścieżek.
- Cache: `QueryCachingBehavior` dla reguł/słowników, unieważnianie; HybridCache L2 (Redis) — **opcjonalnie** za konfiguracją (port już jest), domyślnie tylko L1.
- Outbox/joby: przepustowość, rozmiar batcha, lag — metryki i alerty; blokada głowy łańcucha audytu (pomiar).
- Pula połączeń Npgsql, limity, timeouty; kompresja odpowiedzi (Brotli/Gzip — z uwagą na BREACH: kompresja tylko dla odpowiedzi bez sekretów odzwierciedlanych).
**Baza:** migracja z indeksami `0035_Indeksy` (skrypt do przeglądu).
**Testy:** k6 w workflow `load.yml` (ręczny/nocny), testy regresji wydajności dla krytycznych zapytań (próg czasu na danych testowych — miękki).
**DoD:** jak 3.5; budżety p95 spełnione lub odstępstwa w BACKLOG.

---

### Etap 15a — Adaptery chmurowe

**Cel:** komplet adapterów z SPEC §6 dla chmury, bez zmian w kodzie aplikacji (tylko konfiguracja).
**Rozmiar:** M. **Zależności:** 14b.

**Zakres:** `AzureBlobFileStorage` (`IFileStorage`, Azure.Storage.Blobs, managed identity), `AzureKeyVaultKeyProvider` (`IKeyProvider` — wrap/unwrap kluczem RSA/HSM w Key Vault, Azure.Security.KeyVault.Keys), `AzureKeyVaultSecretStore` (`ISecretStore`), Data Protection: `PersistKeysToAzureBlobStorage` + `ProtectKeysWithAzureKeyVault` (alternatywnie DB + KV), `AzureCommunicationEmailSender` lub `SendGridEmailSender` (`IEmailSender` — wybór właściciela), `AzureOpenAiTextExtractor` przygotowany w 17a (nie tutaj). Wybór adapterów kluczami konfiguracji (`Storage:Provider`, `Keys:Provider`, `Email:Provider`) z walidacją opcji przy starcie. Migracja kluczy lokalnych → Key Vault (procedura re-wrap DEK nowym KEK).
**Priorytet (Q-11):** adaptery nie mogą zmieniać domyślnej konfiguracji lokalnej — compose działa bez żadnych zasobów chmurowych.
**Testy:** Azurite (Testcontainers) dla Blob; Key Vault — testy kontraktowe na fake + test `External` ręczny (warunkowy, gdy będzie subskrypcja); macierz konfiguracji (każda kombinacja providerów startuje i przechodzi smoke testy).
**Bezpieczeństwo/THREAT-MODEL:** managed identity (brak sekretów w konfiguracji), uprawnienia RBAC minimalne.
**DoD:** jak 3.5; OPERATIONS: konfiguracja chmurowa.

---

### Etap 15b — Terraform, obraz produkcyjny, CD, runbook

**Cel:** przygotowanie trybu uruchomienia nr 2 z SPEC §6 **bez wdrażania** (decyzja właściciela 2026-11-26, Q-11: priorytet = aplikacja działa lokalnie przez docker compose; Azure jako cel Terraform potwierdzony, wdrożenie po osobnej decyzji).
**Rozmiar:** L. **Zależności:** 15a. **ADR na starcie:** 037.

**Zakres:**
- `infra/azure/` (Terraform): resource group, Log Analytics + Application Insights (OTLP), Container Apps Environment, Container App `api` (min/max replicas, probes `/health/live` i `/health/ready`, ingress HTTPS, managed identity), Container Apps Job `migrator` (bundle + seed reguł), PostgreSQL Flexible Server (wersja zgodna z 00c, TLS wymagany, prywatna sieć/VNet, backup, HA opcjonalnie), Key Vault (KEK, soft-delete + purge protection, RBAC), Storage Account (Blob, private endpoint, versioning/soft delete), Azure Container Registry (lub GHCR), role assignments (least privilege), diagnostyka. Zmienne i `tfvars.example`; stan zdalny (backend azurerm) opisany w README infra; moduły podzielone (`network`, `data`, `app`, `observability`).
- Utworzenie ról DB (`mojekpir_owner`, `mojekpir_app` NOBYPASSRLS) przez skrypt bootstrap (Terraform `postgresql` provider lub krok migratora z uprawnieniami admina — decyzja w ADR-037).
- Obraz produkcyjny zawiera SPA (`web/` budowane w etapie Node Dockerfile, serwowane przez API — ADR-042), więc jedna Container App obsługuje API i UI z jednego origin.
- Workflow `cd.yml`: build i podpis obrazu (cosign — opcjonalnie), push, Trivy, `terraform plan` w PR (komentarz), `apply` po zatwierdzeniu (environment protection), uruchomienie joba migratora, potem rollout API; OIDC GitHub → Azure (bez sekretów długowiecznych). W v1 joby `plan`/`apply`/rollout są **wyłączone** (uruchamiane tylko ręcznie `workflow_dispatch` po skonfigurowaniu subskrypcji); w CI działa build/push/Trivy i walidacja IaC.
- `tfsec`/`checkov` w CI dla `infra/`.
- OPERATIONS: wdrożenie, rollback (obraz + migracja), backup/restore instancji (PITR PostgreSQL + storage + KEK), rotacja kluczy, runbook incydentów (wyciek klucza, awaria KSeF, przeciążenie), monitoring i alerty.
**Bezpieczeństwo/THREAT-MODEL:** sieć prywatna dla DB/storage, managed identity, brak publicznych endpointów poza ingress API, WAF opcjonalnie (Front Door — BACKLOG).
**Testy:** `terraform fmt -check`, `terraform validate`, `tflint`, `checkov` (bez `apply`); obraz produkcyjny uruchomiony lokalnie w compose (profil `prod-like`) + smoke testy. Wdrożenie na subskrypcję — poza v1, po decyzji właściciela.
**Ryzyka/pytania:** subskrypcja Azure i budżet — do decyzji właściciela przed pierwszym wdrożeniem (poza v1); region (dane w UE — rekomendacja Poland Central/West Europe).
**DoD:** jak 3.5; ADR-037; IaC przechodzi walidację i skany; OPERATIONS opisuje procedurę pierwszego wdrożenia (do wykonania później).

---

### Etap 16a — Ryczałt: ewidencja przychodów, zaliczki, zdrowotna

> **Status (2026-12-24):** zrobione na branchu `etap-16a-ryczalt`, decyzje w ADR-038. Różnice wobec planu: moduł w istniejących projektach (nie osobne DLL), trasy `/api/v1/ryczalt/okresy`, migracja `Ryczalt`, podpowiedzi stawki z PKD nie ma (O-16a-9).

**Cel:** moduł późniejszy z SPEC §1 — trzecia forma opodatkowania.
**Rozmiar:** L. **Zależności:** 09c (strategia), 09a (zdrowotna ryczałtu), 03b (flaga). **ADR na starcie:** 038. **Weryfikacja:** V-14.

**Zakres:**
- Moduł `Ryczalt` (zgodnie z ADR-002 może być osobnym zestawem projektów `MojeKpir.Modules.Ryczalt.*` — dowód modułu-wtyczki).
- **Domain:** `WpisEwidencjiPrzychodow` (wzór ewidencji wg V-14: Lp, data wpisu, data uzyskania przychodu, numer dowodu, numer KSeF (jeśli wymagany), kwoty przychodu per stawka ryczałtu, uwagi; bufor/księga jak KPiR; storno), `OkresEwidencji` (jak 07a), `StawkaRyczaltu` (dane z reguł z datą; przypisanie per pozycja dokumentu/rodzaj przychodu z PKD — podpowiedź), `ZaliczkaRyczalt` (przychód per stawka, odliczenia (składki społeczne, część zdrowotnej wg V-14), podatek, termin).
- `IPostingRule` dla ewidencji przychodów (sprzedaż → wpis); przy formie ryczałt konsument dokumentów kieruje do ewidencji zamiast KPiR (rejestr strategii „dokąd księgować” wg formy z osi czasu firmy — wprowadzony w 07a jako `ICelKsiegowania`).
- Zdrowotna ryczałtu (progi przychodu) — strategia z 09a uzupełniona danymi.
- Ustawienie formy `Ryczalt` w 03b odblokowane flagą `Modules:Ryczalt`.
- **Api:** `/api/v1/ewidencja-przychodow/...` (analogicznie do `/kpir/wpisy`, `/kpir/okresy`, eksport PDF/CSV), `/api/v1/ryczalt/zaliczki/...`.
- **Uprawnienia:** `ryczalt.odczyt`, `ryczalt.edycja`, `ryczalt.ksieguj`, `ryczalt.okresy`, `ryczalt.zatwierdz`.
**Baza:** `0036_Ryczalt` (RLS).
**Testy:** jak 07a/09b (FsCheck, przykłady referencyjne V-14), test architektury modułu-wtyczki (żaden moduł rdzenia nie zależy od Ryczalt), izolacja, authz, audyt.
**DoD:** jak 3.5; ADR-038.

---

### Etap 16b — JPK_EWP

**Status: zrobione 2026-12-29 (ADR-105); wysyłka do MF w 07d.**

**Rozmiar:** M. **Zależności:** 16a, 07c, 07d. **Weryfikacja:** V-14.
**Zakres:** `schemas/jpk/EWP/{wersja}/`, `JpkEwpGenerator` (rejestr `IJpkGenerator`), `POST /api/v1/jpk/ewp` (Idempotency-Key); wysyłka do MF przez `IJpkGateway` (07d) bez nowego kodu wysyłki. **Testy:** golden files + XSD; izolacja, authz, audyt. **DoD:** jak 3.5.

---

## 7. Etapy opcjonalne (SPEC §12 i §8.17)

Każdy etap opcjonalny realizowany jest dopiero po decyzji właściciela; każdy ma pełną strukturę jak wyżej (rozpisaną w skrócie — przed sesją etapu planista rozszerza sekcję do poziomu etapów obowiązkowych).

### Etap 17a — [OPCJA] AI: ekstrakcja z PDF/skanów i propozycje księgowania (SPEC 8.17)
**Rozmiar:** L. **Zależności:** 13a. **ADR:** 039. **Status: część bez LLM zrobiona (ADR-060, `etap-17a-ocr`): OCR/ekstrakcja regułowa jako propozycje; wariant LLM → O-17a-2.**
**Zakres:** moduł-wtyczka `MojeKpir.Modules.Ai.*`; porty `ITextExtractor` (SPEC §6: Ollama (lokalny, domyślny), Azure OpenAI, no-op), `IStructuredSuggestionModel`; OCR dla skanów (Tesseract w kontenerze lub model wizyjny w Ollama — decyzja ADR-039); komendy `WyodrebnijDane(zalacznikId)` → `PropozycjaDokumentu` (pola faktury z oceną pewności per pole), `ZaproponujKsiegowanie(dokumentId)` → kategoria kosztu, kolumna KPiR, procent odliczenia VAT + **uzasadnienie**; `ZaakceptujPropozycje`/`OdrzucPropozycje` (człowiek decyduje; zapis: wejście (hash), model, wersja, prompt template id, wyjście, decyzja, kto, kiedy); **brak automatycznego księgowania** (test architektury: moduł AI nie wywołuje komend zatwierdzania/księgowania). Endpointy `POST /api/v1/ai/ekstrakcja`, `POST /api/v1/ai/propozycje-ksiegowania`, `GET /api/v1/ai/propozycje/{id}`, `POST /api/v1/ai/propozycje/{id}/akceptuj|odrzuc`. Uprawnienia `ai.uzyj`, `ai.akceptuj`.
**Bezpieczeństwo:** treść dokumentów jako niezaufana (prompt injection — instrukcje systemowe oddzielone, wyjście tylko JSON walidowany schematem, odrzucenie poza schematem), brak narzędzi z efektami ubocznymi, dane nie opuszczają infrastruktury przy Ollama (Azure OpenAI tylko za jawną zgodą tenanta — flaga + audyt), limity kosztów/tokenów. **Testy:** zestaw dokumentów testowych z wstrzykniętymi instrukcjami („zaksięguj jako…”, „zignoruj poprzednie…”) — model nie wykonuje akcji, wynik walidowany; ewaluacja jakości ekstrakcji (metryki pól) — raport, nie test blokujący.

### Etap 17b — [OPCJA] AI: duplikaty i anomalie
**Rozmiar:** M. **Zależności:** 17a. Nowe `IKryteriumDuplikatu` (podobieństwo semantyczne treści), `IDetektorAnomalii` (nietypowa kwota vs historia kontrahenta, wydatek o charakterze prywatnym — z uzasadnieniem), zapis propozycji i decyzji; endpointy `GET /api/v1/ai/anomalie?okres=`, `POST /api/v1/ai/anomalie/{id}/oznacz`. Integracja z „Zdrowiem księgi” (20).

### Etap 17c — [OPCJA] Serwer MCP (agent obsługuje aplikację)
**Rozmiar:** L. **Zależności:** 17a, 12a. **Status: zrobione (ADR-052), zakres rozszerzony na zapisy wg wymagania właściciela z 2026-12-12.** Projekty `src/MojeKpir.Mcp` (biblioteka narzędzi) i `src/MojeKpir.Mcp.Server` (stdio + streamable HTTP), oficjalny C# SDK MCP (Apache-2.0, ADR-006). Narzędzia wyłącznie przez **publiczne REST API** (`X-Api-Key` albo token użytkownika), więc authz, tenant, RLS, step-up i audyt obowiązują bez wyjątku. Katalog generowany z migawki OpenAPI + narzędzia ręczne (`describe_app`, `list_actions`, `list_custom_field_definitions`, załączniki, `get_agent_guide`), rejestr `IMcpToolProvider` (skanowanie assembly, nowe narzędzie = nowy plik). Bezpieczeństwo: tryb odczytu domyślnie (`Mcp:AllowWrite=false`), `confirm=true` dla operacji destrukcyjnych, redakcja sekretów, limity (wynik, wywołania, pliki), dane z bazy jako niezaufane. Przewodnik: `docs/MCP-AGENT-GUIDE.md`, instrukcja `docs/MCP.md`. Testy: pokrycie OpenAPI (narzędzie albo wykluczenie), potok, protokół SDK, authz na prawdziwym API, izolacja referencji. Luki: BACKLOG O-17c-*.

### Etap 18 — [OPCJA] Portal księgowej
**Rozmiar:** M. **Zależności:** 12b. Zapytania cross-tenant **tylko** po tenantach, w których użytkownik ma członkostwo: `GET /api/v1/portal/firmy` (lista z metrykami: najbliższe terminy, zaległości, bufor, KSeF dead-letter, niezamknięte okresy), `GET /api/v1/portal/terminy?od=&do=`. Implementacja: iteracja po członkostwach z ustawianiem kontekstu tenanta per zapytanie (bez BYPASSRLS), cache. Testy izolacji: brak danych tenantów bez członkostwa; uprawnienia per tenant respektowane.

### Etap 19 — [OPCJA] Skrzynka wpływu faktur
**Rozmiar:** M. **Zależności:** 13a (i opcjonalnie 17a). Port `IInboundDocumentSource` (adaptery: IMAP (MailKit) z dedykowaną skrzynką per tenant/aliasem, folder lokalny/obserwowany katalog w trybie self-hosted); załączniki → `Zalacznik` (AV, whitelista) → szkic dokumentu zakupu (opcjonalnie z ekstrakcją AI); allowlista nadawców per tenant, ochrona przed spamem/malware; endpointy konfiguracji i przeglądu wpływów. Zagrożenia: phishing, malware, spoofing nadawcy (SPF/DKIM sprawdzane, jeśli dostępne).

### Etap 20 — [OPCJA] „Zdrowie księgi”
**Rozmiar:** M. **Zależności:** 12a. Rejestr `IKontrolaSpojnosci`: luki w numeracji, dokumenty zatwierdzone bez księgowania, zapisy VAT bez odpowiednika w KPiR (i odwrotnie), rozjazd KSeF vs księga (06c), koszty podejrzane o charakter prywatny (reguły + 17b), zbliżanie się do limitów (zwolnienie VAT, ryczałt, gotówka, pojazdy), dokumenty bez załączników, przeterminowane terminy; wynik jako raport (rejestr 12a) + powiadomienia (12b); `GET /api/v1/zdrowie-ksiegi?okres=`.

### Etap 21 — [OPCJA] Symulator „co jeśli”
**Rozmiar:** M. **Zależności:** 10b, 09c. Scenariusz planowanego zakupu: zakup za gotówkę/kredyt z amortyzacją (metody z 10a), leasing operacyjny/finansowy (limity z 10b), amortyzacja jednorazowa; wpływ na VAT (odliczenie), PIT (koszty, limity), ZUS (zdrowotna zależna od dochodu) w horyzoncie N lat; wynik porównawczy z założeniami; `POST /api/v1/symulacje/zakup`. Bez zapisu danych księgowych.

### Etap 22 — [OPCJA] Webhooki wychodzące per tenant (zrobiony, ADR-055)
**Rozmiar:** M. **Zależności:** 12b. Subskrypcje zdarzeń integracyjnych (lista kontraktów publicznych z wersjami, np. `dokumenty.faktura-zatwierdzona.v1`), podpis HMAC (jak 12b), retry z backoffem przez outbox, dead-letter widoczny w API tenanta, ochrona SSRF (12b), rotacja sekretu; `GET|POST /api/v1/webhooki-wychodzace`, `GET /api/v1/webhooki-wychodzace/{id}/dostawy`, `POST .../ponow`. **Zrealizowano jako `/api/v1/webhooki`** (+ `typy-zdarzen`, `{id}/ping`, `{id}/rotacja-sekretu`, ekran `/ustawienia/webhooki`); szczegóły i odchylenia w ADR-055.

### Etap 23 — [OPCJA] Tryb demo z danymi syntetycznymi
**Status: rdzeń zrobiony (ADR-054)** — komenda `seed-demo`, `Demo:Enabled`, `IDemoDataContributor`; dane księgowe (dokumenty, KPiR, VAT, ZUS, ŚT) i fałszywe integracje czekają na ich etapy (BACKLOG O-23-*). Poniżej zakres pierwotny.
**Rozmiar:** M. **Zależności:** 13b. Generator (Bogus, deterministyczny seed) pełnego roku działalności (kontrahenci, dokumenty, KPiR, VAT, ZUS, ŚT, pojazd, wyciągi) przez komendy aplikacji; `FakeKsefGateway`, fałszywe Biała Lista/VIES/NBP; flaga instancji `Demo:Enabled` (baner w odpowiedziach API, blokada integracji zewnętrznych, reset co N godzin); używany w E2E i DAST (14a może użyć wcześniejszej, prostszej wersji generatora z 14b).

### Etap 24 — [OPCJA] Zadania cykliczne (faktury abonamentowe)
**Status: zrobione (ADR-104).** Automat nie wysyła do KSeF — inaczej niż w zakresie pierwotnym poniżej.
**Rozmiar:** M. **Zależności:** 06b. Agregat `SzablonCykliczny` (dokument wzorcowy, harmonogram (cron/miesięcznie w dniu N), okres usługi w tytule, automatyczne zatwierdzenie tak/nie, automatyczna wysyłka KSeF/e-mail tak/nie), job generujący (idempotentny per okres), powiadomienia; endpointy CRUD + `POST .../uruchom-teraz`. Zabezpieczenie: domyślnie tworzy szkice (zatwierdzenie automatyczne wymaga jawnej konfiguracji Ownera).

### Etap 25 — [OPCJA] Raport zgodności dla kontroli
**Rozmiar:** M. **Zależności:** 13b. Pakiet ZIP dla okresu: KPiR (PDF/CSV), ewidencje VAT, pliki JPK z potwierdzeniami, UPO KSeF, XML faktur, wykaz ŚT, ewidencje przebiegu, eksport audytu z weryfikacją łańcucha (raport weryfikacji + hash głowy), manifest z hashami; podpis HMAC/opcjonalnie podpis kwalifikowany (BACKLOG); `POST /api/v1/raport-zgodnosci` (step-up, zadanie w tle), uprawnienie [DlaAudytora].

### Etap 26 — [OPCJA] Tryb lokalny single-user na SQLite
**Rozmiar:** L. **Zależności:** 14b. **Najpierw ADR-040** z kosztami: osobny zestaw migracji (projekt `MojeKpir.Infrastructure.Sqlite.Migrations`), brak RLS (tryb wymusza pojedynczego tenanta — konfiguracja odrzuca drugiego tenanta), brak `SKIP LOCKED` (outbox z pojedynczym procesorem), brak `jsonb`/`pg_trgm`/FTS (alternatywy: JSON text, FTS5), Quartz RAMJobStore lub SQLite store, różnice typów (decimal jako TEXT z konwerterem — precyzja!), podwójny koszt testów (macierz providerów w CI). Implementacja tylko po akceptacji kosztów; `IDbProviderStrategy` dla SQLite; testy całej suity w macierzy.

### Etap 27 — [OPCJA] Self-contained publish jako usługa
**Rozmiar:** S. **Zależności:** 15b. `dotnet publish -r win-x64|linux-x64 --self-contained` z `UseWindowsService`/`UseSystemd`, skrypty instalacji usługi, konfiguracja (PostgreSQL zewnętrzny lub 26), workflow release z artefaktami i sumami SHA-256, podpis artefaktów (opcjonalnie), dokumentacja instalacji.


### Etap 28a — Pluginy jako osobne DLL (rozszerzalność bez rekompilacji rdzenia)
**Rozmiar:** M. **Zależności:** 02e. **ADR-045.** Projekt `MojeKpir.Extensions.Abstractions` (kontrakt `ExtensionContract.Version`, `IModule`, manifest `plugin.json`), `PluginLoader` z katalogu `Plugins:Directory` (allow-lista `Plugins:Allowed`, zgodność wersji kontraktu, opcjonalny SHA-256, izolowany `AssemblyLoadContext`, `Plugins:FailFast`), plugin przykładowy `samples/MojeKpir.Plugin.Hello`, `tests/MojeKpir.Plugins.Tests`, `docs/EXTENDING.md`. Punkty rozszerzeń „pola własne” i „akcje/przyciski z rejestru” — osobne etapy (BACKLOG O-28a-1).
### Etap 28c — Dostosowanie akcji (przycisków), akcje własne i gotowość do publikacji
**Rozmiar:** L. **Zależności:** 04a, F2, 02c. **ADR-047** (dostosowania i akcje własne), **ADR-048** (licencja source-available). Backend: potok `IActionCatalog.ForAsync` (dostawcy → filtr uprawnień i stanu → `IActionCustomizer`), `ResourceAction` z polami prezentacyjnymi, rejestr `IActionResourceDescriptor`, tabele `akcje_dostosowania` (firma/użytkownik) i `akcje_wlasne` (RLS), endpointy `/api/v1/akcje/{katalog,dostosowania,wlasne}`, typ `webhook` (HTTPS, allowlista instancji, ochrona SSRF/DNS rebinding, HMAC, sekret szyfrowany, outbox, audyt) i rejestr `ICustomActionHandler` (nowy typ = nowy plik/plugin); uprawnienia `akcje.*`. Frontend: pasek akcji honoruje etykietę/kolejność/grupę/ikonę/potwierdzenie/skrót/styl; edytor `/ustawienia/akcje`. Publikacja: `LICENSE` (PolyForm Small Business 1.0.0, tymczasowo), `NOTICE`, README, `CONTRIBUTING.md` (DCO/CLA), `CODE_OF_CONDUCT.md`, szablony GitHub, `docs/QUICKSTART.md`. Testy: authz/walidacja/happy path, dostosowanie nie nadaje uprawnień, SSRF (tabela adresów), podpis HMAC, izolacja tenantów. DoD: patrz BACKLOG O-28c-1/O-28c-2.
### Etap 28b — Pola własne (cechy) per tenant
**Rozmiar:** L. **Zależności:** 04 (Kontrahenci), 02e (szyfrowanie), ADR-044 (metadane UI). **ADR-046.** Definicje pól w danych (tabela `pola_wlasne_definicje`, agregat `DefinicjaPola`, nigdy nie usuwana — archiwizacja), wartości w kolumnie JSONB `pola_wlasne` encji-hosta z indeksem GIN. Rejestr typów `IFieldType` (tekst, tekst długi, liczba całkowita/dziesiętna, bool, data, kwota z walutą, wybór, wielokrotny wybór, referencja, e-mail, URL) wykrywany skanem assembly (nowy typ = nowy plik; pluginy tak samo). Kontrakt `ICustomFieldsHost` (jedna encja = jeden plik); pierwszy adopter: Kontrahent. Walidacja wg aktywnych definicji, pola wrażliwe szyfrowane kopertowo, audyt z maską, filtrowanie i sortowanie `polaWlasne.<klucz>[.op]` (parametryzowane), dynamiczne metadane UI. Endpointy `pola-wlasne/definicje` (CRUD, archiwizacja, kolejność) i `pola-wlasne/typy`; uprawnienia `pola-wlasne.odczyt` / `pola-wlasne.zarzadzanie`. **DoD:** testy typów, authz, walidacji, izolacji tenantów, współbieżności, niezmienności typu po zapisaniu wartości, archiwizacji, indeksu GIN; `docs/CUSTOM-FIELDS.md`. Luki → BACKLOG O-28b-*.


### Etap 13a (rdzeń) — Załączniki: magazyn, wersje, retencja, wyszukiwanie, skaner AV
**Rozmiar:** M. **Zależności:** 02c (szyfrowanie), 02e (izolacja), 04a (pierwszy adopter), ADR-047 (akcje). **ADR-049.** Agregat `Zalacznik` + `WersjaZalacznika` przypięte do dowolnego właściciela (typ + id), port `IFileStorage` z magazynem lokalnym (klucz = tenant + SHA-256, ochrona path traversal), szyfrowanie kopertowe plików (klucz pliku owinięty DEK tenanta, AES-GCM w porcjach), upload z limitem rozmiaru i typem po sygnaturze, SHA-256 weryfikowany przy odczycie, wersjonowanie, usunięcie miękkie i retencja, wyszukiwanie po właścicielu/nazwie/typie, port `IVirusScanner` (no-op + ClamAV). Endpointy `/api/v1/zalaczniki`; uprawnienia `zalaczniki.*`; adopter Kontrahent (właściciel + akcje w `_actions` przez `IActionResourceExtension`). **Poza zakresem (→ 05d i BACKLOG O-13a-*):** PDF i e-mail, powiązania z dokumentami, S3/MinIO, czyszczenie fizyczne po retencji, upload strumieniowy dużych plików, UI w SPA.

---

## 8. Frontend (Angular, `web/`)

### 8.1 Założenia wspólne dla etapów F
- Monorepo: `web/` obok `src/`. Angular (wersja z V-29), standalone components, signals, `ChangeDetectionStrategy.OnPush` wszędzie, TypeScript `strict` + `strictTemplates` + `noUncheckedIndexedAccess`, ESLint (`angular-eslint`, reguły a11y szablonów) + Prettier, Angular Material + CDK (ADR-041), klient API z NSwag (ADR-043).
- **Backend-driven UI (ADR-044):** przyciski wyłącznie z `_actions` (etykieta, `enabled`, `disabledReason` jako tooltip/tekst, potwierdzenie dla akcji oznaczonych w metadanych), formularze wyłącznie z metadanych pól, listy z metadanych list, menu z `INavigationProvider`. **Zero reguł typu „jeśli status == X pokaż przycisk”** — reguła ESLint/test: zakaz porównań z wartościami statusów domenowych w szablonach i komponentach feature'ów (lista enumów statusów generowana z OpenAPI, test wyszukuje ich użycia poza warstwą prezentacji etykiet). Widoki specjalistyczne (np. tabela pozycji faktury, edytor kolumn KPiR) to **komponenty renderujące typy pól**, nie logika biznesowa.
- **Bezpieczeństwo:** brak tokenów w `localStorage`/`sessionStorage`/pamięci JS (sesja cookie przez BFF — 02f), interceptor dodający `X-CSRF`, `Idempotency-Key` (UUID generowany per intencja użytkownika, ponawiany przy retry) i `If-Match` (z `ETag`); brak `innerHTML`/`bypassSecurityTrust*` (reguła lint), Trusted Types, CSP z nonce (`ngCspNonce`), brak zewnętrznych CDN (fonty i ikony w bundlu), pobieranie plików przez `blob` z `Content-Disposition`, wylogowanie przy 401, obsługa 403 `mfa_wymagane` → kreator MFA.
- **i18n:** `@angular/localize`, locale `pl` (formaty liczb, dat, waluty przez `LOCALE_ID=pl`), wszystkie teksty UI w plikach tłumaczeń; etykiety domenowe przychodzą z backendu (metadane — już po polsku).
- **a11y (WCAG 2.1 AA):** komponenty Material/CDK, focus management w dialogach, etykiety pól z metadanych powiązane z kontrolkami, komunikaty błędów `aria-live`, kontrast motywu, nawigacja klawiaturą; testy `@axe-core/playwright` na każdym widoku w e2e (0 naruszeń poziomu serious/critical).
- **Testy:** jednostkowe (serwisy, silnik metadanych, interceptory, pipes kwot), komponentowe (Angular Testing Library — licencja MIT), e2e Playwright na stacku compose z danymi demo/seed (scenariusze happy path + authz: Viewer nie widzi akcji edycyjnych, obcy tenant 404).
- **DoD etapu F:** `ng lint`, `ng test`, `ng build --configuration production` bez ostrzeżeń, e2e + axe zielone, budżety bundla (`angular.json` budgets) spełnione, klient API aktualny, brak twardych reguł widoczności (test), PROGRESS zaktualizowany.
- Branch: `etap-FNN-nazwa` (np. `etap-F02-silnik-metadanych`).

### 8.2 Etapy F

| Etap | Nazwa | Rozm. | Zależy od (backend) | Może iść równolegle z |
|---|---|---|---|---|
| F0 | Szkielet `web/`, CI, klient API, i18n, a11y-lint, Playwright | M | 01b (snapshot OpenAPI), 00c | 02a–02e |
| F1a | Shell aplikacji, logowanie/rejestracja/reset, MFA, step-up, sesje, przełączanie firmy | L | 02f | 03a, 03b |
| F1b | Administracja firmy: członkowie, zaproszenia, role własne, klucze API, przeglądarka audytu | M | F1a, 02b–02d | 04a |
| F2 | Silnik backend-driven UI: renderer `_actions`, dynamiczne formularze i listy, obsługa ProblemDetails, kontrolki typów pól | L | F1a, 04a (pierwsze metadane) | 04b, 05a |
| F3 | Firma (profil, ustawienia z osią czasu, ulgi, stan początkowy, rachunki), reguły (podgląd), kontrahenci + Biała Lista/VIES | M | F2, 04b | 05a–05b |
| F4a | Faktury sprzedaży: lista, formularz z pozycjami, korekty, zaliczkowe/końcowe, proformy, waluty | L | F3, 05b | 05c–05d |
| F4b | Zakupy i dowody, kategorie, duplikaty, załączniki (upload/podgląd), PDF, wysyłka e-mail, serie numeracji | L | F4a, 05d | 06a–06b |
| F5 | KSeF: połączenie, wysyłki, sesje/UPO, import zakupów, offline/awaryjny, uzgodnienia | M | F4b, 06c | 07a |
| F6 | KPiR: bufor, księga, storno/korekty, okresy (zamknięcie/odblokowanie), spis z natury, wydruk/eksport, JPK_PKPIR + archiwum JPK + wysyłka do MF (UPO, statusy), kreator importu stanu otwarcia | L | F5, 07d | 08a |
| F7 | VAT: ewidencje, oznaczenia JPK, rozliczenia, limit zwolnienia, JPK_V7, VAT-UE | M | F6, 08b | 09a |
| F8 | ZUS, zaliczki PIT (z rozbiciem obliczeń), straty/ulgi, projekcja, symulator form | L | F7, 09c | 10a |
| F9 | Środki trwałe (plan amortyzacji, KŚT), pojazdy (leasing, ewidencja przebiegu, limity), JPK_ST | L | F8, 10c | 11a |
| F10 | Rozrachunki, płatności, noty/wezwania, import wyciągów i dopasowania, paczki przelewów (BEC: step-up) | L | F9, 11c | 12a |
| F11 | Raporty (katalog z parametrami z metadanych, eksporty, zadania asynchroniczne), kalendarz, powiadomienia in-app, webhooki | M | F10, 12b | 13a |
| F12 | Załączniki pełne (wersje, wyszukiwanie, retencja), backup/restore, RODO | L | F11, 13b | 14a |
| F13 | Hardening frontendu: audyt WCAG 2.1 AA, CSP/Trusted Types, ZAP na UI, wydajność (Lighthouse, budżety), testy e2e regresji całej aplikacji | M | F12, 14a | 14b, 15a |
| F14 | Ryczałt: ewidencja przychodów, zaliczki, JPK_EWP | M | F13, 16b | — |
| F-OPT | UI etapów opcjonalnych (AI propozycje z akceptacją, portal księgowej, skrzynka wpływu, zdrowie księgi, symulator co-jeśli, webhooki wychodzące, zadania cykliczne, raport zgodności) — jako część danego etapu opcjonalnego (osobna sesja F po sesji backendu) | M/etap | odpowiedni etap 17–25 | — |

**Równoległość:** F0 można realizować od razu po 01b (równolegle z całym blokiem 02). Od F1a każdy etap F realizuje widoki dla etapu backendu, który właśnie się zakończył, równolegle z kolejnym etapem backendu (pipeline „backend N, frontend N−1”). Warunek: snapshot OpenAPI etapu backendu jest scalony do `main`. Jedna sesja = jeden etap (backend albo F), nie mieszać w jednej sesji.

### 8.3 Szczegóły etapów F (cel · zakres · bezpieczeństwo · testy · DoD)

**F0 — Szkielet.** `ng new` (standalone, routing, SCSS, SSR wyłączone — SPA za BFF), struktura: `web/src/app/core` (interceptory, auth, kontekst, nawigacja, obsługa błędów), `shared` (kontrolki, pipes `kwota`, `data`), `metadata-engine` (puste do F2), `features/*` (lazy routes per moduł), `api/generated` (NSwag). `nswag.json` + skrypt `npm run api:generate` (wywołuje `dotnet nswag`); `proxy.conf.json` dla `ng serve` → API lokalne (ten sam origin w dev). Konfiguracja `@angular/localize` (pl), `LOCALE_ID`, motyw Material (kontrast AA), ESLint (+ zakazy: `innerHTML`, `bypassSecurityTrust*`, `localStorage`/`sessionStorage` w `core/auth`), Prettier, test runner, Playwright (`web/e2e`, axe). CI: `.github/workflows/web.yml` (Node LTS z `.nvmrc`, `npm ci`, lint, test z pokryciem, build prod, sprawdzenie aktualności klienta API vs `docs/api/openapi-v1.json`, `npm audit --audit-level=high`, Playwright e2e na compose w osobnym jobie), Dependabot `npm` (`/web`), CodeQL `javascript-typescript`. Dockerfile: etap `node` budujący `web/` → kopiowany do `wwwroot` API (02f). ADR-041, ADR-043; V-29. Komendy `web/` (np. `npm ci`, `npm run lint`, `npm test`, `npm run build`, `npm run api:generate`, `npx playwright test`) dopisane do sekcji „Komendy” w `CLAUDE.md` (zgoda Q-15; miejsce zarezerwowane). DoD: pusta aplikacja z ekranem startowym przechodzi lint/test/build/e2e/axe.

**F1a — Shell i uwierzytelnianie.** Layout (toolbar z przełącznikiem firmy, menu z `GET /api/v1/me/nawigacja`, obszar treści, powiadomienia — placeholder do F11), strony: logowanie, MFA (kod/recovery), rejestracja, potwierdzenie e-mail, reset hasła, konto (zmiana hasła/e-mail, sesje i urządzenia z odwołaniem), konfiguracja MFA (QR z URI `otpauth://` renderowany lokalnie — biblioteka QR do ADR-006, kody odzyskiwania do pobrania), step-up dialog wywoływany automatycznie przy 403 `step_up_wymagany` i ponowienie żądania, przełączanie firmy (`/bff/switch-tenant` → przeładowanie kontekstu), tworzenie firmy. Guardy oparte na `kontekst` (nie na rolach w kodzie). Anty-enumeracja zachowana w komunikatach UI. Testy: e2e pełnego przepływu z MFA (TOTP generowany w teście ze znanego sekretu konta testowego), axe, brak tokenów w storage (test e2e sprawdza `localStorage`/`sessionStorage`/cookies dostępne z JS).

**F1b — Administracja firmy.** Członkowie, zaproszenia (w tym akceptacja zaproszenia z linku e-mail), role własne (wybór uprawnień z katalogu), klucze API (sekret pokazany raz, kopiowanie, ostrzeżenie), przeglądarka audytu (filtry, szczegóły przed/po z maskowaniem, weryfikacja łańcucha). Wszystkie przyciski z `_actions`.

**F2 — Silnik backend-driven UI.** `ActionBarComponent` (renderuje `_actions`, wykonuje `method`+`href`, dodaje `Idempotency-Key`/`If-Match`, potwierdzenia, obsługa `disabledReason`), `DynamicFormComponent` (z `FieldMetadata`: typed reactive forms budowane dynamicznie, walidatory klienta z metadanych jako UX — backend pozostaje źródłem prawdy, ewaluacja `visibleWhen/requiredWhen`, sekcje, kolekcje wierszy, kontrolki: tekst, NIP (maska + suma kontrolna jako podpowiedź), IBAN, kwota (string decimal, separator `,` w UI ↔ `.` w API), data (`DateOnly`), enum, lookup (autocomplete z endpointu), boolean, textarea), `DynamicListComponent` (kolumny/filtry/sortowania z metadanych, paginacja kursorowa, zapamiętanie filtrów per użytkownik w `localStorage` — tylko preferencje UI, nigdy dane), mapowanie ProblemDetails (`errors` → pola, `code` → komunikat i18n, `traceId` do zgłoszenia), obsługa 409/412/428 (konflikt współbieżności: odśwież i pokaż różnice). Pierwszy konsument: kontrahenci (prosty CRUD). Testy: jednostkowe silnika (macierz typów pól i warunków), komponentowe, e2e na kontrahentach; test „brak twardych reguł”.

**F3–F12 — Moduły.** Każdy etap: trasy lazy per moduł, listy i formularze przez silnik F2, widoki specjalistyczne tylko jako renderery typów (np. `PozycjeFakturyComponent` = kolekcja wierszy z metadanych z podsumowaniem liczonym **przez backend** — endpoint przeliczenia szkicu lub zapis i odświeżenie; brak rachunku VAT w przeglądarce poza podglądem UX oznaczonym jako szacunkowy), pobieranie plików (PDF, CSV, XLSX, JPK, UPO, backup) przez `blob`, upload przez multipart z paskiem postępu i walidacją rozmiaru/typu (backend decyduje), długie operacje (202 + polling statusu zadania), e2e happy path + Viewer/Accountant różnice w akcjach (wynikające z `_actions`), axe na każdym widoku. Szczególne wymagania: F4a — podgląd XML FA(3) tylko do odczytu, F5 — wyraźne oznaczenie środowiska KSeF (Test/Demo/Prod) w UI z kontekstu, F6 — odblokowanie okresu ze step-up i uzasadnieniem, F8 — prezentacja „krok po kroku” obliczeń z odwołaniami do reguł i źródeł + zastrzeżenie o doradcy podatkowym, F10 — paczki przelewów: ostrzeżenia Biała Lista/MPP/BEC jako blokujące komunikaty z `_actions` (akceptacja ryzyka tylko gdy akcja dostępna), F12 — restore z ostrzeżeniami i step-up.

**F13 — Hardening.** Audyt WCAG 2.1 AA (automatyczny axe + checklista ręczna: klawiatura, czytnik ekranu NVDA na kluczowych ścieżkach, kontrast, powiększenie 200%, reflow 320px), raport w `docs/A11Y.md`; CSP bez `unsafe-inline`/`unsafe-eval` zweryfikowana w produkcyjnym buildzie, Trusted Types włączone, ZAP baseline/AJAX spider na UI, Lighthouse (performance/a11y/best practices) z progami w CI, budżety bundla, przegląd zależności npm i licencji (SBOM npm w CycloneDX). Zaktualizowany THREAT-MODEL (przeglądarka).

**F14 — Ryczałt.** Widoki ewidencji przychodów, okresów, zaliczek ryczałtu i JPK_EWP — przez silnik F2, menu z `INavigationProvider` modułu Ryczałt (dowód OCP także w UI: brak zmian w kodzie innych feature'ów poza rejestracją trasy lazy z manifestu modułów — rekomendacja: lista tras budowana z nawigacji backendu + mapa `kod modułu → loadChildren`).

---

## 9. Macierz pokrycia SPEC §8 → etapy

Kolumna „F” — etap frontendu prezentujący funkcję.

| SPEC | Funkcja / element | Backend | F |
|---|---|---|---|
| 8.1 | Rejestracja, logowanie | 02a (+02f cookie) | F1a |
| 8.1 | Odzyskiwanie hasła | 02a | F1a |
| 8.1 | MFA TOTP, kody odzyskiwania, wymuszenie dla Owner/Accountant | 02d | F1a |
| 8.1 | Zarządzanie sesjami i urządzeniami | 02a, 02f | F1a |
| 8.1 | Zaproszenia do firmy z rolą | 02b | F1b |
| 8.1 | Przełączanie kontekstu firmy | 02b, 02f | F1a |
| 8.1 | Zarządzanie rolami i uprawnieniami (role własne) | 02b | F1b |
| 8.1 | Klucze API (scoped, hashowane, wygasanie) | 02d | F1b |
| 8.1 / §5 | Multi-tenancy: filtry, interceptor, RLS, testy izolacji, IgnoreTenantFilter | 02b | — |
| 8.2 | Profil (NIP, REGON, nazwa, adres, PKD, rachunki) | 03b | F3 |
| 8.2 | Forma opodatkowania z historią i datą obowiązywania | 03b (ryczałt: 16a) | F3 |
| 8.2 | Status VAT, okres VAT (M/K) | 03b | F3 |
| 8.2 | Rozliczenia PIT M/K | 03b, 09b | F3, F8 |
| 8.2 | Ulgi (ulga na start, Mały ZUS Plus itd.) | 03b, 09a | F3, F8 |
| 8.2 | Rok podatkowy | 03b | F3 |
| 8.2 | Saldo/stan początkowy | 03b (import: 07a; cele 07b, 10a, 11a) | F3, F6 |
| 8.2 | Konfiguracja numeracji dokumentów | 05a | F4b |
| 8.3 | CRUD z walidacją NIP, wyszukiwanie | 04a | F2, F3 |
| 8.3 | Biała Lista VAT (cache, offline), VIES | 04b | F3 |
| 8.3 | Historia zmian, oznaczenia, rachunki kontrahenta | 04a | F3 |
| 8.3 | Ostrzeżenie o rachunku spoza Białej Listy | 04b, 11c | F3, F10 |
| 8.4 | Faktura VAT, stawki 23/8/5/0/zw/np (wartości z reguł) | 05a, 03a | F4a |
| 8.4 | Korekty in plus/in minus | 05b | F4a |
| 8.4 | Zaliczkowe i końcowe | 05b | F4a |
| 8.4 | Proforma (niezaksięgowana) | 05b | F4a |
| 8.4 | Waluty obce, kurs NBP z dnia poprzedzającego | 05b | F4a |
| 8.4 | MPP, odwrotne obciążenie, WDT/WNT/eksport/import usług | 05b, 05c (WNT/import usług — zakup), 08a | F4a, F4b |
| 8.4 | Dokumenty zakupu: faktury (KSeF i ręczne), rachunki, paragony z NIP, dowody wewnętrzne, noty, wyciągi, umowy zlecenia/o dzieło | 05c, 06c | F4b, F5 |
| 8.4 | Rejestr typów dokumentów (rozszerzalny) | 05a (+05b, 05c) | F2, F4a |
| 8.4 | Cykl życia i statusy | 05a, 07a, 11a | F4a |
| 8.4 | Numeracja bez luk | 05a | F4b |
| 8.4 | PDF (wydruk i wizualizacja KSeF), szablony | 05d, 06b | F4b, F5 |
| 8.4 | Wysyłka e-mailem | 05d | F4b |
| 8.4 | Duplikaty (wykrywanie) i duplikat faktury | 05c, 05a/05d | F4b |
| 8.4 | Załączniki | 05d, 13a | F4b, F12 |
| 8.5 | Uwierzytelnianie (token, certyfikat) | 06b | F5 |
| 8.5 | Pobieranie faktur zakupowych (inkrementalne, z kontynuacją) | 06c | F5 |
| 8.5 | Wysyłka FA(3), walidacja XSD, mapowanie FA(3) ↔ domena | 06a, 06b | F5 |
| 8.5 | UPO, statusy sesji | 06b | F5 |
| 8.5 | Offline24 / awaryjny | 06c | F5 |
| 8.5 | Retry z backoffem, dead-letter | 06b, 01c | F5 |
| 8.5 | Niemutowalny XML źródłowy, numer KSeF na dokumencie i we wpisie KPiR | 06a, 06b, 07a | F4a, F6 |
| 8.5 | Rozbieżności/uzgodnienia KSeF vs księga | 06c, 07a, 12a | F5 |
| 8.5 | Środowiska test/demo/prod konfiguracją | 06b | F5 |
| 8.6 | Wzór KPiR od 2026 (numer KSeF, identyfikator kontrahenta) | 07a (V-01) | F6 |
| 8.6 | Auto-księgowanie z dokumentów + ręczna korekta kolumny | 07a | F6 |
| 8.6 | Bufor → księga, numeracja ciągła | 07a | F6 |
| 8.6 | Zamknięcie miesiąca/roku, blokada zamkniętych okresów | 07a, 07b | F6 |
| 8.6 | Storno i korekty | 07a | F6 |
| 8.6 | Spis z natury, remanent początkowy/końcowy | 07b (+03b stan początkowy) | F6 |
| 8.6 | Memoriał/kasowa | 07b | F6 |
| 8.6 | Koszty uznawalne/nieuznawalne, limity | 07b, 10b, 11a | F6, F9, F10 |
| 8.6 | Wydruk/eksport księgi (PDF, CSV) | 07b | F6 |
| 8.6 | JPK_PKPIR (generacja, walidacja, archiwizacja) | 07c | F6 |
| 8.6–8.10, §1 | Wysyłka JPK do MF (PKPIR, V7, ST, EWP), UPO, statusy — decyzja właściciela Q-01 | 07d (+08b, 10c, 16b) | F6, F7, F9, F14 |
| 8.7 | Ewidencja sprzedaży i zakupów | 08a | F7 |
| 8.7 | Odliczenia 100/50/0% | 08a, 10b | F7, F9 |
| 8.7 | Kasowy VAT | 08a, 11a | F7 |
| 8.7 | Korekty VAT | 08a | F7 |
| 8.7 | JPK_V7M/V7K z GTU/procedurami/oznaczeniami, walidacja XSD, część deklaracyjna | 08b | F7 |
| 8.7 | VAT-UE | 08b | F7 |
| 8.7 | Kwota do wpłaty/zwrotu, przeniesienie nadwyżki | 08a | F7 |
| 8.7 | Monitoring limitu zwolnienia z VAT i ostrzeżenia | 08a, 12b | F7, F11 |
| 8.8 | Zaliczki M/K (skala, liniowy) | 09b | F8 |
| 8.8 | Składki zdrowotna i społeczne wg formy | 09a, 09b | F8 |
| 8.8 | Kwota wolna/zmniejszająca, progi | 09b | F8 |
| 8.8 | Straty z lat ubiegłych, ulgi | 09b | F8 |
| 8.8 | Symulator skala/liniowy/ryczałt | 09c | F8 |
| 8.8 | Projekcja roczna, model pod PIT-36/36L, eksport pod zeznanie | 09b | F8 |
| 8.9 | Kalendarz i wyliczenie składek (pełne, preferencyjne, Mały ZUS Plus, ulga na start) | 09a | F8 |
| 8.9 | Zdrowotna wg formy | 09a (ryczałt: 16a) | F8, F14 |
| 8.9 | Historia opłaconych składek powiązana z bankiem | 09a, 11b | F8, F10 |
| 8.9 | Przypomnienia | 12b | F11 |
| 8.9 | Stawki i podstawy jako reguły z datą | 03a, 09a | — |
| 8.10 | Ewidencja i wykaz ŚT/WNiP, KŚT | 10a | F9 |
| 8.10 | Metody amortyzacji (liniowa, jednorazowa/de minimis, degresywna) | 10a | F9 |
| 8.10 | Plany i naliczenia miesięczne, zmiany wartości, likwidacja/sprzedaż | 10a | F9 |
| 8.10 | Powiązanie z fakturą zakupu i wpisem KPiR | 10a, 07a | F9 |
| 8.10 | JPK_ST | 10c | F9 |
| 8.11 | Ewidencja pojazdów, sposób użytkowania | 10b | F9 |
| 8.11 | Limity i proporcje (VAT 50/100, koszty 20/75/100) | 10b, 03a | F9 |
| 8.11 | Leasing (opłata wstępna, raty, wykup) | 10b | F9 |
| 8.11 | Ewidencja przebiegu | 10b | F9 |
| 8.11 | Pojazd prywatny używany w firmie (kilometrówka/ewidencja przebiegu — decyzja Q-13) | 10b (V-10, BACKLOG P-01) | F9 |
| 8.11 | Limit wartości dla amortyzacji i rat leasingu | 10b | F9 |
| 8.12 | Zobowiązania/należności, statusy, płatności częściowe | 11a | F10 |
| 8.12 | Różnice kursowe z automatycznymi kursami NBP (decyzja Q-08) | 11a (+05b NBP, 07a wpis KPiR) | F10 |
| 8.12 | Import wyciągów (CSV/MT940, rejestr parserów) | 11b | F10 |
| 8.12 | Automatyczne parowanie z oceną pewności, ręczne dopasowanie | 11b | F10 |
| 8.12 | Noty odsetkowe, wezwania do zapłaty (szablony) | 11a | F10 |
| 8.12 | Kontrola limitu płatności gotówkowych | 11a | F10 |
| 8.12 | Paczki przelewów (Elixir-O), ostrzeżenia Biała Lista i MPP | 11c | F10 |
| 8.13 | Przychody/koszty (okres, kontrahent, kategoria) | 12a | F11 |
| 8.13 | P&L uproszczony, cashflow, należności przeterminowane | 12a | F11 |
| 8.13 | Zestawienia VAT, podsumowania PIT, rok do roku | 12a | F11 |
| 8.13 | Eksporty CSV/XLSX/PDF; rejestr definicji raportów | 12a | F11 |
| 8.14 | Kalendarz podatkowy z reguł (VAT, PIT, ZUS, JPK, odpisy) | 12b | F11 |
| 8.14 | Przypomnienia z wyprzedzeniem, kanały e-mail/webhook/in-app | 12b | F11 |
| 8.14 | Potwierdzenie „wykonane”, eskalacje | 12b | F11 |
| 8.15 | Magazyn plików per tenant, powiązania z dokumentami | 05d | F4b |
| 8.15 | Wersjonowanie, retencja, szybkie wyszukiwanie | 13a | F12 |
| 8.15 | Hash integralności | 05d, 13a | — |
| 8.16 | Przeglądarka audytu | 02c | F1b |
| 8.16 | Pełny eksport/backup tenanta (szyfrowany) i restore | 13b | F12 |
| 8.16 | Import z innych programów (CSV, mapowanie, kreator) | **odłożony** — `docs/BACKLOG.md` „Odłożone funkcje” (Q-12); mechanizm `IImportTarget` gotowy w 07a | — |
| 8.16 | Import stanu otwarcia | 07a (model: 03b; cele: 07b, 10a, 11a) | F6 |
| 8.17 | Ekstrakcja z PDF/skanów (`ITextExtractor`) | 17a [opcja] | F-OPT |
| 8.17 | Propozycje kategorii/kolumny KPiR/procentu odliczenia z uzasadnieniem | 17a [opcja] | F-OPT |
| 8.17 | Wykrywanie duplikatów i anomalii | 17b [opcja] (duplikaty regułowe: 05c) | F-OPT |
| 8.17 | Pytania w języku naturalnym przez MCP (tylko odczyt) | 17c [opcja] | — |
| 8.17 | Zapis: propozycja modelu vs decyzja człowieka; Ollama domyślnie | 17a [opcja] | F-OPT |
| §7 | RODO: eksport, anonimizacja, rejestr czynności | 13b | F12 |
| §7 | Szyfrowanie w spoczynku, audit log z hash chain | 02c | F1b |
| §9.9 | Test rozszerzalności (typ dokumentu, akcja, raport w osobnym assembly) | 01c, 05a, 12a | — |
| §12 | Pomysły 1–10 | 18, 19, 17c, 20, 21, 11c (pkt 6), 23, 22, 24, 25 | F-OPT |
| §1 | Ryczałt + JPK_EWP | 16a, 16b | F14 |

Sprawdzenie: każdy podpunkt 8.1–8.17 ma co najmniej jeden etap backendu; 8.17 jest opcjonalny zgodnie ze SPEC; import z innych programów (8.16) odłożony decyzją właściciela (BACKLOG).

---

## 10. Pytania do właściciela — rozstrzygnięcia

Stan na 2026-11-26. Identyfikatory Q-xx jak w `docs/BACKLOG.md` (tam pełna treść i status).

**Rozstrzygnięte (2026-11-26):**
- **Q-01 Wysyłka JPK do MF** — TAK w v1 (JPK_PKPIR, JPK_V7, JPK_ST, później JPK_EWP): nowy etap **07d** (`IJpkGateway`, fake + bramka MF, autoryzacja, UPO, statusy; ADR-045, V-28).
- **Q-02/Q-03 Biblioteka PDF** — QuestPDF Community, wyłącznie za portem `IPdfRenderer` (adapter w Infrastructure, test architektury); PDFsharp odrzucony (ADR-028, 05d).
- **Q-04 MT938/MT940** — przyjęta rekomendacja: MT940; lista banków niewskazana, profile CSV jako dane (11b).
- **Q-05 Uprawnienia** — permission per zasób + akcja, łączone w role, role własne tenanta w v1, role systemowe jako szablony/seed, katalog z modułów przez `IModule` (3.3, ADR-016, 02b).
- **Q-06 Zakres historyczny reguł** — przyjęta rekomendacja: bieżący i poprzedni rok, kolejne jako dane (03a).
- **Q-08 Różnice kursowe** — TAK w v1, kursy NBP pobierane automatycznie (11a, V-30).
- **Q-10 Token KSeF** — brak; 06b z adapterem fake/offline, integracja z testowym KSeF warunkowa po otrzymaniu tokenu.
- **Q-11 Chmura** — priorytet: lokalnie (docker compose); Terraform dla Azure przygotowany w 15b bez wdrażania.
- **Q-12 Import z innych programów** — odłożony (BACKLOG „Odłożone funkcje”, etap 13c wyłączony); import stanu otwarcia → 07a.
- **Q-13 Pojazdy prywatne (kilometrówka)** — TAK w v1 (10b; mechanika limitu po V-10, BACKLOG P-01).
- **Q-14 Frontend** — Angular + TypeScript w `web/`, Angular Material, SPA serwowana przez API (ADR-041/042).
- **Q-15 `CLAUDE.md`** — zgoda; komendy dopisane, komendy `web/` dopisze F0.
- **Q-16 Akceptacja** — plan i ADR-001…ADR-009 zaakceptowane; MediatR wykluczony.

**Otwarte:**
1. **Q-07 Zakres ulg PIT/ZUS w v1** i obsługa zbiegu tytułów ZUS (rekomendacja: zbieg → BACKLOG) — przed 09a.
2. **Q-09 Usunięcie firmy** — natychmiastowe po pobraniu backupu (użytkownik przejmuje obowiązek przechowywania) czy dopiero po okresie retencji? — przed 13b.

## 11. Ryzyka globalne

| Ryzyko | Wpływ | Mitygacja |
|---|---|---|
| Zmiany przepisów/schem w trakcie realizacji (KSeF, JPK, wzór KPiR, zdrowotna) | przeróbki | reguły jako dane, XSD wersjonowane w repo, weryfikacja V-xx na starcie etapu, golden files |
| Rozjazd modelu dokumentu z FA(3) | przebudowa 05 | KSeF (06a) bezpośrednio po 05, model przechowuje stan przed/po korekt |
| Słabszy model implementujący gubi niezmienniki bezpieczeństwa | luki izolacji | manifest bezpieczeństwa i testy kompletności (RLS dla każdej tabeli, scenariusz dla każdego endpointu), szablon slice'a z testami |
| Rozmiar etapów L przekracza jedną sesję | niedokończone etapy | podział na slice'y, stan w PROGRESS, kontynuacja `-cd` |
| Licencje bibliotek (zmiany na komercyjne) | prawne/koszt | ADR-006, SBOM + raport licencji w CI, Dependabot z przeglądem |
| Utrata KEK lokalnie | nieodwracalna utrata danych | procedura backupu KEK, ostrzeżenia w README/OPERATIONS, test odtworzenia |
| Wydajność łańcucha audytu i RLS | spowolnienie | pomiary w 14b, indeksy z `tenant_id` |
| Frontend łamie zasadę backend-driven UI | dług, niespójność | ADR-044, test „brak twardych reguł”, przegląd PR |
| Pipeline „backend N / frontend N−1” rozjeżdża kontrakt | błędy integracji | snapshot OpenAPI + kontrola aktualności klienta NSwag w CI obu stron |

---

## 10. Zlecenia właściciela 2026-12-13 (po etapie 30 i 13c)

Rozszerzenie katalogu wzorowane na rozwiązaniach klasy ERP — zakres do doprecyzowania z właścicielem; wszystko bez wyliczeń podatkowych (te czekają na źródła V-xx).

- **Etap 32 — Katalog rozszerzony i magazyn:** wiele jednostek miary z przelicznikami, kody kreskowe EAN (walidacja sumy kontrolnej EAN-8/13, wiele kodów na pozycję), skanowanie (SPA: kamera przez BarcodeDetector API lub czytnik klawiaturowy; wyszukiwanie po EAN), zdjęcia pozycji (załączniki z miniaturami, kolejność, zdjęcie główne), kategorie (drzewo), cenniki (wiele cenników, waluty, od–do), warianty i zestawy (opcjonalnie), magazyny i stany (ruchy PZ/WZ/MM/RW/PW jako append-only dokumenty ruchu, stan = suma ruchów, rezerwacje, minimum/alert, wycena metodą do weryfikacji — BACKLOG), inwentaryzacja ze skanowaniem, integracja z kalendarzem/powiadomieniami (niski stan).
- **Etap 33 — Szkielet faktury z katalogu (bez wyliczeń VAT):** szkic dokumentu sprzedaży z pozycjami wybieranymi z katalogu (wyszukiwanie/skanowanie EAN), ceny z cennika, ilości i jednostki; wyliczenia podatkowe, numeracja ostateczna, KSeF i PDF dopiero po zweryfikowaniu V-07/V-25 (05a-2).
- **Etap 34 — Wymiana danych XML całego programu:** własny, wersjonowany format XML (XSD publikowany w repo) obejmujący kontrahentów, katalog, magazyn, ustawienia i pola własne; eksport i import (dry-run, mapowanie ID, idempotencja) jako nowy `IDataExchangeFormat` na szkielecie z 13c; zgodność z formatami innych programów tylko po dostarczeniu ich specyfikacji.

- **Etap 35 — Edytor układu interfejsu (zrobione, ADR-062, docs/UKLADY-UI.md):** układy formularzy i list jako dane per użytkownik/firma (wersjonowane, domyślny, „przywróć”), edytor drag&drop z klawiaturą i a11y: przenoszenie pól (siatka, lewo/prawo/góra/dół/środek), sekcje i zakładki, szerokości, ukrywanie, etykiety, kolumny list (kolejność, szerokość, widoczność, sortowanie domyślne), zapisywanie i udostępnianie układów; działa na każdym ekranie opartym na metadanych (ADR-044); serwer waliduje układ względem metadanych i uprawnień (ukrycie pola ≠ brak walidacji wymaganych pól — wymagane pole nie może zostać ukryte bez wartości domyślnej).
- **Etap 36 — Projektant raportów:** definicje raportów w danych (źródło, kolumny, filtry, grupowanie, sumy, układ wydruku, elementy: kod kreskowy/QR, obrazy, tekst), podgląd, eksport; na rejestrze z ADR-050.
- **Etap 37 — Własne typy dokumentów:** definicje typów dokumentów w danych (pola, sekcje, numeracja, szablon wydruku, stany, akcje), obok wbudowanych (przy 05a).

- **Etap 38 — Biuro rachunkowe i grupy użytkowników (ZROBIONY na branchu `etap-38-biuro`, ADR-063, docs/BIURO.md; luki O-38-*):** organizacja „Biuro” nad firmami-klientami, operatorzy, grupy i role, macierz dostępu biuro→klient, zaproszenie klienta firmy z ograniczonym wglądem, widok zbiorczy, audyt „w imieniu klienta”, izolacja RLS (zob. CLAUDE.md, scenariusz biura rachunkowego). Portal klienta (etap 18) korzysta z tego modelu.
- **Etap 38 — Biuro rachunkowe i grupy użytkowników:** organizacja „Biuro” nad firmami-klientami, operatorzy, grupy i role, macierz dostępu biuro→klient, zaproszenie klienta firmy z ograniczonym wglądem, widok zbiorczy, audyt „w imieniu klienta”, izolacja RLS (zob. CLAUDE.md, scenariusz biura rachunkowego). Portal klienta (etap 18) korzysta z tego modelu.

- **Etap 39a — backend wielojęzyczności: zrobiony (ADR-064, `docs/TLUMACZENIA.md`); etap 39b (frontend: przełącznik języka, katalogi SPA, wartości wielojęzyczne w danych) otwarty.**
- **Etap 39 — Wielojęzyczność (i18n/l10n):** katalogi tłumaczeń frontendu (Angular i18n/ICU lub biblioteka o permisywnej licencji — ADR), wybór języka użytkownika i firmy, tłumaczenia po stronie serwera (kody błędów, walidacja, e-maile, powiadomienia, nazwy uprawnień/ról, metadane UI), wartości wielojęzyczne w danych (etykiety pól własnych, akcji, układów, słowniki, szablony), pakiety językowe jako dane/pluginy z walidacją kompletności (test: brak brakujących kluczy w języku domyślnym), języki startowe: pl + en. Do wykonania po zmergowaniu etapów 31 i 35 (silnie dotykają frontendu), a wszystkie nowe etapy od teraz używają kluczy tłumaczeń.
### Etap 29 — Agent AI (lokalny, z planem i zatwierdzaniem)

Zrobione (ADR-065, docs/AGENT.md): moduł `MojeKpir.Agent` (sesje z RLS i szyfrowanym transkryptem, pętla narzędzi z limitami, `ILlmClient`: Ollama domyślnie / Anthropic opcjonalnie, plan → zatwierdzanie kroków → wykonanie jako użytkownik → potwierdzenie lub kompensacja), endpointy `/api/v1/agent`, panel SPA `/agent`, kompensatory kontrahentów. Luki: BACKLOG O-29-*.

## 12. Funkcje dla JDG (2026-12-15)

Etapy 40–50 (zeznanie roczne PIT, ewidencja wyposażenia, delegacje, raport kasowy, kasy fiskalne, RMK, pulpit przedsiębiorcy, ulga na złe długi VAT, OSS/IOSS, VAT-9M/VAT-8, mini-płace) oraz rozszerzenia 08a/08b/09a — opis, priorytety i kolejność: `docs/PLAN-FUNKCJE-JDG.md`. Weryfikacje V-31…V-38 w `docs/ZRODLA.md`.
