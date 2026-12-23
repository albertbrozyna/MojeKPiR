# ADR-032: Ewidencje i rozliczenia VAT (08a)

- **Status:** Przyjęty
- **Data:** 2026-12-23
- **Etap:** 08a
- **Decydujący:** sesja (domyślne rozstrzygnięcia; pytania w BACKLOG P-32…P-34)

## Źródła

Ustawa o VAT (t.j. Dz.U. 2026 poz. 1263, tekst w `docs/zrodla/vat`): art. 19a ust. 1 i 5–8, art. 21, art. 29a ust. 13–17, art. 86 ust. 10, 10b, 10e, 11, 13 i 19a, art. 87, art. 99 ust. 1–3, art. 103,
art. 109 ust. 3, art. 113 ust. 1, 2, 5, 9 i 10. Ordynacja podatkowa: art. 12 § 5, art. 63 § 1. Odczyt 2026-12-23. Terminy, zaokrąglenia i okno odliczenia są w danych (`vat.zasady_rozliczenia`, od 2026-01-01).

## Decyzje

1. **`ZapisVat` — jeden na dokument i rejestr**, z migawką kontrahenta i kwotami wg stawek. Powstaje z wystawionej faktury albo zatwierdzonego zakupu (konsument zdarzeń, idempotentnie), tylko gdy firma jest
   w tym dniu czynnym podatnikiem. Dokumenty sprzed ustawienia statusu dopisuje komenda „uzupełnij”.
2. **Okres ujęcia wyznacza rejestr zasad `IZasadaUjeciaVat`** (kolejność, pierwsza pasująca): korekta zmniejszająca, korekta zwiększająca, metoda kasowa, sprzedaż, zakup. Nowa zasada to nowy plik, także w pluginie.
3. **Zapis oczekujący** nie wchodzi do rozliczenia, dopóki użytkownik nie poda daty zdarzenia: zapłaty przy metodzie kasowej, spełnienia warunków przy korekcie zmniejszającej (art. 29a ust. 13).
   Program nie zgaduje tych dat.
4. **Zakup** ujmowany jest najwcześniej w okresie otrzymania faktury i można go przesunąć w oknie art. 86 ust. 11. Gdy okres jest już zatwierdzony, zapis trafia do pierwszego niezatwierdzonego okresu w oknie.
   Sprzedaż zawsze wraca do właściwego okresu, a ten dostaje stan „wymaga korekty”.
5. **Rozliczenie robocze nie jest zapisywane** — liczy się na bieżąco z ewidencji. Zatwierdzenie dopisuje niezmienną wersję `RozliczenieVat` i zamraża zapisy. Korekta to kolejna wersja z uzasadnieniem;
   odblokowania nie ma.
6. **Ciągłość**: kwota z przeniesienia pochodzi z ostatniej wersji poprzedniego okresu; ręcznie podaje się ją tylko przy pierwszym rozliczeniu. Luka między okresami blokuje zatwierdzenie.
7. **Zaokrąglenie** do pełnych złotych: podstawa i podatek należny na stawce, naliczony łącznie. Termin 25. dnia przesuwa się z dnia wolnego.
8. **Anulowany zakup**: zapis nierozliczony jest usuwany, rozliczony dostaje storno w tym samym miesiącu.
9. **Baza chroni rozliczone dane** triggerem (wersje rozliczeń i rozliczone zapisy bez UPDATE/DELETE, treść zapisu niezmienna); wyjątkiem jest usunięcie całej firmy.
10. **Ustawień VAT** (status, okres, metoda kasowa) nie da się zmienić wstecz w rozliczonym okresie.
11. **Limit zwolnienia** (art. 113) liczony jest z faktur na żądanie, proporcjonalnie do dni w roku rozpoczęcia działalności; progi 80 i 90 % są w konfiguracji.

## Odstępstwa od PLAN

Oznaczenia JPK (GTU, procedury) przechodzą do 08b, gdzie będą sprawdzone ze schematem. Stawki zapisu są w JSONB zamiast osobnej tabeli, a monitor limitu nie ma tabeli. Ewidencje sprzedaży i zakupów to jeden
endpoint z filtrem, a zwrot i korekta są częścią zatwierdzenia. Zamiast If-Match jest `liczbaZapisow` (409, gdy ewidencja się zmieniła).

## Konsekwencje

- Zalety: ewidencja i rozliczenie nie mogą się rozjechać; każda zatwierdzona wersja jest odtwarzalna.
- Wady: metoda kasowa wymaga ręcznego podania daty do czasu modułu rozrachunków (11a), a zapłat częściowych nie ma.
