# ADR-046: Pola własne (cechy) per tenant — JSONB + definicje w danych

- **Status:** Zaproponowany
- **Data:** 2026-12-12
- **Etap:** 28b
- **Decydujący:** właściciel projektu (wybór JSONB + tabela definicji + indeks GIN)

## Kontekst

CLAUDE.md wymaga, by każda encja wskazana jako rozszerzalna dawała się rozszerzyć o dowolne pola definiowane w danych per tenant, bez migracji i zmiany kodu, z walidacją, uprawnieniami, audytem, szyfrowaniem (opcja), filtrem, metadanymi UI (ADR-044), eksportem i API. Nowy typ pola ma być nowym plikiem (OCP), także z pluginu.

## Decyzja

1. **Magazyn:** wartości w kolumnie `pola_wlasne jsonb NOT NULL DEFAULT '{}'` encji-hosta + indeks GIN (`jsonb_path_ops`); definicje w tabeli `pola_wlasne_definicje` (tenant-scoped, RLS, `xmin`, brak DELETE dla roli aplikacji).
2. **Agregat `DefinicjaPola`:** klucz (slug `^[a-z][a-z0-9_]{0,39}$`), typ i flaga `wrazliwe` są **niezmienne** po utworzeniu; definicji się nie usuwa (archiwizacja ukrywa pole w API/UI, ale zachowuje wartości w JSONB; przywrócenie je ujawnia). Historia z audytu. Pole wrażliwe nie może być przeszukiwalne ani mieć wartości domyślnej.
3. **Rejestr typów:** `IFieldType` wykrywane skanem assembly (rdzeń + pluginy); typ dostarcza schemat opcji i wartości (JSON Schema), walidację/normalizację, plan filtra (operatory `eq/contains/gt/lt`), rodzaj sortowania i wskazówkę UI. Typy: text, longtext, integer, decimal, bool, date, money, choice, multichoice, reference, email, url.
4. **Host:** marker `ICustomFieldsHost` (jeden plik na encję) + `HasCustomFields<T>()` w konfiguracji EF. Wartości to właściwość cienia `_PolaWlasne` (typ `CustomFieldValues`, konwerter do jsonb); prefiks `_` włącza ją do audytu, a `ToString()` maskuje wartości zaszyfrowane.
5. **Warstwy:** Application/Domain nie mogą używać `System.Text.Json` (test architektury), więc wartości to neutralne drzewo `FieldNode`, parsowane przez port `IFieldNodeParser` (Infrastructure); konwerter JSON w Api.
6. **Szyfrowanie:** pola wrażliwe przez `IFieldEncryptor` (envelope, ADR-018), kontekst `(tenant, "pole-wlasne", "{encja}:{id}:{klucz}")`, w JSONB leży `{"$enc":"…"}`; re-szyfrowanie DEK przez `IReencryptable`. Wartości wrażliwe zwracane tylko w szczegółach/odpowiedzi create-update, nigdy w listach.
7. **Zapytania:** filtr `polaWlasne.<klucz>[.op]=wartość` (maks. 5) przez `FromSqlRaw` ze stałymi szablonami SQL i parametrami (`@>` na GIN, ILIKE z escapowaniem, funkcje SQL `pola_wlasne_liczba/kwota/tekst`); sortowanie `sort=polaWlasne.<klucz>` przez DbFunctions. Brak konkatenacji SQL z danych użytkownika.
8. **Semantyka PUT:** brak `polaWlasne` = bez zmian; klucz = `null` usuwa wartość; pozostałe klucze zostają; domyślne stosowane tylko przy tworzeniu; wymagalność sprawdzana po scaleniu; nieznany klucz = 400.
9. **Metadane UI:** pola pojawiają się dynamicznie per tenant jako `polaWlasne.<klucz>` (kolejność 1000+, sekcja domyślna „Pola własne”), kolumny/filtry/sortowania listy tylko dla aktywnych i przeszukiwalnych.
10. **Uprawnienia:** `pola-wlasne.odczyt`, `pola-wlasne.zarzadzanie` (odstępstwo od `polaWlasne.*` z briefu: regex kodów uprawnień nie dopuszcza camelCase). Edycja wartości wymaga uprawnienia zapisu hosta (np. `kontrahenci.edycja`).

## Alternatywy

| Alternatywa | Zalety | Wady | Powód odrzucenia |
|---|---|---|---|
| EAV (tabela wartości) | proste indeksy per typ | JOIN-y, wolne listy, trudny audyt | gorsza wydajność i złożoność zapytań |
| Kolumny dynamiczne (DDL per tenant) | typowane | migracje per tenant, sprzeczne z „bez migracji” | wymaganie właściciela |
| Osobna kolumna JSONB per pole | — | — | brak sensu bez DDL |
| JSONB + definicje (wybrane) | elastyczne, GIN, atomowy zapis | brak więzów typu w DB | walidacja w aplikacji (rejestr typów) |

## Konsekwencje

- **Pozytywne:** nowe pole/typ/encja bez zmiany rdzenia; izolacja tenantów (RLS + filtr); pluginy dodają typy.
- **Negatywne / koszty:** typ i klucz niezmienne (zmiana = nowa definicja); wartości historyczne nie są rewalidowane po zmianie opcji; `FieldNode` zamiast STJ w warstwach wewnętrznych.
- **Egzekwowanie:** testy architektury (brak STJ/EF w Application), testy typów, authz, izolacji (`DefinicjaPolaIsolation`), współbieżności, konwencja hostów (`CustomFieldsConventionTests`), snapshoty OpenAPI i uprawnień.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| PostgreSQL: typy i indeksy JSONB (`jsonb_path_ops`) | https://www.postgresql.org/docs/current/datatype-json.html | 2026-12-12 | operator `@>` obsługiwany przez GIN |
