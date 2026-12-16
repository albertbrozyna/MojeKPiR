# Układy interfejsu

Użytkownik układa formularze i listy sam: przycisk **Dostosuj widok** na ekranie otwiera edytor. Decyzje: [ADR-062](adr/062-uklady-interfejsu.md).

## Model

Układ (`UkladModel`, JSON, wersja schematu 1):

| Część | Opis |
|---|---|
| `zakladki[]` | `id`, `etykieta`, `kolejnosc` (do 10) |
| `sekcje[]` | `id`, `etykieta`, `zakladka`, `kolejnosc`, `kolumny` (1–12), `zwinieta` (do 50) |
| `pola[]` | `klucz`, `widoczne`, `etykieta`, `kolejnosc`, `sekcja`, `wiersz`/`kolumna`, `szerokosc` (rozpiętość 1–12), `wyrownanie`, `polozenie`, `tylkoDoOdczytu`, `podpowiedz` |
| `kolumny[]` | listy: `klucz`, `widoczna`, `etykieta`, `kolejnosc`, `szerokosc` (40–800 px), `wyrownanie` |
| `sortowanie` | listy: `klucz`, `kierunek` |

Zasób to klucz typu `kontrahent.formularz`, `kontrahent.lista`, `firma.formularz`. Zakres: `firma` (wymaga `uklady.firma`) albo `ja` (`uklady.preferencje`). Rozstrzyganie: użytkownik, potem firma, potem domyślny z metadanych.

## API (`/api/v1/uklady`)

`GET zasoby`, `GET rozwiaz?zasob=`, `GET /` (lista), `GET {id}`, `GET {id}/historia`, `POST /` (utwórz), `PUT {id}` (z `oczekiwanaWersja`), `POST {id}/aktywuj`, `POST resetuj`, `POST {id}/przywroc`, `POST {id}/udostepnij-firmie`, `DELETE {id}`. Odpowiedzi `GET .../metadane*` zawierają pole `uklad` z układem już rozstrzygniętym; klient go tylko wyświetla.

## Walidacja i bezpieczeństwo

Serwer sprawdza układ względem katalogu pól: nieznany lub zdublowany klucz, ukrycie pola wymaganego (bez wartości domyślnej), brak widocznej kolumny listy, rozmiar powyżej 64 KB, siatka poza 12 kolumnami, etykieta z `<`, `>` lub znakami sterującymi — to 400 z kluczem `pola[klucz]`. Układ nigdy nie daje dostępu do pola, którego użytkownik nie widzi, i nie pomija walidacji wymaganych pól (klient wysyła także pola ukryte układem).

## Jak nowy ekran dostaje edytor

1. **Backend:** nowy plik z klasą `IUkladZasob` (np. dziedziczącą po `FormularzUkladZasob<TMeta>` lub `ListaUkladZasob<TMeta>`; wzór: `Application/Kontrahenci/KontrahentUkladyUI.cs`) — klucz zasobu, uprawnienie odczytu, źródło katalogu pól. Skan w `Application/DependencyInjection.cs` rejestruje go sam.
2. W handlerze metadanych wstrzyknij `IUkladyUiApplier` i zastosuj `ZastosujFormularzAsync` lub `ZastosujListeAsync` (odpowiedź dostaje `Uklad`).
3. **Frontend:** w szablonie ekranu dodaj `<mkp-dostosuj-widok zasob="…" [domyslnePola]="…" (zapisano)="przeladuj()"/>` i przekaż `meta.uklad` do `mkp-dynamic-form` (`[uklad]`) lub `mkp-dynamic-list` (czyta go z metadanych). Wzór: `features/kontrahenci/*`.

## Pola własne i pluginy

Pole własne (ADR-046) trafia do katalogu zasobu hosta automatycznie, więc pojawia się w edytorze, w palecie ukrytych pól i może być przestawiane jak każde inne. Plugin dodaje własny zasób jako `IUkladZasob` w swoim DLL — ta sama walidacja, RLS i audyt, bez edycji rdzenia.

## Edytor (a11y)

Pola i kolumny to elementy `role="button"` z `aria-roledescription` i opisem pozycji. Klawiatura: Spacja chwyta/upuszcza, strzałki przesuwają, Alt+←/→ zmienia szerokość, Delete ukrywa (pole wymagane — komunikat odmowy), Esc anuluje, Ctrl+Z/Ctrl+Shift+Z cofa i ponawia. Komunikaty trafiają do regionu `aria-live="polite"`. Paleta ukrytych pól, panel właściwości pola, zarządzanie sekcjami i zakładkami, zapis osobisty/firmowy, przywracanie domyślnego i historia wersji. Poniżej 600 px siatka degraduje się do jednej kolumny.

## Zakres wdrożenia

Kontrahenci (formularz, lista), firma (formularz) oraz księga KPiR (`kpir.lista`, `kpir.formularz` — katalog pól i kolumn pochodzi ze wzoru KPiR z danych). Wyciągi, raporty i katalog: BACKLOG O-35-3.
