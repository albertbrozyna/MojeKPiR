# ADR-069: Dodatki z UI bez przebudowy SPA, magazyn danych dodatków i zarządzanie dodatkami

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-17
- **Etap:** 28g
- **Decydujący:** właściciel projektu (wymaganie: „prosty mechanizm, żeby łatwo tworzyć dodatki do programu, np. z katalogu DLL + UI”)
- **Powiązane:** ADR-045 (pluginy DLL), ADR-044 (UI z metadanych), ADR-062 (układy), ADR-064 (tłumaczenia), ADR-046 (pola własne)

## Kontekst

Od etapu 28a plugin (osobne DLL z `plugins/`, allow-lista, izolowany `AssemblyLoadContext`) może dodać endpointy, uprawnienia, handlery i katalogi tłumaczeń. Brakowało trzech rzeczy, bez których taki dodatek nie jest prosty:

1. **UI dodatku** — każdy ekran wymagał zmiany i przebudowy SPA (Angular), czyli edycji rdzenia.
2. **Danych dodatku** — plugin nie ma własnych migracji EF, więc nie miał gdzie trwale i bezpiecznie (tenant, RLS, audyt) zapisać swoich danych.
3. **Wglądu i łatwego startu** — administrator nie widział w aplikacji, co jest załadowane i dlaczego coś pominięto; autor musiał kopiować przykład ręcznie.

## Decyzja

### 1. Ekrany dodatku zadeklarowane danymi (kontrakt 1.1)

`MojeKpir.Extensions.Abstractions` dostaje (zgodnie wstecz, wersja kontraktu **1.0 → 1.1**; pluginy z `min: 1.0` ładują się dalej):

- `IAddonScreenProvider` (publiczny konstruktor bezparametrowy, jak `IPermissionProvider`) → `AddonScreen`: `Id`, `Kind` (`lista` | `formularz`), `Title`, `Permission`, `WritePermission?`, `DataEndpoint` (ścieżka względem `/api/v1/`), `Fields` (`AddonField`: nazwa, typ z `AddonFieldTypes`, etykieta, kolejność, wymagane, długość, opcje, sekcja, sortowalne, tylko do odczytu), `FormScreen`/`ListScreen` (powiązanie lista↔formularz), `Menu?` (grupa, kolejność, ikona).
- Etykiety i tytuły to **klucze z katalogu tłumaczeń dodatku** (zasób `i18n.{modul}.{jezyk}.json` w DLL — mechanizm ADR-064 już ładuje je do wspólnego katalogu), słownik języków albo zwykły tekst.

Rdzeń przy starcie (`DodatkiRejestr`, Application) skanuje assembly modułów i pluginów, waliduje deklaracje (format id, rodzaj, ścieżka bez `..`/`//`/schematu, unikalne pola, znane typy, opcje dla wyboru, istnienie wskazanego ekranu, długość klucza układu ≤ 64) i **pomija błędną deklarację z powodem** zamiast zatrzymywać host (jak `PluginLoader`). Identyfikator dodatku pochodzi z **manifestu załadowanego pluginu** (nie z deklaracji — dodatek nie podszyje się pod inny), a dla modułów wbudowanych z nazwy assembly.

Dla każdego ekranu rdzeń:
- rejestruje zasób układu `dodatek.{dodatek}.{ekran}` (`IUkladZasob` z katalogiem pól z deklaracji) — **edytor „Dostosuj widok” działa automatycznie**, z tą samą walidacją, wersjonowaniem i audytem układów (ADR-062);
- wystawia `GET /api/v1/dodatki/ekrany` (lista ekranów przefiltrowana uprawnieniem każdego ekranu, tytuły w języku żądania), `GET /api/v1/dodatki/ekrany/{dodatek}/{ekran}/metadane-listy` (kształt `ListMetadata` rdzenia) i `.../metadane-formularza` (`FieldMetadata[]` + układ + opis ekranu; `Editable=false`, gdy brak uprawnienia zapisu). Endpointy wymagają `dodatki.odczyt` (nowe uprawnienie, w szablonach wszystkich ról) **i** uprawnienia ekranu (403), nieznany ekran → 404;
- dodaje pozycję menu (`INavigationProvider`) z uprawnieniem ekranu; etykiety menu są od teraz tłumaczone `ITranslator.Label` (zwykłe teksty rdzenia bez zmian).

SPA ma **jedną ogólną trasę** `/dodatki/:dodatek/:ekran[/:id]` (`EkranDodatkuStrona`): lista = `mkp-dynamic-list` (dane z `GET {DataEndpoint}` → `{ items, nextCursor }`, wiersz prowadzi do formularza), formularz = `mkp-dynamic-form` (`GET/PUT/DELETE {DataEndpoint}/{id}`, `POST {DataEndpoint}` → `{ id }`; przy zapisie odsyłane są też pola z odczytu, np. `wersja`), oba z `<mkp-dostosuj-widok>`. Nowy dodatek z UI = zero zmian w SPA.

### 2. Magazyn danych dodatków (kontrakt 1.1)

`IAddonDataStore.Collection(addonId, name)` → `IAddonRecords` (`ListAsync`, `GetAsync`, `Add`, `UpdateAsync(expectedVersion)`, `RemoveAsync`): dokumenty JSON (obiekt, ≤ 64 KB) w tabeli `dodatki_rekordy` (`tenant_id`, `dodatek`, `kolekcja`, `dane jsonb`, `wersja`, znaczniki czasu, `xmin`). Izolacja tenantów = filtr EF (`ITenantOwned`) + **RLS** (`TenantRls.Enable`), zapis w transakcji komendy (unit of work), zmiany w **dzienniku audytu** jak każda zmiana encji (kolektor zmian EF + `AuditBehavior`), kopia zapasowa (`DodatkiBackup`). Optymistyczna współbieżność przez `wersja` (konflikt → `AddonWriteStatus.Conflict`, dodatek mapuje na 409). Implementacja w Infrastructure (Application nie używa `System.Text.Json` — reguła architektury). Kolekcje rozdziela identyfikator dodatku; to porządek, nie granica bezpieczeństwa (plugin to zaufany kod w procesie — ADR-045).

### 3. Zarządzanie dodatkami

`GET /api/v1/dodatki` — **wyłącznie administrator instancji** (`IsInstanceAdmin`, `RequireInstanceAdminMetadata`, jak `admin/outbox`): dla każdego podkatalogu `plugins/` — katalog (bez ścieżki serwera), id, nazwa, wersja, zakres kontraktu, stan załadowania i powód pominięcia (z `PluginLoader`), zadeklarowane uprawnienia, SHA-256 pliku DLL (i czy manifest go weryfikuje), ekrany; plus wersja kontraktu hosta i odrzucone deklaracje ekranów. Dodatki są instancyjne (jeden katalog `plugins/` dla wszystkich firm), więc rola właściciela firmy nie wystarcza — właściciel firmy widzi skutki (ekrany, uprawnienia w rolach), a nie szczegóły instalacji. Ekran SPA: `/ustawienia/dodatki`.

**Instalacja pozostaje poza UI:** skopiowanie katalogu do `plugins/` + wpis `Plugins:Allowed` + restart. Upload DLL przez przeglądarkę odrzucony: dodatek to dowolny kod wykonywany w procesie hosta z dostępem do bazy i sekretów — przejęcie konta administratora (phishing, XSS, kradzież sesji) dawałoby natychmiastowe wykonanie kodu na serwerze; allow-lista i hash w konfiguracji wymagają dziś dostępu do serwera, czyli drugiego, niezależnego czynnika. Restart jest i tak konieczny (niekolekcjonowalny ALC — ADR-045).

### 4. Łatwy start autora

- Przykład **`samples/MojeKpir.Plugin.Notatki`** (lista + formularz, CRUD na magazynie, uprawnienia `notatki.odczyt/edytuj`, walidacja, audyt, katalogi pl/en) jest jednocześnie **szablonem `dotnet new mojekpir-plugin`** (`.template.config/template.json`; parametry: nazwa, `--Vendor` → id `{vendor}.{nazwa}`) — szablon jest kompilowany i testowany razem z repozytorium, więc się nie rozjeżdża.
- `scripts/new-plugin.sh <Nazwa> [--Vendor x] [--out dir]` (jak `new-slice.sh`). Projekt odnajduje rdzeń przez `MojeKpirRoot` (domyślnie katalog z `MojeKpir.slnx` w górę), poza repozytorium `-p:MojeKpirRoot=...`.
- `docs/EXTENDING.md`: rozdział „Dodatek z UI w 5 krokach”.

### 5. Przyszłość (nie w tym etapie)

Własne komponenty web dodatku (Web Components / Angular Elements albo module federation) ładowane z katalogu pluginu — dla ekranów, których nie da się opisać listą/formularzem (wykresy, kreatory). Wymaga: serwowania statycznych plików z `plugins/{id}/wwwroot` pod CSP (`script-src` z hashami/nonce), manifestu z SRI, izolacji stylów (Shadow DOM), kontraktu zdarzeń z powłoką (nawigacja, tłumaczenia, token CSRF) i przeglądu bezpieczeństwa (kod JS dodatku działa w originie aplikacji). Zapisane jako BACKLOG O-28g-1.

## Alternatywy

| Alternatywa | Zalety | Wady | Powód odrzucenia |
|---|---|---|---|
| Dodatek dostarcza własny `IUkladZasob` i endpointy metadanych (tylko konwencja) | Zero nowego kodu w rdzeniu | Autor musi znać `FormMetadataCatalog`, `IUkladyUiApplier`, wewnętrzne typy Application; SPA i tak wymaga trasy | Nie jest „prosto” |
| Deklaracja ekranów w `ui.json` w katalogu pluginu | Bez C# | Drugi format do wersjonowania i walidacji, brak kontroli typów, rozjazd z kodem endpointów | Odłożone (łatwo dodać później jako drugie źródło rejestru) |
| Web Components od razu | Pełna swoboda UI | Wykonywanie obcego JS w originie aplikacji, CSP, build toolchain dla autora | Ryzyko i koszt; patrz „Przyszłość” |
| Własne tabele dodatku przez migracje EF pluginu | Pełny model relacyjny | Migracje z wielu źródeł, kolejność, RLS i grant dla każdej tabeli, backup | Za dużo dla „prostego” dodatku; JSON wystarcza dla typowych danych |
| Upload dodatku przez UI | Wygoda | RCE po przejęciu konta administratora | Bezpieczeństwo (pkt 3) |
| Lista dodatków dla właściciela firmy | Szerszy wgląd | Ujawnia szczegóły instancji (wersje, hashe) użytkownikom wielu firm/biur | Dodatki są instancyjne |

## Konsekwencje

- **Pozytywne:** dodatek z ekranem = jedna klasa deklaracji + endpointy + katalog tłumaczeń, bez zmian w SPA i bez migracji; edytor układu, tłumaczenia, uprawnienia, menu, audyt, RLS i backup działają od razu; administrator widzi stan dodatków w aplikacji; nowy dodatek startuje z jednego polecenia.
- **Negatywne / koszty:** UI dodatku ograniczony do listy i formularza (bez filtrów listy, akcji `_actions` i lookupów w v1 — BACKLOG); magazyn JSON nie ma indeksów po polach dokumentu ani wyszukiwania (paginacja offsetowa); identyfikator kolekcji nie jest granicą bezpieczeństwa między dodatkami.
- **Egzekwowanie:** `DodatkiUiTests` (osobne DLL: rejestr, menu, metadane, układ, uprawnienia widza/braku uprawnień, CRUD, 409, obca firma → 404, audyt, lista dla administratora, allow-lista), `DodatkiTests` (authz endpointów w hoście bez pluginów), `DodatkiRejestrTests` (walidacja deklaracji), `BackupCompletenessTests`, `TenantIsolationTests` (wyjątki z uzasadnieniem dla tras metadanych), testy architektury, testy SPA trasy i ekranu ustawień.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| .NET templating: template.json (sourceName, symbols, forms) | https://github.com/dotnet/templating/wiki/Reference-for-template.json | 2026-12-17 | Weryfikacja działaniem: wygenerowany projekt buduje się w repozytorium i poza nim |
| ADR-045 (pluginy), ADR-062 (układy), ADR-064 (tłumaczenia) | docs/adr/ | 2026-12-17 | Mechanizmy, na których opiera się decyzja |
