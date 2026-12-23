# ADR-088: Różnice kursowe od zapłat w walucie (11a-2)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 11a, część druga (rozszerza ADR-033; księgowanie wg ADR auto-księgowania KPiR)
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-23)

- Ustawa o PIT, t.j. Dz.U. 2026 poz. 592: art. 14b i 24c — ust. 1 (dodatnie zwiększają przychody, ujemne koszty), ust. 2 i 3 (pkt 1 i 2: należności i koszty), ust. 4 (kurs faktycznie zastosowany, a gdy nie da się go uwzględnić — średni NBP z ostatniego dnia roboczego przed zapłatą), ust. 5 (odchylenie ponad 5%), ust. 6 (kurs dokumentu), ust. 7 (zapłatą jest też potrącenie).
- Rozporządzenie KPiR, Dz.U. 2025 poz. 1299: kolumny pozostałych przychodów i pozostałych wydatków.

## Decyzje

1. **Różnica powstaje z przypisania płatności** do rozrachunku dokumentu w walucie (zdarzenie `platnosc.allocation_changed`). Każda część zapłaty ma osobny zapis z kursami, podstawą i wynikiem.
2. **Podstawą jest tylko przychód albo koszt**, nie kwota brutto: przy fakturze udział netto, przy zakupie — udział kosztu ujętego w księdze. Zaliczka nie jest przychodem, więc nie tworzy różnicy.
3. **Kurs zapłaty**: podany przy płatności kurs banku, inaczej średni NBP. Odchylenie większe niż próg z reguł (`pit.roznice_kursowe`) jest oznaczane, ale niczego nie blokuje.
4. **Księga**: dzień zapłaty, dodatnia w pozostałych przychodach, ujemna w pozostałych wydatkach. Kolumny są w danych (`kpir.reguly_ksiegowania_roznic_kursowych`). Zapis przechodzi zwykłą ścieżkę auto-księgowania: bufor, zamknięte okresy, metoda kasowa, ponowienie odrzuconych.
5. **Cofnięcie zapłaty** usuwa zapis z bufora. Gdy zapis jest już w księdze, powstaje drugi z kwotą przeciwną, w tej samej kolumnie i z tą samą datą. Zapis różnicy jest niezmienny także w bazie.
6. **Uzgadnianie jest idempotentne**: porównuje przypisaną kwotę z ujętą. Brak kursu wstrzymuje tylko naliczenie; można je powtórzyć poleceniem „Przelicz”.
7. **Do rozszerzenia:** nowy rodzaj dokumentu walutowego to nowa klasa `IPodstawaRoznicKursowych`.

## Konsekwencje

- Różnice nie zmieniają ewidencji VAT.
- Ograniczenia i pytania: O-11a-1 i O-11a-10…15 w BACKLOG.
