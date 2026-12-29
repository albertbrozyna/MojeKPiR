# ADR-096: JPK_ST z ewidencji środków trwałych (10c)

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 10c (rozszerza ADR-067 i ADR-072)
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Podatnicy prowadzący księgę przesyłają ewidencję środków trwałych i WNiP po zakończeniu roku, w terminie zeznania (art. 24a ust. 1e ustawy o PIT, t.j. Dz.U. 2026 poz. 592). Schemat to JPK_ST (1), wersja 1-2; znaczenie pól opisuje broszura MF (V-04 w ZRODLA.md).

## Decyzje

1. **Nowa rodzina w istniejącym rejestrze.** `JpkStGenerator` (`IJpkGenerator`, rodzaj `ST`) korzysta ze wspólnego archiwum, walidacji XSD, zatwierdzania i oznaczania wysłania (`/kpir/jpk/{id}`). Blokady okresu nie ma, bo ewidencja nie ma okresów do zamknięcia.
2. **Kody schematu to dane.** Reguła `st.jpk` mapuje metody amortyzacji, sposoby nabycia i przyczyny wykreślenia na litery MF. Nowa metoda dopisana w regułach, a nieujęta w mapie, trafia do pliku jako „inna” z ostrzeżeniem.
3. **Stan na koniec okresu.** Plik obejmuje środki wprowadzone do końca okresu i niewykreślone przed jego początkiem. Odpisy, ulepszenia i wykreślenia z późniejszą datą są pomijane, więc plik za zamknięty rok nie zmienia się po późniejszych operacjach.
4. **Karta ma trzy nowe dane:** sposób nabycia, przyczynę wykreślenia i numer KSeF faktury zbycia. Nie wpływają na odpisy, więc można je uzupełnić zawsze, osobną operacją (`dane-ewidencji`) z własnym układem formularza. Dawne karty nie mają tych danych; plik powstaje z literą „I” i ostrzeżeniem z numerami środków.
5. **Braki ostrzegają, nie blokują** — także nienaliczone odpisy. Program nie dopisuje do pliku odpisów, których nie zaksięgowano.
6. **Złożenie i korekta:** cel 1 i 2 tylko za pełny, zakończony rok; drugi raz złożyć nie można, a korekta wymaga wysłanego złożenia. Cel 0 — dowolny okres w obrębie roku.

## Konsekwencje

- Kolumna G_14/G_15 pokazuje pełny odpis, także gdy część odpisu samochodu nie jest kosztem (O-10c-3).
- Wariant dla ryczałtu (`ZnacznikST` = 1, węzeł EWP) powstał w 16b (ADR-105).
- Ograniczenia i pytania: O-10c-1…7 w BACKLOG. Wysyłka do MF: 07d.
