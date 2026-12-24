# ADR-091: Pojazdy — wydatki, limity i ewidencja przebiegu (10b)

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 10b (zamyka V-10 i P-01; uzupełnia ADR-032, ADR-072 i ADR-078)
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-23)

- Ustawa o PIT, t.j. Dz.U. 2026 poz. 592: art. 5a pkt 19a, art. 23 ust. 1 pkt 4, 46, 46a, 47, 47a, ust. 5b–5g; poprzednie brzmienie limitów: Dz.U. 2025 poz. 163, Dz.U. 2018 poz. 2159, Dz.U. 2021 poz. 2269 (art. 30); zmiany: Dz.U. 2026 poz. 1585.
- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 2 pkt 34, art. 86a. Ordynacja podatkowa: art. 12 § 5.

## Decyzje

1. **Moduł działa tylko przez rejestry.** Pozycję zakupu można przypisać do obiektu kosztu (`IObiektKosztu`), a odpis ogranicza `IOgraniczenieAmortyzacji`. Zakupy, VAT, KPiR i środki trwałe nie znają pojazdów; taki sam obiekt może dodać plugin.
2. **Rodzaje, tytuły, wydatki, podstawy, limity i procenty są w regułach** `pojazdy.*` z datą obowiązywania i podstawą prawną każdej pozycji.
3. **Wydatek rozlicza się z dnia wydatku**: VAT 50% albo 100%, koszt eksploatacji 75% albo 100%, a składka i opłata z umowy w proporcji limitu do wartości samochodu. Nieodliczony VAT powiększa koszt. Brak wartości potrzebnej do proporcji jest błędem, nie cichym 100%.
4. **Bez wskazanej podstawy pojazd jest używany w sposób mieszany.** Pełne odliczenie wymaga podstawy z reguł, a przy ewidencji przebiegu także VAT-26. Po terminie bez informacji program wraca do 50% i ostrzega; informacja spóźniona działa od pierwszego dnia miesiąca złożenia. Termin trafia do kalendarza. Program nie wysyła VAT-26.
5. **Limit amortyzacji zależy od dnia wprowadzenia samochodu do ewidencji**: odpis liczy się w całości, a do księgi trafia część będąca kosztem. Obie kwoty są zapisane przy odpisie.
6. **Kilometrówki ze stawką za kilometr nie ma.** Od 2019 r. koszt własnego samochodu poza majątkiem firmy to 20% wydatków (art. 23 ust. 1 pkt 46). Ewidencja przebiegu służy tylko pełnemu odliczeniu VAT.
7. **Ewidencję zamyka się miesiącami**, ze stanem licznika zgodnym z wpisami. Wpisów zamkniętego miesiąca nie zmieni ani program, ani bezpośredni zapis w bazie; ostatni miesiąc można otworzyć z podaniem powodu.
8. **Leasing to rodzaje wydatków** (część kapitałowa i odsetkowa raty), bez osobnej umowy z harmonogramem: podział jest na fakturze.
9. **Powiązanie ze środkiem trwałym** widzi i zmienia tylko osoba z uprawnieniem `srodki-trwale.odczyt`.

## Konsekwencje

- Zmiana przepisów to nowy rekord reguły. Wydatków sprzed 2026-01-01 program nie rozlicza.
- Ograniczenia i pytania: O-10b-1…8 w BACKLOG.
