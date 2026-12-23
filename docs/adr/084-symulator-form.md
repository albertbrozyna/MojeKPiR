# ADR-084: Symulator form opodatkowania (09c)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 09c
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- Ustawa z 20 listopada 1998 r. o zryczałtowanym podatku dochodowym, t.j. Dz.U. 2025 poz. 843, ze zm. Dz.U. 2026 poz. 779, 1098, 1541, 1585 (odczyt 2026-12-23): art. 12 ust. 1 (stawki), art. 11 ust. 1–3 (odliczenia, 50% składki zdrowotnej, podział między stawki), art. 6 ust. 4 i art. 4 ust. 2 (limit 2 000 000 euro). Kopie: `docs/zrodla/ryczalt/`.
- Kurs do limitu: NBP, tabele 190/A/NBP/2025 (4,2586) i 191/A/NBP/2026 (4,3770).
- Skala, podatek liniowy i składki: reguły z etapów 09a i 09b.

## Decyzje

1. **Osobny rejestr form symulacji** `IFormaSymulacjiPit`. Ryczałt nie trafia do `IFormaPodatkuPit`, bo zaliczki zaczęłyby go liczyć jak podatek od dochodu. Skala i podatek liniowy używają tego samego rachunku co rozliczenie roczne (`KwotyPit`).
2. **Dane roczne.** Puste kwoty pochodzą z pełnych miesięcy księgi, proporcjonalnie do końca roku. Wpisana kwota ma pierwszeństwo. Bez zapisów w księdze trzeba ją podać.
3. **Składki** liczą się wg ustawień firmy (z zatwierdzonymi miesiącami) albo wg jednego wariantu wybranego na cały rok. Symulacja zakłada, że są zapłacone w tym roku.
4. **Stawki ryczałtu** wybiera użytkownik: jedną albo dwie z podziałem przychodu. Program nie zgaduje stawki z PKD.
5. **Brak kwot na nowy rok** nie blokuje symulacji: przyjmuje się kwoty z poprzedniego roku i pokazuje ostrzeżenie.
6. **Scenariusz zapisuje założenia, nie wynik.** Po otwarciu wynik liczy się od nowa.
7. **Uprawnienia:** porównanie i lista wymagają `pit.odczyt` (nic nie zapisują), zapis i usuwanie scenariuszy — `pit.symulacja`.
8. **Typ pola `integer` w metadanych.** Formularze wysyłały pola `decimal` jako liczby JSON, a API przyjmuje wartości dziesiętne tylko jako tekst. Teraz `decimal` idzie jako tekst, a pola całkowite (rok, miesiąc, dni) mają typ `integer` i idą jako liczba. Zgodność typu pola z typem właściwości pilnuje test.

## Konsekwencje

- Wynik zawsze zawiera listę założeń, ostrzeżenia i zastrzeżenie, że to szacunek.
- Etap 16a użyje tych samych reguł `pit.ryczalt`.
