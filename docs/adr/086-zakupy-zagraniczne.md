# ADR-086: Zakupy z zagranicy z podatkiem rozliczanym przez nabywcę (05b-5)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 05b-5
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-23)

- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 17 ust. 1 pkt 3–5, art. 19a, art. 20 ust. 5, art. 21 ust. 1, art. 29a ust. 15a i 17, art. 30a ust. 1 i 1a, art. 31a ust. 1–2, art. 86 ust. 2 pkt 4, ust. 10, 10b, 10e i 19c.
- Ustawa o PIT, t.j. Dz.U. 2026 poz. 592: art. 23 ust. 1 pkt 43 (podatek, którego nie wolno odliczyć, jest kosztem).
- Broszura MF JPK_VAT (3): pola K_23, K_24, K_27–K_32.

## Decyzje

1. **Rodzaj zakupu jest daną.** Reguła `vat.zakupy_zagraniczne`: `wnt`, `import-uslug-ue`, `import-uslug`, `dostawa-nabywca`. Wskazuje się go w nagłówku faktury zakupu; korekta dziedziczy go z dokumentu pierwotnego.
2. **Podatek liczy program.** Pozycja ma stawkę obowiązującą w Polsce, a kwota VAT z dokumentu zostaje zerowa. Suma do zapłaty dostawcy się nie zmienia.
3. **Dwa kursy.** Podstawa opodatkowania ma kurs sprzed dnia wystawienia faktury albo powstania obowiązku (wcześniejszy z nich), koszt — kurs sprzed wystawienia. Kurs podany ręcznie dotyczy obu.
4. **Dwa zapisy ewidencji** z jednego dokumentu: podatek należny i naliczony, oba w okresie obowiązku. Data otrzymania faktury nie przesuwa odliczenia. Bez prawa do odliczenia powstaje tylko zapis podatku należnego.
5. **Metoda kasowa** wstrzymuje tylko odliczenie, do dnia zapłaty (dosłowne brzmienie art. 86 ust. 10e).
6. **Korekty** idą według przyczyny: błąd od początku — okres zapisu pierwotnego, zdarzenie późniejsze — okres korekty. Podatek naliczony idzie za podstawą.
7. **Koszt** = netto powiększone o podatek nieodliczony, razy część kosztowa — ten sam wzór co przy zakupie krajowym.
8. **Podatnik zwolniony**: podatek zwiększa koszt, ewidencja nie powstaje, program ostrzega o deklaracji VAT-8 lub VAT-9M.

## Konsekwencje

- Klucz unikalności zapisu VAT obejmuje rejestr (dokument może mieć zapis w obu).
- Import towarów (dokument celny, art. 33a) i deklaracje VAT-8/VAT-9M są poza zakresem (O-05b5-1, O-05b5-2).
