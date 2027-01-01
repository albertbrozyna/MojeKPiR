# ADR-111: Niezamortyzowana wartość przy zbyciu środka trwałego (etap 10a-2)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 10a-2
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Po sprzedaży albo likwidacji środka zostaje wartość, której nie objęły odpisy. Program kończył odpisy, ale nie ujmował jej w kosztach, więc dochód był zawyżony.

## Decyzje

1. **Osobna operacja po zbyciu.** `POST /api/v1/srodki-trwale/{id}/koszt-zbycia` działa dopiero, gdy naliczono wszystkie odpisy do miesiąca zbycia. Zapis powstaje w buforze z datą zbycia, w kolumnie kosztów amortyzacji. Drugie wywołanie nie tworzy drugiego zapisu; po usunięciu zapisu z bufora można go utworzyć ponownie.
2. **Sprzedaż** (art. 24 ust. 2 ustawy o PIT, t.j. Dz.U. 2026 poz. 592): koszt = wartość początkowa − suma odpisów.
3. **Sprzedaż samochodu osobowego** (art. 24 ust. 2a): koszt = wartość początkowa, ale nie więcej niż limit z art. 23 ust. 1 pkt 4, − odpisy zaliczone do kosztów. Limit podaje rejestr `IOgraniczenieAmortyzacji`. Samochód bez karty pojazdu i droższy niż najniższy limit zatrzymuje operację, bo nie wiadomo, który limit obowiązuje.
4. **Likwidacja, niedobór, kradzież** (art. 23 ust. 1 pkt 5, 6 i 48): strata jest kosztem w części niepokrytej odpisami, ale nie po zmianie rodzaju działalności ani dla samochodu bez dobrowolnego ubezpieczenia. Program tego nie wie, więc wymaga potwierdzenia.
5. **Czego nie liczymy:** straty w samochodzie droższym niż limit, darowizny i wkładu niepieniężnego. Operacja podaje powód, a zapis można dodać ręcznie.

## Konsekwencje

- Migracja `KosztZbyciaSrodka`: kolumny `koszt_zbycia` i `wpis_kpir_zbycia_id`.
- `ZapisKosztowSrodkow` jest wspólny dla odpisów i kosztu zbycia.
