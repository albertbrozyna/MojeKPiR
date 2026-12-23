# ADR-078: Dokumenty zakupu, kategorie kosztów i duplikaty (05c-1)

- **Status:** Przyjęty
- **Data:** 2026-12-23
- **Etap:** 05c-1
- **Decydujący:** sesja (domyślne rozstrzygnięcia; pytania w BACKLOG P-29…P-31)

## Źródła

Ustawa o PIT (t.j. Dz.U. 2026 poz. 592): art. 11a ust. 2, art. 22 ust. 6b, art. 23 ust. 1 pkt 1 lit. b, 23, 43 lit. a, 46, 46a, ust. 5a. Ustawa o VAT (t.j. Dz.U. 2026 poz. 1263): art. 86a ust. 1 i 3,
art. 88 ust. 1 pkt 4, art. 106e ust. 5 pkt 3, art. 145n. Rozporządzenie KPiR (Dz.U. 2025 poz. 1299): objaśnienia do kolumn kosztowych. Odczyt 2026-12-23.

## Decyzje

1. **Osobny agregat `DokumentZakupu`**, a nie `Faktura` z kierunkiem zakup (odstępstwo od PLAN): numer nadaje dostawca, nie ma serii, KSeF wychodzącego ani sum wg stawek, są za to
   koszt, odliczenie i anulowanie. Wspólne zostają rejestr typów dokumentów (`ITypDokumentuZakupu`), migawka strony i kurs waluty. Plugin może dodać typ.
2. **Kategoria pozycji** wyznacza kolumnę księgi, domyślny procent odliczenia VAT i procent będący kosztem. Kategorie wbudowane to dane reguł (`zakup.kategorie_kosztow`) z podstawą prawną; firma
   nadpisuje je po kodzie, przywraca albo dodaje własne. Na dokumencie zapisywany jest wynik, więc zmiana kategorii nie rusza istniejących dokumentów.
3. **Koszt = (netto + VAT nieodliczony) × % kosztu**, zaokrąglany do grosza na pozycji. Bez statusu czynnego podatnika VAT odliczenie wynosi 0. Status jest sprawdzany ponownie przy zatwierdzeniu.
4. **Data kosztu i kurs**: dzień wystawienia dokumentu; kurs NBP z ostatniego dnia roboczego przed nim. Dokument z polskim VAT wprowadza się w złotych.
5. **Duplikaty** to rejestr kryteriów `IKryteriumDuplikatu`. Twarde (numer KSeF; NIP + numer + rok) blokują zatwierdzenie i mają unikalne indeksy, miękkie (kwota w oknie 7 dni) wymagają potwierdzenia, które
   kasuje każda zmiana szkicu. Porównanie obejmuje wyłącznie bieżącą firmę.
6. **Zatwierdzony dokument jest niezmienny** (domena + trigger). Pomyłkę usuwa anulowanie z powodem: zapis roboczy znika z bufora, a zaksięgowany trzeba najpierw wystornować.
7. **Księgowanie**: nowa reguła `dokument.zakup` w istniejącym silniku (jeden zapis, kwoty wg kolumn). Ponawianie odrzuconych księgowań korzysta z rejestru `IZrodloDokumentowKsiegowania`, więc kolejny
   rodzaj dokumentu nie wymaga zmian w tym handlerze. Dokument bez kosztu (środek trwały, reprezentacja) nie jest księgowany.

## Konsekwencje

- Naruszenie unikalności przy równoległym zapisie jest zwracane jako konflikt (409) w całej aplikacji, nie jako błąd serwera.
- 08a bierze VAT do odliczenia i datę wpływu z dokumentu zakupu; 10a może utworzyć środek trwały z pozycji kategorii `srodek_trwaly`.
