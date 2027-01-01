# ADR-117: Zakup od dostawcy na metodzie kasowej (etap 08e)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 08e
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Prawo do odliczenia powstaje w okresie, w którym u sprzedawcy powstał obowiązek podatkowy (art. 86 ust. 10 ustawy o VAT, t.j. Dz.U. 2026 poz. 1263), i nie wcześniej niż po otrzymaniu faktury (ust. 10b pkt 1). U małego podatnika na metodzie kasowej obowiązek wobec czynnego podatnika VAT powstaje z dniem otrzymania zapłaty (art. 21 ust. 1 pkt 1). Nabywca odlicza więc VAT dopiero w okresie zapłaty, także gdy sam rozlicza się na zasadach ogólnych. Program odliczał taki VAT od razu po otrzymaniu faktury.

Art. 86 ust. 10e, wskazany wcześniej w BACKLOG O-08a-2, dotyczy czegoś innego: nabywcy, który sam stosuje metodę kasową.

## Decyzje

1. **Pole `sprzedawcaKasowy` na dokumencie zakupu**, a nie na karcie kontrahenta: decyduje dopisek „metoda kasowa” na konkretnej fakturze. Import z KSeF ustawia je z pola `P_16`. Przy zakupie z zagranicy pole jest ignorowane, bo podatek rozlicza nabywca.
2. **Osobna zasada ujęcia `zakup_od_kasowego`** (`IZasadaUjeciaVat`). Zapis czeka na zapłatę tak samo jak przy własnej metodzie kasowej, więc obsługuje go istniejące powiązanie z rozrachunkami. Korekty zmniejszające mają pierwszeństwo i zachowują swoją zasadę.
3. **Kod `MK` w JPK_V7 nadaje reguła `vat.jpk_zakup_od_kasowego`** w chwili ujęcia dokumentu. Użytkownik może go zmienić w oznaczeniach zapisu.

## Konsekwencje

- Wyrazy „metoda kasowa” są też na fakturach z obowiązkiem z art. 19a ust. 5 pkt 1 (art. 106e ust. 1 pkt 16). Odliczenie także wtedy zależy od zapłaty, ale kod `MK` według broszury dotyczy tylko art. 21, więc przy takiej fakturze trzeba go usunąć w oznaczeniach zapisu.
- Zakupy zatwierdzone wcześniej zostają bez zmian, bo zatwierdzony dokument jest niezmienny. Okres i oznaczenie można poprawić na zapisie VAT.
- Zapłata w częściach z różnych miesięcy wymaga ręcznego ujęcia, jak przy własnej metodzie kasowej.
