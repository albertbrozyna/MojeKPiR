# ADR-105: JPK_EWP z ewidencji przychodów i wykaz JPK_ST ryczałtowca (16b)

- **Status:** Zaproponowany
- **Data:** 2026-12-29
- **Etap:** 16b (rozszerza ADR-038, ADR-067 i ADR-096)
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Ryczałtowiec przesyła ewidencję przychodów i wykaz środków trwałych po zakończeniu roku, w terminie zeznania PIT-28 (art. 15 ust. 12 ustawy o ryczałcie). Schemat to JPK_EWP (4); znaczenie pól opisuje broszura MF (V-14 w ZRODLA.md).

## Decyzje

1. **Kolejny generator w rejestrze.** `JpkEwpGenerator` (`IJpkGenerator`, rodzaj `EWP`) korzysta ze wspólnego archiwum, walidacji XSD, zatwierdzania i oznaczania wysłania.
2. **Jeden wiersz na stawkę.** Schemat ma w wierszu jedną kwotę i jedną stawkę, a zapis ewidencji może mieć ich kilka. Taki zapis daje kilka wierszy z tym samym numerem porządkowym, więc numeracja pliku zgadza się z ewidencją. `LiczbaWierszy` liczy wiersze pliku. Broszura nie rozstrzyga tego wprost (O-16b-1).
3. **Kody to dane.** Reguła `ryczalt.jpk` mapuje stopy na wartości schematu, kody krajów identyfikatora (EL → GR) i pierwszy rok obowiązku. Nieznana stopa zatrzymuje plik błędem, bo pominięcie przychodu dałoby plik niepełny.
4. **Plik roczny wymaga zamkniętych miesięcy** — przy generowaniu, zatwierdzaniu i oznaczaniu wysłania. Po wysłaniu nie ma trwałej blokady: otwarcie miesiąca wymaga uprawnienia i uzasadnienia, a potem składa się korektę. Plik na żądanie (cel 0) tylko ostrzega o otwartych miesiącach i szkicach.
5. **Numer KSeF ustalany przy generowaniu.** Zapis ewidencji jest niezmienny, a KSeF często nadaje numer po zaksięgowaniu. Generator bierze numer z wysyłki przyjętej w środowisku produkcyjnym; storno dostaje numer zapisu, który odwraca. Numeru o złej postaci nie ma w pliku i jest ostrzeżenie.
6. **Stan początkowy** nie ma zapisów źródłowych, więc plik go nie zawiera i ostrzega, że trzeba dołączyć przychody z poprzedniej ewidencji (O-16b-2).
7. **JPK_ST ma wariant wykazu.** Gdy w ostatnim dniu okresu firma jest na ryczałcie, plik ma `ZnacznikST` = 1 i węzeł `EWP` bez metody i odpisów. Decyduje osobna reguła `st.jpk_wykaz`, więc zweryfikowany rekord `st.jpk` zostaje bez zmian.
8. **Termin w kalendarzu** w dniu zeznania PIT-28, od pierwszego roku obowiązku: 2026 dla składających JPK_V7M, 2027 dla pozostałych.

## Konsekwencje

- Zmiana formy opodatkowania w ciągu roku daje jeden wariant JPK_ST za cały okres — według stanu na jego koniec (por. O-16a-5).
- Pliku nie sprawdzono na bramce MF; wysyłka to 07d. Ograniczenia: O-16b-1…5 w BACKLOG.
