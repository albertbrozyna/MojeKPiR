# Rozszerzanie MojeKPiR pluginami

Plugin to osobna biblioteka (DLL) w katalogu `plugins/`, ładowana przy starcie API **bez rekompilacji rdzenia**.
Decyzje projektowe: ADR-045. Przykład: `samples/MojeKpir.Plugin.Hello`.

> Plugin to **zaufany kod w procesie hosta** (brak sandboxu). Ładuj tylko pluginy z zaufanego źródła; allow-lista i SHA-256 ograniczają, co zostanie załadowane.

## Jak to działa

1. Host skanuje `Plugins:Directory` (domyślnie `plugins/` obok aplikacji); każdy podkatalog to jeden plugin z plikiem `plugin.json`.
2. Ładowane są **tylko** pluginy z listy `Plugins:Allowed` (domyślnie żaden). Pozostałe są pomijane i logowane.
3. Sprawdzane: poprawność manifestu, zgodność wersji kontraktu (`ExtensionContract.Version`), opcjonalny SHA-256 pliku DLL, unikalność `id`, obecność `IModule`, uprawnienia zdefiniowane w kodzie zadeklarowane w manifeście.
4. Plugin trafia do własnego `AssemblyLoadContext` (własne zależności z jego katalogu); rdzeń `MojeKpir.*`, `Microsoft.*`, `System.*`, FluentValidation i Scrutor są współdzielone z hostem.
5. Assembly pluginu przechodzi **tę samą ścieżkę rejestracji co rdzeń** (skanowanie: handlery, walidatory, providery, `IEndpoint`), więc obowiązują te same behaviory (tenant, uprawnienia, walidacja, audyt) i testy konwencji.
6. Błąd jednego pluginu nie zatrzymuje hosta (log + pominięcie). `Plugins:FailFast=true` zamienia to w błąd startu.

## Konfiguracja hosta

```json
{
  "Plugins": {
    "Directory": "plugins",
    "Allowed": [ "mojekpir.hello" ],
    "FailFast": false
  }
}
```

Zmienne środowiskowe: `Plugins__Directory`, `Plugins__Allowed__0`, `Plugins__FailFast`. Zmiana wymaga restartu (brak wyładowania/przeładowania).

## Manifest `plugin.json`

```json
{
  "id": "mojekpir.hello",
  "name": "Hello (przykładowy plugin)",
  "version": "1.0.0",
  "contractVersion": { "min": "1.0", "max": null },
  "entryAssembly": "MojeKpir.Plugin.Hello.dll",
  "permissions": [ "hello.odczyt", "hello.edytuj" ],
  "sha256": "<64 znaki hex SHA-256 pliku entryAssembly, opcjonalnie>"
}
```

- `id`: `^[a-z0-9][a-z0-9._-]{0,63}$`, ten sam wpis trafia do `Plugins:Allowed`.
- `contractVersion`: ta sama wersja główna co host; `min` ≤ wersja hosta ≤ `max` (brak `max` = bez górnej granicy w obrębie wersji głównej).
- `permissions`: kody (`zasob.akcja`), które plugin może zdefiniować przez `IPermissionProvider`; kod spoza listy = plugin odrzucony.
- `sha256`: `sha256sum plugins/<plugin>/<dll>`. Uwaga: manifest leży obok DLL — hash wykrywa podmianę biblioteki, nie chroni przed kimś, kto może zapisać też manifest (BACKLOG O-28a-1).
- Nieznane pola w manifeście są błędem.

## Pisanie pluginu

1. Utwórz projekt klas `net10.0`, skopiuj `samples/MojeKpir.Plugin.Hello/MojeKpir.Plugin.Hello.csproj`: referencje do `MojeKpir.Api`, `MojeKpir.Application` i `MojeKpir.Extensions.Abstractions` z `Private="false" ExcludeAssets="runtime"` (assembly rdzenia ma nie trafiać do katalogu pluginu), `EnableDynamicLoading`, `plugin.json` kopiowany do wyjścia.
2. Zaimplementuj `IModule` (`Name`, `AddServices`).
3. Dodaj elementy wg punktów rozszerzeń poniżej — każdy to nowa klasa, bez edycji rdzenia.
4. `dotnet publish -c Release` (lub `dotnet build`), skopiuj zawartość wyjścia (DLL pluginu, `*.deps.json`, `plugin.json`, ewentualne własne zależności) do `plugins/<id>/`.
5. Dodaj `id` do `Plugins:Allowed`, zrestartuj API.

## Dodatek z UI w 5 krokach

Dodatek (plugin) z własnym ekranem listy i formularza, danymi w bazie i tłumaczeniami — **bez przebudowy SPA i bez migracji bazy** ([ADR-069](adr/069-dodatki-ui.md)). Wzór i zarazem szablon: `samples/MojeKpir.Plugin.Notatki`.

1. **Wygeneruj projekt:** `scripts/new-plugin.sh Samochody --Vendor acme` → `samples/MojeKpir.Plugin.Samochody` (id dodatku `acme.samochody`; bez skryptu: `dotnet new install samples/MojeKpir.Plugin.Notatki` i `dotnet new mojekpir-plugin -n Samochody --Vendor acme`). Poza repozytorium buduj z `-p:MojeKpirRoot=<repozytorium MojeKPiR>`.
2. **Dane i API:** zmień `SamochodyDane` (rekord zapisywany jako dokument JSON w `IAddonDataStore` — izolacja firm, RLS, transakcja i audyt zapewnia rdzeń), walidator i endpointy CRUD (`GET {trasa}` → `{ items, nextCursor }`, `GET/PUT/DELETE {trasa}/{id}`, `POST {trasa}` → `{ id }`; `PUT` przyjmuje `wersja` — konflikt 409). Każde żądanie: `ITenantScoped` + `[RequiresPermission]`, każdy endpoint `.RequirePermission(...)`.
3. **Ekrany:** w `SamochodyEkrany : IAddonScreenProvider` opisz listę i formularz: pola (`AddonField`: nazwa jak w JSON API, typ `AddonFieldTypes`, klucz etykiety, wymagalność, opcje wyboru), uprawnienie odczytu i zapisu, `DataEndpoint`, powiązanie `FormScreen`/`ListScreen` i pozycję menu. Rdzeń sam doda menu, trasę `/dodatki/{id}/{ekran}`, metadane i edytor „Dostosuj widok” (zasób `dodatek.{id}.{ekran}`).
4. **Teksty:** klucze etykiet, tytułów, błędów i opisów uprawnień (`permission.{kod}`) w `Tlumaczenia/samochody.pl.json` i `.en.json` (kolejny język = kolejny plik).
5. **Instalacja:** `dotnet build -c Release`, skopiuj `bin/Release/net10.0/` do `plugins/samochody/` serwera, dopisz `acme.samochody` do `Plugins:Allowed` (opcjonalnie `sha256` w `plugin.json`), zrestartuj API. Administrator instancji sprawdzi stan w **Ustawienia → Dodatki** (`/ustawienia/dodatki`, `GET /api/v1/dodatki`): załadowany czy pominięty i dlaczego, wersja kontraktu, uprawnienia, SHA-256, odrzucone deklaracje ekranów.

Test dodatku: wzór `tests/MojeKpir.Plugins.Tests/DodatkiUiTests.cs` (rejestr i menu z filtrem uprawnień, metadane, układ, CRUD, 409, obca firma → 404, audyt). Ograniczenia v1 (filtry listy, akcje `_actions`, lookupy, własne komponenty web): BACKLOG O-28g-*.

## Punkty rozszerzeń

| Punkt | Jak | Uwagi |
|---|---|---|
| Komendy / zapytania | `ICommand<T>` / `IQuery<T>` + `IRequestHandler<,>` | Żądanie tenantowe: `ITenantScoped` + `[RequiresPermission("kod")]` (obowiązkowe, test architektury) |
| Układy interfejsu | klasa `IUkladZasob` (`FormularzUkladZasob<T>` / `ListaUkladZasob<T>`) | Ekran pluginu dostaje edytor „Dostosuj widok”, walidację, wersje i RLS; pola własne hosta wchodzą do katalogu same — [UKLADY-UI.md](UKLADY-UI.md) |
| Endpointy | klasa `IEndpoint`, `.RequirePermission("kod")` | Trasa pod `/api/v1/...`; brak `RequirePermission` łamie manifest bezpieczeństwa |
| Uprawnienia | `IPermissionProvider` | Kody muszą być w `permissions` manifestu; trafiają do szablonów ról |
| Tłumaczenia | osadzone `i18n.{modul}.{jezyk}.json` (`WithCulture="false"`) + `ITranslator` | Katalogi pluginu scalane z rdzeniem; zob. [TLUMACZENIA.md](TLUMACZENIA.md), przykład `samples/MojeKpir.Plugin.Hello` |
| Menu / nawigacja | `INavigationProvider` | Filtrowane uprawnieniami; etykieta może być kluczem tłumaczenia |
| Ekrany dodatku (UI bez przebudowy SPA) | `IAddonScreenProvider` (`MojeKpir.Extensions.Ui`, kontrakt 1.1) | Lista/formularz z deklaracji; menu, metadane, układ i trasa `/dodatki/{id}/{ekran}` od rdzenia (ADR-069) |
| Dane dodatku (bez migracji) | `IAddonDataStore` (`MojeKpir.Extensions.Data`, kontrakt 1.1) | Kolekcje dokumentów JSON per firma: filtr tenanta + RLS, transakcja komendy, audyt, backup, wersja (ADR-069) |
| Akcje zasobu (przyciski) | `IActionProvider<TResource>` | Obecnie per zasób; konfigurowalny rejestr akcji — osobny etap |
| Metadane UI | `IFieldMetadataProvider<T>`, `IListMetadataProvider<T>` | Dokładanie pól do istniejących formularzy |
| Walidacja | `AbstractValidator<T>` (FluentValidation) | Wykonywana w pipeline'ie |
| Zadania cykliczne | `IRecurringJob` | Quartz, kontekst tenanta wg konwencji jobów |
| Zdarzenia | `IEventHandler<TEvent>` (outbox) | Dostarczanie co najmniej raz — handler idempotentny |
| Raporty | `IReportDefinition` (`MojeKpir.Application.Raporty`) | Kod, nazwa, parametry (typ/wymagalność/domyślne), `RequiredPermission`, `ExecuteAsync` na portach/repozytoriach (filtr tenanta + RLS); widoczny w `GET /api/v1/raporty` bez zmian rdzenia (ADR-050) |
| Źródła raportów użytkownika | `IReportSource` (baza `ReportSource<T>`, `MojeKpir.Application.Raporty`) | Pola z typem, etykietą i uprawnieniem oraz wiersze z limitem; źródło pojawia się w edytorze raportów i `GET /api/v1/raporty/zrodla` (ADR-102) |
| Raporty z danych | `IReportProvider` | Dostarcza raporty zapisane jako dane (np. raporty użytkownika); wykonanie, eksport i audyt wspólne |
| Wielkości w porównaniu rok do roku | `IMetrykaMiesieczna` | Nowa wielkość miesięczna = nowa klasa z własnym uprawnieniem |
| Dane demo | `IDemoDataContributor` (`MojeKpir.Application.Demo`) | Jeden plik na moduł; dane tworzysz publicznym API przez `DemoContext` (obowiązują authz/tenant/audyt); ADR-054 |
| Źródła terminów kalendarza | `IDeadlineSource` (`MojeKpir.Application.Kalendarz`) | Kod, status weryfikacji, `Terminy(od, do, czyWolny)`; włączane per firma, niezweryfikowane oznaczane w UI (ADR-057) |
| Dni wolne od pracy | `IDniWolneZrodlo` | Dane świąt dla przesunięcia terminów na dzień roboczy; rdzeń nie zawiera żadnych (V-12b-1) |
| Kanały powiadomień | `INotificationChannel` | Nowy kanał = nowa klasa; skrzynka (`in-app`) jest obowiązkowa; użytkownik wybiera kanały w preferencjach (ADR-057) |
| Wysyłanie powiadomień z modułu | `INotificationService.NotifyAsync` | Klucz deduplikacji czyni wysyłkę idempotentną; link tylko jako ścieżka względna SPA |
| Formaty wymiany danych (import/eksport) | `IDataExchangeFormat` (`MojeKpir.Application.Wymiana`) | Nowy format pliku = nowa klasa; wykrywany skanem asemblii (ADR-061, `docs/WYMIANA-DANYCH.md`) |
| Encje wymiany danych | `IExchangeEntity` | Pola, filtry, walidacja wiersza i zapis przez istniejące komendy; własne uprawnienia encji |
| Formaty eksportu raportów | `IReportExporter` | Nowy format = nowa klasa; wymusza unikalność `Format` |
| Typy dokumentów, parsery wyciągów, szablony e-mail/PDF | rejestry z etapów funkcjonalnych (np. `IDocumentTypeDefinition`) | Nowy typ = nowa klasa implementująca interfejs rejestru; dostępność zależy od etapu |
| Sekcje raportu zgodności dla kontroli | `IComplianceSection` (`MojeKpir.Application.RaportZgodnosci`) | Jedna klasa = jedna sekcja pakietu ZIP: kod (`^[a-z][a-z0-9-]{0,39}$`), klucz tłumaczenia nazwy, kolejność, wymagane uprawnienie; pliki tylko przez `context.Pliki` (katalog sekcji), dane przez porty modułów; pakiet dostaje manifest SHA-256 i podpis HMAC automatycznie (ADR-108) |
| Karty pulpitu | `IKartaPulpitu` (`MojeKpir.Application.Pulpit`) | Jedna klasa = jedna karta: kod, kolejność, wymagane uprawnienie, `PobierzAsync`; teksty `pulpit.karta.{kod}`, `.pusto`, `.link`. Tylko szybki odczyt; `null`, gdy karta nie dotyczy firmy. Układ użytkownika i firmy działa bez dodatkowego kodu (ADR-119) |
| Kontrole „Zdrowie księgi” | `IKontrolaSpojnosci` (`MojeKpir.Application.ZdrowieKsiegi`) | Jedna klasa = jedna kontrola: kod, kolejność, wymagane uprawnienie, `SprawdzAsync`; teksty `zdrowie.kontrola.{kod}` i `.opis`. Tylko odczyt przez porty modułów; gdy brakuje danych, zwróć `WynikKontroli.Niesprawdzona`, nie pusty wynik (ADR-109) |
| Sposoby finansowania w symulatorze zakupu | `ISposobFinansowania` (`MojeKpir.Domain.Symulacje`) | Jedna klasa = jeden sposób: przepływy, wartość do amortyzacji, liczba rat; rejestracja w `SymulacjeModule`, tekst `symzakup.finansowanie.{kod}` (ADR-110) |
| Zachowania pipeline'u | `IPipelineBehavior<,>` | Kolejność wg konwencji rdzenia; nie wolno omijać tenant/authz/audytu |

**Wkrótce (osobne etapy):** pola własne (definiowane w danych per tenant) oraz konfigurowalny rejestr akcji/przycisków (`_actions`) — pluginy będą dokładać typy pól i akcje nowymi plikami rejestrów, bez edycji istniejących.

## Gwarancje bezpieczeństwa

Plugin nie omija izolacji tenantów (filtr EF + RLS dotyczą wspólnego `DbContext`), authz (`RequirePermission` + `AuthorizationBehavior`) ani audytu — działa w tym samym pipeline'ie. Egzekwują to testy `tests/MojeKpir.Plugins.Tests` oraz testy architektury rdzenia. Kontrakt `MojeKpir.Extensions.Abstractions` nie zależy od rdzenia (`ExtensionsAbstractionsTests`).

## Test pluginu

Wzór: `tests/MojeKpir.Plugins.Tests` — buduje plugin jako osobne DLL, kopiuje do tymczasowego `plugins/` i uruchamia API przez `ApiFactory` z `Plugins__Directory` / `Plugins__Allowed__0` w zmiennych środowiskowych (ustawiane **przed** zbudowaniem hosta). Sprawdź: 401 bez tokena, 403 dla złej roli, 200 happy path, 400 walidacji.
