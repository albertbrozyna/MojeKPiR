# Pola własne (cechy) — jak rozszerzać

Decyzja: [ADR-046](adr/046-pola-wlasne.md). Kod: `src/MojeKpir.Application/PolaWlasne/`, `src/MojeKpir.Infrastructure/PolaWlasne/`, `src/MojeKpir.Api/PolaWlasne/`.

## Użycie (API)

- Definicje: `GET/POST /api/v1/pola-wlasne/definicje`, `GET/PUT .../{id}`, `POST .../{id}/archiwizuj|przywroc`, `PUT .../kolejnosc`; katalog typów: `GET /api/v1/pola-wlasne/typy` (schematy opcji, operatory filtrów, rozszerzalne encje). Uprawnienia: `pola-wlasne.odczyt`, `pola-wlasne.zarzadzanie`.
- Wartości: pole `polaWlasne` w endpointach encji (np. Kontrahent). Brak pola = bez zmian, `null` przy kluczu = usunięcie wartości.
- Filtr listy: `?polaWlasne.klasa=a&polaWlasne.waga.gt=10` (operatory `eq`, `contains`, `gt`, `lt`; pierwszy operator typu jest domyślny); sortowanie: `sort=polaWlasne.waga`. Tylko pola przeszukiwalne, niewrażliwe.
- Klucz, typ i wrażliwość są niezmienne. Archiwizacja ukrywa pole, ale zachowuje wartości.

## Jak uczynić kolejną encję rozszerzalną

1. **Host** — nowy plik w `Application/PolaWlasne/Hosts/` (wzór: `KontrahentPolaWlasne.cs`): klasa `ICustomFieldsHost` (`EntityType` = slug, `EntityClrType`, `WritePermission`), opcjonalnie `ICustomFieldReferenceTarget` (jeśli encja ma być celem referencji) i dostawcy metadanych UI (`CustomFieldsMetadata.Fields/List`).
2. **EF** — w konfiguracji encji: `builder.HasCustomFields("ix_<tabela>_pola_wlasne_gin")` (osobny plik konfiguracji, wzór `KontrahentCustomFieldsConfiguration.cs`). Dodaj migrację (kolumna `pola_wlasne jsonb NOT NULL DEFAULT '{}'` + indeks GIN `jsonb_path_ops`); RLS i granty tabeli już obowiązują.
3. **Handlery** — w komendach tworzenia/zmiany wywołaj `ICustomFieldsService.ApplyAsync(entityType, entity, id, dane.PolaWlasne, isNew, ct)`; w odczycie `ReadAsync` (wrażliwe tylko w szczegółach); w handlerach metadanych `PreloadAsync`. Lista: `WithCustomFieldFilters` / `OrderByCustomField` w repozytorium (wzór: `KontrahenciInfrastructure.SearchAsync`).
4. **API** — DTO z `polaWlasne` i przekazanie `CustomFieldQueryParser.Parse(query)` do wyszukiwania.
5. **Testy** — `CustomFieldsConventionTests` sprawdza automatycznie mapowanie hosta; dodaj testy authz/izolacji endpointów encji.

## Jak dodać typ pola

Nowy plik z klasą `IFieldType` (dziedzicz po `FieldTypeBase`; wzór: `Types/BoolFieldType.cs`) w rdzeniu albo w pluginie — skan assembly rejestruje go automatycznie (`Key` unikalny, duplikat = błąd startu). Zaimplementuj: `OptionsSchemaJson`, `ValueSchemaJson`, `ValidateOptions`, `NormalizeAsync` (walidacja + postać zapisu; money = `{"kwota":"12.50","waluta":"PLN"}`, decimal jako liczba JSON), `FilterOperators` + `PlanFilter` (parametry, bez konkatenacji SQL), `SortKind`, `UiHints`. Dodaj test jednostkowy typu (wzór: `FieldTypesTests`). Typ pojawi się w `GET /pola-wlasne/typy` i w metadanych UI; SPA potrzebuje renderera dla nowego `UiHints.Type` (`web/src/app/shared/ui/dynamic-form.ts`, `dynamic-list.ts`); edytor opcji w `/ustawienia/pola-wlasne` powstaje automatycznie ze schematu opcji typu.

## Wybór ze słownika (`slownik`, ADR-068)

Typ `slownik` odwołuje się do słownika własnego lub wbudowanego zamiast trzymać listę wartości w definicji: `{"typ":"slownik","opcje":{"slownik":"branze"}}`. Wartość = kod aktywnej pozycji, filtr `eq`. Metadane UI: `type: "slownik"`, `lookupSource` = kod słownika (renderer `mkp-pole-slownik`). Zarządzanie słownikami: `docs/SLOWNIKI.md`.
