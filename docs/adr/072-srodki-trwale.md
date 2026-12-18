# ADR-072: Środki trwałe i WNiP — ewidencja, plan amortyzacji i odpisy w KPiR

- **Status:** Zaproponowany (pytania P-20–P-23 w BACKLOG)
- **Data:** 2026-12-17
- **Etap:** 10a
- **Decydujący:** właściciel projektu

## Kontekst

Art. 22a–22o ustawy o PIT (t.j. Dz.U. 2026 poz. 592) wymaga ewidencji środków trwałych i WNiP (art. 22n) z planem odpisów;
stawki — wykaz stawek (załącznik nr 1), klasyfikacja — KŚT 2016 (rozp. RM Dz.U. 2016 poz. 1864, bez zmian wg ELI; kopia w
`docs/zrodla/pit/`). Od 1.01.2027 r. zmiany (Dz.U. 2026 poz. 1585, m.in. art. 22i ust. 9). Odpisy ujmuje się w KPiR w kolumnie
„pozostałe wydatki” (V-01: rozp. Dz.U. 2025 poz. 1299, kol. 15; wcześniej Dz.U. 2019 poz. 2544, kol. 13).

## Decyzja

1. **Metody amortyzacji to dane** (reguła `st.metody_amortyzacji` z datą obowiązywania i źródłem): liniowa, degresywna, indywidualna
   (warianty art. 22j z minimalnym okresem), WNiP (art. 22m), jednorazowe (niskocenne art. 22d, de minimis art. 22k ust. 7, art. 22k
   ust. 14) — z grupami KŚT, progami wartości, wymaganymi oświadczeniami podatnika, miesiącem odpisu. Kod zna tylko 3 algorytmy
   (liniowy, degresywny z przejściem na liniowy, jednorazowy); nowa metoda w ramach algorytmu = nowy rekord danych.
2. **Wykaz stawek** (`st.wykaz_stawek`, 143 pozycje wygenerowane skryptem `scripts/zrodla-st/` z PDF ustawy) i **limity** jednorazowej
   amortyzacji w zł (`st.limity_jednorazowe`, przeliczone kursem NBP z pierwszego dnia roboczego października roku poprzedniego, art. 22k
   ust. 12) są regułami z datą; stawka karty musi odpowiadać pozycji wykazu, której symbol jest prefiksem symbolu KŚT środka.
3. **KŚT jako osadzony plik danych** (`Infrastructure/SrodkiTrwale/Dane/kst-2016.json`, sha256 źródła) za `IKlasyfikacjaKst` i wbudowany
   słownik `kst` (pole typu `slownik`), zamiast globalnej tabeli `kst_klasyfikacja` z PLAN — dane referencyjne nie są per firma, a wersja
   klasyfikacji zmienia się rzadko (nowa wersja = nowy plik).
4. **Agregat `SrodekTrwaly`** (tabela `srodki_trwale`, RLS, pola własne): zmiany wartości i odpisy w jsonb; plan liczony z karty
   (nie przechowywany). Dane karty zmienialne tylko przed pierwszym odpisem/zmianą (`st.po_pierwszym_odpisie`), później wyłącznie
   operacje (ulepszenie, likwidacja, sprzedaż) — append-only.
5. **Naliczenie miesiąca** (`POST /srodki-trwale/odpisy`, idempotentne) tworzy jeden zbiorczy zapis KPiR z ostatnim dniem miesiąca w kolumnie
   z reguły `st.ksiegowanie_amortyzacji`; okres księgi musi być otwarty; odpis kwartalny/roczny w ostatnim miesiącu okresu; zaległe
   okresy blokują późniejsze (`st.zalegly_odpis`). Usunięcie zapisu z bufora zwalnia odpisy do ponownego naliczenia.
6. UI z metadanych: układy `st.lista`, `st.karta`, `st.zwiekszenie`, `st.zbycie`, `st.naliczenie`; akcje z `_actions`; menu; katalogi
   tłumaczeń `srodki-trwale.{pl,en}.json`.

## Konsekwencje

- Reguły mają dane od 2026 r.; środki przyjęte wcześniej wymagają rekordów historycznych (O-10a-1).
- Warunki wymagające wiedzy spoza systemu (status małego podatnika, pomoc de minimis, fabrycznie nowy, używany) są oświadczeniami
  podatnika zapisanymi na karcie, nie wyliczeniem.
