# ADR-062: Układy interfejsu (formularze i listy jako dane użytkownika)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 35
- **Decydujący:** właściciel projektu (wymaganie: użytkownik sam układa każdy formularz i listę i zapisuje układ)
- **Powiązane:** ADR-044 (UI sterowany metadanymi), ADR-046 (pola własne), ADR-047 (dostosowania akcji), ADR-006 (licencje)

## Kontekst

Metadane (`/metadane`) opisują pola i kolumny, ale nie ich rozmieszczenie. Użytkownik ma móc przestawić pola, podzielić je na sekcje i zakładki, ukryć niepotrzebne, zmienić etykiety, szerokości i kolejność kolumn list — i zapisać to dla siebie lub całej firmy, bez zmiany kodu i migracji.

## Decyzja

1. **Układ to dane, nie uprawnienia.** Agregat `UkladInterfejsu` (tenantowy, RLS, xmin) trzyma: zasób (`kontrahent.formularz`, `kontrahent.lista`, `firma.formularz`), zakres (firma albo użytkownik), nazwę, numer wersji, wersję schematu, JSON układu i flagę aktywności. Układ nigdy nie nadaje dostępu: serwer nadal filtruje pola wg uprawnień, a układ może tylko zawęzić prezentację (np. `tylkoDoOdczytu` zaostrza `Editable`, nigdy go nie poluzowuje).
2. **Rozstrzyganie:** układ użytkownika > układ firmy > domyślny z metadanych. Wersje są historią (do 100 na układ); przywrócenie tworzy nową wersję. „Przywróć domyślny” dezaktywuje układ danego zakresu.
3. **Walidacja po stronie serwera** względem katalogu pól zasobu (w tym pól własnych dodawanych dynamicznie): nieznane i zdublowane klucze → 400; pola wymagane bez wartości domyślnej nie mogą zostać ukryte; lista musi mieć widoczną kolumnę; sortowanie tylko po kolumnie sortowalnej; limity (64 KB, 10 zakładek, 50 sekcji, 400 pól, siatka 12 kolumn, etykieta ≤ 80 znaków bez `<`, `>` i znaków sterujących). Klucze sprawdzane są względem katalogu z pełnymi uprawnieniami (układ firmy ma działać dla każdego), a edytor dostaje katalog z uprawnieniami bieżącego użytkownika.
4. **Ukrycie to tylko prezentacja.** `FieldMetadata.Visible` nie jest ruszane; ukrycie żyje w `uklad.pola[].widoczne`. Klient nadal wysyła wartość pola ukrytego układem (zapobiega utracie danych przy PUT). Ukryte kolumny list są usuwane po stronie serwera.
5. **JSON przez port.** Application używa typowanego modelu (`UkladModel`), a serializację (STJ, głębokość ≤ 8) realizuje `IUkladSerializer` w Infrastructure. Nowy zasób = nowa klasa `IUkladZasob` (wzorce `FormularzUkladZasob<T>`, `ListaUkladZasob<T>`), bez edycji istniejących plików.
6. **Uprawnienia:** `uklady.odczyt`, `uklady.preferencje` (układ osobisty), `uklady.firma` (układ firmy i udostępnianie). Endpointy `/api/v1/uklady*` są wyłącznie dla człowieka (bez `[AllowApiKey]`, wykluczone z MCP z uzasadnieniem w `McpExclusions`).
7. **Backup:** kontrybutor `uklady_ui` przywraca tylko układy firmy (`uzytkownik_id is null`); układy osobiste są preferencjami i nie przechodzą między instalacjami.
8. **Współbieżność:** `oczekiwanaWersja` przy aktualizacji (409 przy konflikcie). Jeden aktywny układ na zakres pilnuje aplikacja (bez unikalnego indeksu, by nie zależeć od kolejności poleceń EF); rozstrzyganie wybiera najnowszy.
9. **Frontend:** silnik układu w `dynamic-form` i `dynamic-list` (siatka 12 kolumn, sekcje, zakładki, kontenerowe zapytanie CSS: poniżej 600 px jedna kolumna) oraz komponent `mkp-dostosuj-widok` z edytorem `mkp-uklad-edytor`. Przeciąganie: Angular CDK drag-drop (MIT, patrz ADR-006), z pełną obsługą klawiatury (Spacja chwyta/upuszcza, strzałki przesuwają, Alt+←/→ szerokość, Delete ukrywa, Esc anuluje, Ctrl+Z cofa) i komunikatami `aria-live`. Operacje edytora to czyste funkcje (`core/uklady/uklad-model.ts`) z testami jednostkowymi.

## Konsekwencje

- Nowy ekran oparty na metadanych dostaje edytor za darmo (patrz `docs/UKLADY-UI.md`).
- Etykiety są tekstem — renderowane przez interpolację Angulara, zawsze escapowane; serwer odrzuca `<`, `>` i znaki sterujące (T70).
- Otwarte kwestie: BACKLOG O-35-*.
