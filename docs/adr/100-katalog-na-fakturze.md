# ADR-100: Pozycje katalogu na fakturze

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 05e
- **Decydujący:** sesja (do akceptacji właściciela)

## Decyzja

1. **Migawka i powiązanie.** Pozycja faktury przechowuje własne dane (nazwa, jednostka, cena, stawki, PKWiU, CN) oraz opcjonalne `PozycjaKataloguId`. Zmiana katalogu nie rusza faktury. Dane są w istniejącej kolumnie jsonb `faktury.pozycje`, więc migracja nie jest potrzebna, a stare pozycje czyta się z pustym powiązaniem.
2. **Kontrola źródła.** Nowe powiązanie wymaga aktywnej pozycji tej samej firmy (filtr tenanta i RLS). Powiązanie już obecne na szkicu albo w stanie przed korektą zostaje po archiwizacji. W jsonb nie ma klucza obcego — pozycji katalogu się nie usuwa, tylko archiwizuje. Kopia zapasowa przepisuje identyfikatory na nowe.
3. **To nie treść faktury.** Sama zmiana powiązania nie uzasadnia korekty i nie tworzy wiersza korekty w pliku KSeF.
4. **Cena.** Katalog ma cenę netto. Przy liczeniu od brutto serwer podaje `netto × (100 + stawka) / 100`, zaokrąglone do grosza albo do dokładności ceny źródłowej (do 4 miejsc). Stawki bez procentu nie zmieniają ceny. Inna waluta albo brak stawki przy cenie brutto = brak ceny z powodem, bez zgadywania. Sumy faktury liczy nadal wyłącznie `Faktura.Przelicz`.
5. **Uprawnienia.** Wybór wymaga `katalog.odczyt`, zapis pozycji w katalogu dodatkowo `katalog.edycja`; metadane faktury mówią ekranowi, co pokazać. Bez tych praw fakturę wypełnia się ręcznie, a istniejące powiązania zostają.
6. **Najczęściej używane** to liczba użyć na fakturach (bez korekt) z ostatnich 12 miesięcy, liczona zapytaniem na bieżąco. Okres to stała wygody, nie reguła podatkowa.

## Konsekwencje

- CN jest na fakturze i opcjonalnie na wydruku, ale nie w pliku FA(3) (O-05e-1).
- Zmiana metody liczenia po wstawieniu pozycji nie przelicza wpisanych cen — tak samo jak przy cenach ręcznych.
