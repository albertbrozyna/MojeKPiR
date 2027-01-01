# Wymiana danych (import / eksport)

Ogólny mechanizm przenoszenia danych między MojeKPiR a innymi programami (ADR-061). Nie opisujemy ani nie obiecujemy zgodności z formatami konkretnych programów: pliki są zwykłym CSV, JSON lub XLSX, a dopasowanie kolumn robi użytkownik (i zapisuje je jako **profil**).

## Co można wymieniać

`GET /api/v1/wymiana/katalog` zwraca encje (**kontrahenci** i **środki trwałe** `srodki-trwale`), ich pola (z typem, wymagalnością, tożsamością i podpowiedziami), filtry eksportu, formaty i limity. Pola własne (`pw.<klucz>`) są dodatkowymi kolumnami, o ile nie są wrażliwe i nie są referencjami.

Tożsamość rekordu kontrahenta to NIP (`identyfikator`). Rekord z NIP już istniejącym w firmie jest duplikatem: w trybie `pomin` jest pomijany, w trybie `aktualizuj` — uzupełniany niepustymi wartościami z pliku. Powtórzony NIP w tym samym pliku: liczy się pierwsze wystąpienie.
Gdy plik nie ma kolumn `dostawca`/`odbiorca`, nowy kontrahent dostaje oznaczenie *odbiorca*. Adres musi być kompletny (ulica, numer, kod, miejscowość) albo pusty.

## Formaty

| Kod | Odczyt | Zapis | Uwagi |
|---|---|---|---|
| `csv` | tak | tak | Separator `auto`/`;`/`,`/`tab`/`\|`; kodowanie `auto` (BOM → UTF-8 → Windows-1250), `utf-8`, `windows-1250`, `iso-8859-2`; format daty (`yyyy-MM-dd`, `dd.MM.yyyy`, …); separator dziesiętny `,` lub `.`; pomijanie wierszy; plik bez nagłówka — kolumny `#1`, `#2`… Zapis: UTF-8 z BOM, `;`, przecinek dziesiętny. |
| `json` | tak | tak | `{"schemat":"mojekpir.wymiana","wersja":1,"encja":"kontrahenci","rekordy":[{...}]}` albo goła tablica obiektów. Klucze to klucze pól (`nazwa`, `identyfikator`, `adres.miejscowosc`, `pw.segment`); zagnieżdżone obiekty są spłaszczane do kropek (głębokość ≤ 3), tablice odrzucane. |
| `xlsx` | tak | tak | Odczyt: pierwszy lub wskazany arkusz (opcja `arkusz`), wartości (bez wykonywania formuł), daty wg formatu komórki. Zapis przez eksporter raportów. |

## Import krok po kroku

Wszystkie kroki przyjmują `multipart/form-data`; **pola tekstowe muszą poprzedzać pole `plik`**.

1. `POST /wymiana/import/rozpoznaj` — pola: `encja`, opcjonalnie `format`, `profilId`, `opcje` (JSON). Zwraca format, kodowanie, nagłówki, próbkę i `sugerowaneMapowanie` (dopasowanie nagłówków do pól po nazwie i aliasach, bez rozróżniania wielkości liter i polskich znaków).
2. `POST /wymiana/import/podglad` — jak wyżej plus `mapowanie` (JSON: nagłówek pliku → klucz pola), `tryb` (`pomin`/`aktualizuj`). Próbny przebieg: liczby nowych/aktualizacji/duplikatów/błędnych, lista błędów wierszy (z numerem wiersza i polem), próbka wartości. Niczego nie zapisuje.
3. `POST /wymiana/import` — to samo żądanie zatwierdza import w jednej transakcji; opcjonalnie `pominBledne=true`, nagłówek `Idempotency-Key`. Odpowiedź 201 (nowy import) albo 200 z `powtorzony=true`, gdy ten sam plik z tym samym mapowaniem już zaimportowano.

Błędne wiersze blokują zatwierdzenie (422), chyba że `pominBledne=true`. Historia: `GET /wymiana/importy`, `GET /wymiana/importy/{id}`.

## Własny profil mapowania

Profil to zapisane ustawienia importu: nazwa, encja, format, opcje formatu i mapowanie. Nie ma profili „fabrycznych” — przygotuj własny:

```json
POST /api/v1/wymiana/profile
{
  "nazwa": "Moj eksport z arkusza",
  "encja": "kontrahenci",
  "format": "csv",
  "opcje": { "separator": ";", "kodowanie": "windows-1250", "formatDaty": "dd.MM.yyyy", "separatorDziesietny": "," },
  "mapowanie": { "Nazwa firmy": "nazwa", "NIP": "identyfikator", "Miasto": "adres.miejscowosc", "Segment": "pw.segment" }
}
```

Klucze mapowania to nagłówki pliku (przy braku nagłówka `#1`, `#2`, …), wartości — klucze pól z katalogu. Nieznane pole docelowe jest odrzucane (400). Profil wskazujesz w imporcie przez `profilId`; jawne `opcje`/`mapowanie` w żądaniu mają pierwszeństwo. W SPA kreator (`/wymiana`) pozwala zapisać mapowanie jako profil jednym przyciskiem.

## Eksport

- `POST /wymiana/eksport` `{ "encja", "format", "filtry": {"q": "...", "oznaczenie": "dostawca", "kraj": "PL", "zarchiwizowani": "false"}, "kolumny": [...] }` — plik w odpowiedzi; do `MaksWierszyEksportuSynchronicznego` wierszy, powyżej 422 `wymiana.eksport.za_duzy`.
- `POST /wymiana/eksport/zadania` (202) — zadanie w tle (job `wymiana-eksport-kolejka`); stan `GET /wymiana/eksport/zadania/{id}` (`oczekuje`, `wtoku`, `gotowy`, `blad`); plik `GET …/{id}/plik`; wynik wygasa po TTL, `DELETE` usuwa go wcześniej.
- Ochrona przed wstrzyknięciem formuł: komórki zaczynające się od `=`, `+`, `-`, `@` lub znaku sterującego dostają prefiks `'`; import go zdejmuje (round-trip).

## Limity i bezpieczeństwo

Sekcja konfiguracji `Wymiana`: `MaksRozmiarBajtow` (10 MiB), `MaksWierszy` (20 000), `MaksKolumn` (200), limit komórki (10 000 znaków), XLSX: rozpakowane ≤ 50 MiB, ≤ 100 wpisów, współczynnik kompresji ≤ 200; `MaksWierszyEksportuSynchronicznego` (5 000), `MaksWierszyEksportu` (200 000), TTL wyniku (24 h), `MaksAktywnychZadan` (5). Przekroczenie rozmiaru pliku daje 413. DTD w XLSX jest zabronione, formuły nie są wykonywane. Wszystkie dane są izolowane per firma (RLS).

## Rozszerzanie (pluginy)

- Nowy format: klasa `IDataExchangeFormat` (`Code`, `Read`/`Write`, `CanRead`/`CanWrite`, `Recognizes` do automatycznego wykrywania) — skan asemblii wykrywa ją także w pluginie.
- Nowa encja: klasa `IExchangeEntity` — pola (`FieldsAsync`), filtry, `CheckAsync` (walidacja wiersza w próbnym przebiegu), `ApplyAsync` (zapis przez istniejące komendy), `ExportAsync`. Uprawnienia encji (`ReadPermission`/`WritePermission`) są sprawdzane obok `wymiana.*`. Wzór: `KontrahenciExchangeEntity`.

## Środki trwałe i WNiP (`srodki-trwale`)

Jeden wiersz to jedna karta, a tożsamością jest `numerInwentarzowy` (ADR-114). Import wymaga `srodki-trwale.edycja`, eksport `srodki-trwale.odczyt`.

- **Wymagane dla nowej karty:** `numerInwentarzowy`, `nazwa`, `dataNabycia`, `wartoscPoczatkowa`, `metoda`. Metoda to kod (`liniowa`) albo nazwa z formularza.
- **Środek amortyzowany wcześniej:** `otwarcieDo` (ostatni miesiąc dotychczasowych odpisów, data albo `RRRR-MM`), `otwarcieUmorzenie` (ich suma) i `otwarcieWTymRoku` (część z roku tego miesiąca; niepotrzebna, gdy to grudzień albo środek jest w całości zamortyzowany). `otwarcieKoszt` podaje się tylko wtedy, gdy nie całe odpisy były kosztem. Wartość początkowa obejmuje wtedy wcześniejsze ulepszenia.
- **Tryb `aktualizuj`** zmienia tylko karty bez odpisów i zmian wartości zapisanych w programie (`st.po_pierwszym_odpisie`).
- **Oświadczenia** (`oswiadczenia`) to kody rozdzielone znakiem `|`.
- **Eksport** podaje odpisy zrobione do tej pory jako stan otwarcia, więc plik można wczytać do innej firmy i amortyzować dalej. Środki zbyte dołącza filtr `zbyte`. Historia ulepszeń i dane zbycia nie są eksportowane.
