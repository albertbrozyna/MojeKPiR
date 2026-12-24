**Sesja nocna 2026-12-24: bez zmian w kodzie.** Lokalny `main` miał historię niespokrewnioną z `origin/main` (przepisaną) — zresetowano do `origin/main`. 06a zablokowany: oficjalne XSD FA(3) niedostępne z sesji (`crd.gov.pl` nie odpowiada przez proxy; repo CIRFMF/ksef-docs bez linku do schemy) — V-05/V-26 nie do zweryfikowania, nie zgaduję schemy. 07d czeka na V-28/P-03. Do właściciela: wgraj XSD FA(3) do `schemas/ksef/FA3/` (lub zweryfikuj V-05/V-26/V-28 lokalnie) albo wskaż inny etap.
**Sesja 2026-12-24: nowy wygląd (część etapu 25, ADR-093) zmergowany**: palety, tryb ciemny, panel boczny, pulpit. **W toku na osobnych branchach:** 06a (KSeF FA(3), ADR-090; blokada opisana niżej przez sesję nocną jest nieaktualna — XSD pochodzi z `CIRFMF/ksef-docs`), 10b (pojazdy, ADR-091), 11b-2 (parowanie wyciągów, ADR-092). **Potem bez twardych blokad:** 06b po 06a, 04b (V-13), 07d (V-28), 10c (V-04), 16b (JPK_EWP, po 16a — ryczałt, ADR-038, zrobiony), 11c, 10b-2. **Do właściciela:** akceptacja ADR 079–093, budżet GitHub Actions (CI nie działa), Q-07, O-09b-1, O-11a-10/11/16/17/21, przegląd bezpieczeństwa trybu biura (38). **Pilne w styczniu 2027:** stopy FP/FS i podstawa ryczałtu 2027 (O-09a-1, O-09a-2), stawki ryczałtu dla podmiotów powiązanych (O-16a-1).

**Sesja 2026-12-23 (dzień): 05b-1 (korekty, ADR-075), 05b-2 (waluty, ADR-076) 05b-3 (zaliczki, końcowa, proforma, ADR-077), 05b-4 (sprzedaż zagraniczna, ADR-085), 05b-5 (zakupy z zagranicy, ADR-086), 05c-1 (dokumenty zakupu, ADR-078) 05c-2 (korekty zakupu, dowody wewnętrzne, noty, ADR-080), 09a (składki ZUS, ADR-081), 09b (zaliczki PIT, ADR-082), 12b-2 (terminy VAT/ZUS/PIT i święta w kalendarzu, ADR-083), 09c (symulator form, ADR-084), 08a (ewidencje i rozliczenia VAT, ADR-032) 08b (JPK_V7M/K, ADR-079) 08c (informacja VAT-UE, ADR-087) 05d (PDF i e-mail, ADR-028) 11a-1 (rozrachunki i płatności, ADR-033), 11a-2 (różnice kursowe, ADR-088) i 11a-3 (odsetki, noty, wezwania, limit gotówki, ADR-089) zrobione i zmergowane.** V-12, V-20, V-30 (kurs) i V-25 (106f, 106j) zweryfikowane w źródłach. **Środowisko:** SDK da się zainstalować w sesji: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --jsonfile global.json --install-dir /usr/share/dotnet`; Postgres 16 jest lokalnie (`service postgresql start`, `MOJEKPIR_TEST_PG=...`); API ELI Sejmu i podatki.gov.pl odpowiadają. Testy uruchamiaj natywnym runnerem (VSTest potrafi po cichu pominąć test, O-TEST-1). **Pilne w styczniu 2027:** stopy FP/FS i podstawa ryczałtu na 2027 (O-09a-1, O-09a-2). **Następny krok:** 06a (KSeF FA(3), V-05/V-26) i 07d (wysyłka JPK, V-28).

**Sesja nocna 2026-12-23: bez zmian w kodzie** — dotnet niedostępny, 05b (V-12/V-30/V-25) i 08a (V-07) nadal zablokowane przepisami, proforma czeka na P-16. Do właściciela: weryfikacja V-12/V-25/V-07 i decyzja P-16.

**Sesja nocna 2026-12-22: ekran SPA rejestru auto-księgowania** (`/kpir/autoksiegowanie`, lista + filtr statusu + „Ponów”; lint/319 testów/build zielone; backend bez zmian, dotnet niedostępny). Luki: BACKLOG O-07a2-6 (menu z backendu, układy UI, MCP, powiadomienie). Blokady bez zmian: 05b (V-12/V-30/V-25), 08a (V-07); proforma po P-16.

**Sesja nocna 2026-12-21: klient web zregenerowany** (`npm run api:generate`, +107 linii — endpointy auto-księgowania 07a-2; lint/316 testów/build zielone, backend bez zmian). **Blokady:** 05b wymaga V-12/V-30 (dzień kursu NBP) i V-25 (korekty 106j, zaliczki 106f) — niezweryfikowane, nie zgaduję; 08a wymaga V-07 (otwarte pozycje). **Następny krok bez blokad:** ekran SPA rejestru auto-księgowania (O-07a2-*); proforma (część 05b bez przepisów) po decyzji P-16. Do właściciela: weryfikacja V-12/V-25/V-07 lokalnie.

**Sesja nocna 2026-12-20: etap 07a-2 zrobiony i zmergowany** (auto-księgowanie faktury sprzedaży do bufora KPiR, ADR-074; metoda kasowa pomija księgowanie, okres zamknięty → rejestr „Odrzucony” + ponowienie). Do decyzji: D-07a2-1/2, O-07a2-* (brak UI/układu dla rejestru; klient web niezregenerowany — `npm run api:generate`). Niezweryfikowane: Docker/e2e (testy na lokalnym Postgresie). **Następne bez blokad:** 05b (korekty, waluty, zaliczki), 08a (VAT), regeneracja klienta web + ekran rejestru auto-księgowania; 09a (ZUS) oznaczony jako „w toku” bez brancha.

# Co dalej — przekazanie pracy

**Sesja 2026-12-17 (dzień): etap 07a-1d/1e zrobiony i zmergowany** — metadane UI, układy i `_actions` spisu z natury i JPK_PKPIR (backend), ekrany SPA przestawione na metadane z edytorem układu, przyczyny spisu z API, menu z backendu. Na prośbę właściciela równolegle: **28f słowniki własne** i **28g dodatki DLL + UI z metadanych** — **oba zrobione i zmergowane** (ADR-068, ADR-069 do akceptacji; luki O-28f-*, O-28g-*). Decyzje do właściciela: O-28f-2 (kto widzi pozycje słowników — osobne uprawnienie „lista wyboru”?), O-28f-4 (odczyt słowników kluczami API/MCP), ADR-069: instalacja dodatku bez uploadu przez UI, lista dodatków tylko dla administratora instancji, dane dodatków jako dokumenty JSON. **07a-1f zrobiony** (etykiety enum w kolumnach, `/kpir/rok` z metadanych). **07b-1 zrobiony** (ewidencje towarzyszące, ADR-070; pytania P-12…P-14). **07c-2 zrobiony** (ADR-071; do decyzji O-07c2-3: kod US z ostatniego dnia okresu). **10a zrobiony** (ADR-072, pytania P-20…P-23). **05a-2 zrobiony** (faktura sprzedaży, ADR-073; P-15, P-16). W toku: **09a** ZUS. **Następne bez blokad:** 07a-2 (auto-księgowanie faktur do KPiR), 05b (korekty, waluty, zaliczki), 08a (VAT), 07d czeka na V-28, 05a-2 na V-07/V-25.

**Sesja nocna 2026-12-17: etap 07a-1c zrobiony i zmergowany (frontend):** ekrany SPA spisu z natury, dochodu rocznego/zamknięcia roku i JPK_PKPIR (`/kpir/spisy`, `/kpir/rok`, `/kpir/jpk`), ręczne serwisy (klient generowany nie ma tych tras). Luki O-07a1c-1…6 w BACKLOG (brak metadanych UI/edytora układu, menu z backendu, e2e). Lint/testy (274)/build zielone; backend bez zmian, nie uruchamiano testów .NET. **Następny krok:** metadane UI + `IUkladZasob` dla spisu/JPK (O-07a1c-1, backend) lub 07d/07b-1; 05a-2 nadal wymaga V-07/V-25.

**Sesja 2026-12-15 (dzień): analiza KPiR 2026.** Z sesji działają API ELI Sejmu i gov.pl — źródła pierwotne pobrane do `docs/zrodla/` (rozporządzenie KPiR Dz.U. 2025 poz. 1299, ustawa o PIT t.j. 2026 poz. 592 i zmiany, JPK_PKPIR(3) + broszura, Ordynacja, ryczałt 2025 poz. 1294). V-01, V-02, V-18 zweryfikowane; V-14, V-17 częściowo. Wyniki: `docs/ANALIZA-KPIR-2026.md` (wymagania, mapowanie kolumn↔JPK, plan 07a–07c), `docs/PLAN-FUNKCJE-JDG.md` (etapy 40–50). Kluczowe: e-KPiR i **roczny** JPK_PKPIR — za 2026 dla podatników z JPK_V7M (do 30.04.2027), za 2027 dla pozostałych.

**Etap 07c zrobiony i zmergowany (2026-12-16, backend; ADR-067):** generator JPK_PKPIR(3) roczny i na żądanie, walidacja XSD, archiwum `pliki_jpk`, blokada księgi po oznaczeniu wysyłki, `/api/v1/kpir/jpk/*`. Do decyzji: P-04 (uzupełnienie pustych pól „Nie dotyczy”), P-09…P-11. Braki: ekran SPA, dane podatnika w profilu firmy (O-07c-*). **Następny krok bez blokad:** ekran SPA spisu/zamknięcia roku/JPK (07a-1b-bis), potem 07d (wysyłka, V-28 otwarte) lub 07b-1; 05a-2 nadal wymaga V-07/V-25.

**Etap 07b-2 zrobiony i zmergowany (2026-12-16, backend; ADR-066):** spis z natury, dochód roczny (obj. 22/24), wskaźnik kosztów ubocznych, zamknięcie roku, wydruk 19 kol. + CSV. Brak ekranu SPA (BACKLOG O-07b2-*). Do decyzji: P-07 (kolumna wartości spisu — przyjęto wolną), P-08 (spisy miesięczne a dochód roczny). **Następny krok: 07c (JPK_PKPIR(3))**, potem ekran SPA spisu/zamknięcia roku.

**Sesja nocna 2026-12-16: etap 07a-1b zrobiony i zmergowany** (ekran księgi KPiR w SPA z metadanych + układy `kpir.lista`/`kpir.formularz`, luki O-07a1-10…14; dotnet instaluje się przez `apt-get update && apt-get install -y dotnet-sdk-10.0`). **Następny krok: 07b** (zasilanie księgi z faktur/kosztów, `docs/ANALIZA-KPIR-2026.md` §8).

**Etapy 07a-0 i 07a-1a zrobione** (wzór KPiR jako dane; rdzeń księgi: bufor, księgowanie z Lp, storno, korekta treści z historią, okresy, sumy — ADR-031, API `/api/v1/kpir/*`). **Następny krok bez blokad:** **07a-1b** — ekran księgi w SPA z metadanych + edytor układu (subagent frontendowy; BACKLOG O-07a1-1), potem **07b** (zasilanie księgi z faktur/kosztów) wg `docs/ANALIZA-KPIR-2026.md` §8. Do decyzji właściciela: potwierdzenie D-07a-1 (przyjęto domyślnie: korekta tylko pól tekstowych z historią, kwoty wyłącznie stornem), pytania P-04…P-06, O-07a1-6 (księgowanie kluczem API).

**Etap 38 (branch `etap-38-biuro`, ADR-063):** biuro rachunkowe zrobione i niezmergowane — wymaga przeglądu bezpieczeństwa przez człowieka (RLS: docs/adr/063, `BiuroRls.cs`; dostęp pochodny: `BiuroDerivedAccessSource`). Luki: BACKLOG O-38-1…6.

**Stan na 2026-12-12 (sesja z wymaganiami rozszerzalności):** zrobione i zmergowane na branch `claude/practical-hopper-8r92yt`: 28a (pluginy DLL z `plugins/`, ADR-045, docs/EXTENDING.md), 28b (pola własne JSONB, ADR-046, docs/CUSTOM-FIELDS.md; adopter: Kontrahent), 28c (konfigurowalne akcje + akcje webhook, ADR-047; gotowość OSS: LICENSE PolyForm Small Business tymczasowo, ADR-048, README/CONTRIBUTING/CODE_OF_CONDUCT). Pakiety Microsoft podbite do 10.0.16 (advisories). Pełny zestaw testów zielony (SDK 10.0.116 z apt działa z global.json).

**Etap 35 (branch `etap-35-uklady-ui`, ADR-062):** zrobiony i niezmergowany — układy interfejsu (backend `/api/v1/uklady*`, silnik układu w `dynamic-form`/`dynamic-list`, edytor „Dostosuj widok”); nowy ekran z metadanymi = nowy `IUkladZasob` + `<mkp-dostosuj-widok>` (docs/UKLADY-UI.md); luki O-35-1…5; do akceptacji ADR-062.

**Etap 12a-core (rdzeń raportów, branch `etap-12a-raporty`, ADR-050):** zrobiony i niezmergowany; luki w BACKLOG O-12a-*; do akceptacji ADR-050. Nowy raport = nowa klasa `IReportDefinition` (wzór: `src/MojeKpir.Application/Raporty/Definicje/KontrahenciListaRaport.cs`), nowy format = `IReportExporter`.

**Etap 14a (część, branch `etap-14a-hardening`, ADR-053):** zrobiony i niezmergowany — hardening nowych powierzchni (T59–T67), reszta zakresu w BACKLOG O-14a-1…9 (ASVS, DAST, RLS dla wszystkich tabel, rotacja kluczy E2E, logi bezpieczeństwa). Do akceptacji ADR-053.

**Etap 17a (OCR, branch `etap-17a-ocr`, ADR-060):** zrobiony i niezmergowany — moduł `Ocr` (propozycje, nic nie księguje), docs/OCR.md; luki O-17a-1…6 (rasteryzacja skanów PDF, ekstraktor LLM po `ILlmClient`); do akceptacji ADR-060.

**Do decyzji właściciela:** akceptacja ADR-045…048 (licencja: PolyForm Small Business vs AGPL), posiadacz praw w NOTICE (Q-OSS-1), adres kontaktowy CoC (Q-OSS-2), usunięcie `MojeKPiR-prompt.md` przed publikacją. Otwarte punkty: BACKLOG O-28a-1, O-28b-1..7, O-28c-*.

**Etap 13c-core (wymiana danych, branch `etap-13c-wymiana-danych`, ADR-061):** zrobiony i niezmergowany; luki w BACKLOG O-13c-*; do akceptacji ADR-061. Nowa encja = klasa `IExchangeEntity` (wzór: `KontrahenciExchangeEntity`), nowy format = klasa `IDataExchangeFormat`; opis i profil mapowania: `docs/WYMIANA-DANYCH.md`.

**Etap 11b-core (import wyciągów, branch `etap-11b-wyciagi`, ADR-056):** zrobiony i niezmergowany; luki w BACKLOG O-11b-*; do akceptacji ADR-056. Nowy bank = nowa klasa `IStatementParser` (wzór: `Mt940StatementParser`) lub profil CSV. Dalej: 11b-2 (parowanie) po 11a/09a/09b.

**Etap 13a (rdzeń załączników, branch `etap-13a-zalaczniki`, ADR-049):** zrobiony i niezmergowany; luki w BACKLOG O-13a-*; do akceptacji ADR-049.

**Etap 28e (branch `etap-28e-zalaczniki-web-oss`):** zrobiony i niezmergowany — panel załączników i edytor akcji własnych w SPA, `scripts/bootstrap.sh`, compose z `./plugins` (luki: O-13a-4, O-28e-*).

**Następny krok bez blokad:** adopcja pól własnych przez kolejne encje wraz z ich etapami, e2e Playwright na stacku (Docker); potem etapy wymagające źródeł przepisów (V-xx) pozostają zablokowane.

**Etap 22 (branch `etap-22-webhooki`, ADR-055):** webhooki wychodzące per tenant zrobione i niezmergowane (API `/api/v1/webhooki*`, dostawy przez outbox, ekran `/ustawienia/webhooki`, MCP: sekretne operacje wykluczone); luki w BACKLOG O-22-*; do akceptacji ADR-055. Wymaga `Akcje:Webhook:DozwoloneHosty` (deny by default).

**Etap 12b — rdzeń (branch `etap-12b-kalendarz`, ADR-057):** zrobiony i niezmergowany — kalendarz terminów własnych, powiadomienia (skrzynka, kanały in-app/e-mail, preferencje, zestawienie), SPA, backup, MCP; katalog terminów podatkowych i dni wolnych jest celowo pusty do weryfikacji V-15 (BACKLOG V-12b-1, luki O-12b-*); do akceptacji ADR-057. Nowe źródło terminów = klasa `IDeadlineSource`, nowy kanał = `INotificationChannel`, święta = `IDniWolneZrodlo` (skan assembly, także z pluginów).

**Dodatkowo (17c):** serwer MCP `src/MojeKpir.Mcp(.Server)` + docs/MCP-AGENT-GUIDE.md, ADR-052; raporty 12a (ADR-050); załączniki 13a (ADR-049). Decyzje: BACKLOG O-17c-1/2 (klucze API tylko odczyt).

**Etap 23 rdzeń (branch `etap-23-demo`, ADR-054):** zrobiony i niezmergowany — `seed-demo`/`Demo:Enabled`, `IDemoDataContributor` (nowy moduł = nowy dostawca w swoim pliku); luki O-23-*; do akceptacji ADR-054.

**Etap 29 — agent AI (branch `etap-29-agent`, ADR-065):** zrobiony i niezmergowany; moduł `src/MojeKpir.Agent`, docs/AGENT.md, SPA `/agent`. Luki O-29-1…4 (dryf kompensacji, wykonanie w tle/SSE, adaptery na realnych modelach, scenariusz izolacji w Security.Tests). Do akceptacji ADR-058; włączenie: `Agent__Enabled=true` + model Ollama.

**Sesja nocna 2026-12-15: bez zmian — dotnet niedostępny, pozostałe etapy zablokowane (V-xx, akceptacje ADR).**

**Etap 39b (część, 2026-12-14, branch `etap-39b-jezyk-web`):** serwis i przełącznik języka w SPA zrobione; reszta w BACKLOG O-39b-1. Pozostałe etapy nadal zablokowane weryfikacją przepisów (V-xx); dotnet niedostępny w sesjach nocnych.

---
(Poprzedni stan poniżej)


Stan na 2026-12-08 (sesja nocna: bez zmian, ta sama blokada; dotnet niedostępny). Poprzednio: stan na 2026-12-07 (sesja nocna: bez zmian, ta sama blokada — czekam na weryfikację V-xx lokalnie i decyzje właściciela; dotnet niedostępny). Poprzednio: stan na 2026-12-06. Poprzednio: stan na 2026-12-05. Poprzednio: stan na 2026-12-03 (sesja nocna: bez zmian, ta sama blokada — czekam na weryfikację V-xx lokalnie i decyzje właściciela; dotnet niedostępny). Poprzednio: stan na 2026-12-01 (sesja nocna: brak nowych etapów bez blokady — czekam na weryfikację źródeł przepisów V-xx lokalnie i decyzje z BACKLOG; bez zmian w kodzie). Poprzednio: stan na 2026-11-28 (sesja nocna: F0+F1a-1 przeniesione z brancha `ccr-e93a9175-obujfg` na main z autorem właściciela; dotnet niedostępny w sesji, backend bez zmian). Ten plik czyta każda nowa sesja (lokalna, chmurowa, zaplanowana) przed rozpoczęciem pracy.

## Stan

| Etap | Status | Branch |
|---|---|---|
| Plan + ADR-001…009 | zaakceptowane (PLAN §10, BACKLOG) | `main` |
| 00a, 00b, 00c | zrobione, na `main` (Docker/CI do weryfikacji lokalnie, Q-18) | `main` |
| 01a, 01b | zrobione, zmergowane | `main` |
| 01c (Infrastructure: EF Core, UoW, outbox/inbox, Quartz, migrator, test rozszerzalności) | zrobione, zmergowane | `main` |
| 02a (Tożsamość) | zrobione, zmergowane (PR #7) | `main` |
| 02b (Multi-tenancy, role, uprawnienia, RLS, idempotencja) | zrobione, zmergowane (PR #8) | `main` |
| 02c (Szyfrowanie kopertowe + audyt z łańcuchem hashy) | zrobione, zmergowane (PR #9) | `main` |
| 02d (MFA TOTP, step-up, klucze API) | zrobione, zmergowane (PR #10) | `main` |
| 02e (szablony slice/modułu, harness izolacji) | zrobione, zmergowane (PR #11) | `main` |
| 02f (BFF, sesja cookie, CSRF, hosting SPA, nawigacja) | zrobione, zmergowane (PR #12) | `main` |
| 03a (reguły podatkowe jako dane) | zrobione (dane niezweryfikowane), zmergowane (PR #13) | `main` |
| 04a (kontrahenci: CRUD, wyszukiwanie, rachunki, metadane UI) | zrobione | `main` |
| 03b (profil firmy, osie czasu, rachunki, ulgi, stan początkowy; reszta w BACKLOG O-03b-1) | zrobione | `main` |
| F0 (szkielet `web/`, CI, klient API, Playwright+axe) | zrobione i zmergowane (lint/test/build/prettier zielone; CI/Docker/Playwright niezweryfikowane) | `main` |

## Następny krok: bez blokad zostało tylko domykanie F3 (reszta w BACKLOG O-F3-1: słownik rodzajów ulg w backendzie + select, wybór roku stanu, PKD; ulgi i stan początkowy w UI zrobione w F3-3) i e2e na stacku z compose (Docker, Q-18). Reszta wymaga zweryfikowanych źródeł przepisów lokalnie: **05a-2** (faktura, wyliczenia VAT — V-25/V-07), **04b** (Biała Lista/VIES — V-13), 03a dane reguł (V-07), potem 05b+. Tryb „do spodu” (CLAUDE.md) zatrzymuje się właśnie na tej blokadzie. Środowisko chmurowe: `apt-get install -y dotnet-sdk-10.0 postgresql` działa (global.json = 10.0.115).

1. Otwórz PR `etap-02a-tozsamosc` → `main`. CI z Testcontainers powinno przejść; lokalnie zweryfikowano na PostgreSQL 16 z apt (`MOJEKPIR_TEST_PG`), **nie** na Testcontainers. Po merge usuń branch etapu.
2. Chmura: `apt-get install -y postgresql` daje lokalny serwer do testów bez Dockera (`service postgresql start`, hasło `postgres`/`postgres`, `export MOJEKPIR_TEST_PG="Host=localhost;Username=postgres;Password=postgres"`). `apt-get install -y dotnet-sdk-10.0` daje 10.0.115, a `global.json` wymaga 10.0.404 — lokalnie podmień na czas pracy i NIE commituj.
3. Do zweryfikowania lokalnie/w CI z Dockerem (Q-18): `docker build --target migrator` i `--target runtime`, `docker compose up -d` (pełny przepływ migrator→api) + `/health/ready`, Trivy, CodeQL (wymaga włączenia code scanning w ustawieniach repo), Stryker dla Domain.
4. Decyzje właściciela: Q-17 (SeaweedFS vs MinIO), D-01a-1 (FsCheck), D-01c-1 (RLS dla outbox/inbox/qrtz_*), ADR-010/011/012 do akceptacji.
5. Do weryfikacji po 02a: V-02a-1/2/3 w `docs/BACKLOG.md` (parametry PBKDF2 wg OWASP, warunki HIBP, SMTP z TLS); akceptacja ADR-013/014.
6. **Blokada merytoryczna:** etapy z przepisami (03b+, 05b…) wymagają weryfikacji w źródłach pierwotnych (V-xx) — z tego środowiska ISAP/podatki.gov.pl są niedostępne (proxy 403). Najpierw V-03a-1 (BACKLOG) wykonaj lokalnie. Etapy bez przepisów (np. F0 frontend, 04a kontrahenci, 13a) można prowadzić dalej. Nowe slice'y generuj `scripts/new-slice.sh` (zob. ARCHITECTURE). Odstępstwa 02b–02e w BACKLOG, ADR-015…020 do akceptacji.

**Etap 39a (tłumaczenia backendu, branch `etap-39a-tlumaczenia-backend`, ADR-064):** zrobiony i niezmergowany; luki w BACKLOG O-39a-*; dalej etap 39b (frontend). Jak dodać język/klucz/katalog pluginu: `docs/TLUMACZENIA.md`.

## Potem

- Kolejność wg `docs/PLAN.md` §1: 002b… Frontend F0 może ruszyć równolegle (zależy od 01b, zrobione). Nowy etap 07d (wysyłka JPK), 13c odłożony, role własne w 02b.
- Przy każdym etapie stosuj „PROMPT ETAPU” (CZĘŚĆ C w `MojeKPiR-prompt.md`), branch `etap-NN-nazwa`.

## Zasady pracy (obowiązkowe)

- **Commity tylko jako właściciel:** bez `Co-Authored-By`, bez stopek i wzmianek o Claude/AI w commitach i PR-ach (patrz `CLAUDE.md`, sekcja Git). Autorem jest użytkownik z `git config`. Lokalnie jest hook `commit-msg`, który wycina takie linie, ale w chmurze go nie ma, więc pilnuj tego sam.
- **Modele:** planowanie i ADR-y na mocniejszym modelu (Opus), implementacja slice'ów na Sonnecie, proste zmiany mechaniczne na Haiku.
- Nie zgaduj przepisów podatkowych: weryfikuj w źródłach, a niejasności zapisuj w `docs/BACKLOG.md`.

## Otwarte pytania do właściciela (szczegóły w `docs/BACKLOG.md`)

- Q-07: zakres ulg PIT/ZUS w v1 i zbieg tytułów ZUS (przed 09a).
- Q-09: usunięcie firmy — natychmiast po pobraniu backupu czy po okresie retencji (przed 13b).

**Etap 30 (branch `etap-30-nbp-katalog`, ADR-059):** kursy NBP (port, adapter, cache globalny, job, endpoint) i Katalog towarów i usług (API, SPA, raport, backup, demo, MCP) zrobione i niezmergowane; luki w BACKLOG O-30-*; do akceptacji ADR-059. Nowe źródło kursów = nowa klasa `IExchangeRateSource`; nowa jednostka miary = `IJednostkaMiaryZrodlo`. Dalej: 05b/11a po weryfikacji V-12/V-30; pozycje faktur mogą wskazywać `PozycjaKatalogu`.

**Etap 31 (branch `etap-31-e2e-ekrany`):** zrobiony i niezmergowany — e2e na stacku lokalnym (docs/E2E.md, `scripts/e2e-local.sh`), poprawki UI/hostingu SPA; luki O-31-*. Job CI niezweryfikowany (brak Dockera) — sprawdzić przy pierwszym uruchomieniu. Nowy ekran = dopisać trasę do `stack-dostepnosc.spec.ts`.
