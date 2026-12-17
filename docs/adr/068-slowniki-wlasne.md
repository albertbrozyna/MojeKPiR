# ADR-068: Słowniki własne (listy wartości definiowane przez użytkownika)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-17
- **Etap:** 28f
- **Decydujący:** właściciel projektu (wymaganie: „opcja tworzenia własnych słowników, jeśli nie ma czegoś takiego”)
- **Powiązane:** ADR-044 (UI z metadanych), ADR-046 (pola własne), ADR-062 (układy interfejsu), ADR-064 (tłumaczenia)

## Kontekst

Pola własne typu `choice`/`multichoice` mają listę wartości wpisaną w definicji pola — tej samej listy nie da się użyć w kilku polach ani w innych modułach, a jej zmiana wymaga edycji definicji. Słowniki reguł podatkowych są danymi przepisów (z datą obowiązywania) i nie służą użytkownikowi. Brakowało ogólnego mechanizmu „listy wartości” zarządzanej przez użytkownika (branże, statusy, kategorie kosztów…), wielojęzycznej i rozszerzalnej przez pluginy.

## Decyzja

1. **Agregat `SlownikWlasny` per tenant** (tabela `slowniki_wlasne`, RLS `TenantRls.Enable`, xmin): kod unikalny w firmie i **niezmienny** (zapisują go dane), nazwa wielojęzyczna (`LocalizedText`: tekst domyślny + `język → tekst`, fallback jak w ADR-064), opis, flaga aktywności. Limity: 200 słowników na firmę, 500 pozycji na słownik.
2. **Pozycje w JSONB wiersza słownika** (kod stały, etykieta wielojęzyczna, kolejność, aktywna, opcjonalny kolor `#rrggbb` i wartość pomocnicza). Słownik jest mały i ładowany w całości, więc osobna tabela (z własnym RLS) nic nie daje. **Pozycji się nie usuwa** — tylko dezaktywuje (stare wartości w danych pozostają poprawne i wyświetlalne); kod nieaktywnej pozycji nadal jest zajęty.
3. **Rejestr `RejestrSlownikow`** (rdzeń Application) łączy słowniki firmy ze **słownikami wbudowanymi** z kodu/pluginów: punkt rozszerzeń `ISlownikZrodlo` (nowa klasa w module/pluginie, skan assembly). Słowniki wbudowane są tylko do odczytu, ich kody są zarezerwowane, a etykiety mogą być kluczami katalogu tłumaczeń pluginu. Duplikat kodu wbudowanego = błąd konfiguracji.
4. **Typ pola własnego `slownik`** (nowy plik w `PolaWlasne/Types`): opcja `{"slownik":"kod"}`, wartość = kod aktywnej pozycji aktywnego słownika (walidacja przy zapisie), filtr `eq` (JSONB `@>`), sortowanie tekstowe. W metadanych UI typ `slownik` z `lookupSource` = kod słownika; SPA pobiera opcje z `GET /api/v1/slowniki/{kod}/pozycje` (etykiety wg `Accept-Language` → użytkownik → firma → domyślny).
5. **API** `/api/v1/slowniki*` (CQRS, `slowniki.odczyt` / `slowniki.edycja`, audyt przez `IAuditSubject`, historia z dziennika audytu), metadane formularza i listy z zasobami układów `slownik.formularz` / `slownik.lista`, `_actions` z rejestru, pozycja menu „Ustawienia → Słowniki”. Backup: kontrybutor `slowniki` (przywracany przed modułami z polami własnymi).

## Alternatywy

- **Rozszerzyć `choice` o odwołanie do słownika** — mieszałoby dwa modele opcji w jednym typie; osobny typ to nowy plik (OCP) i prostsza walidacja.
- **Osobna tabela pozycji** — lepsza przy dużych słownikach i wyszukiwaniu pozycji, ale wymaga drugiej polityki RLS i łączenia; przy limicie 500 pozycji zbędna (do rewizji, gdyby słowniki miały rosnąć).
- **Twarde usuwanie pozycji z kontrolą użycia** — wymaga skanu wszystkich kolumn JSONB pól własnych; dezaktywacja jest prostsza i bezpieczna dla danych.

## Konsekwencje

- Inne moduły mogą wstrzyknąć `RejestrSlownikow` (np. kategorie dokumentów) zamiast budować własne listy.
- Otwarte kwestie: BACKLOG O-28f-*.
