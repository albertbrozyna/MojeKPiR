# ADR-038: Ryczałt od przychodów ewidencjonowanych (16a)

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 16a (część V-14 bez JPK_EWP; uzupełnia ADR-022, ADR-074, ADR-081 i ADR-082)
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-24, `docs/zrodla/ryczalt`)

- Ustawa o zryczałtowanym podatku dochodowym, t.j. Dz.U. 2025 poz. 843, zmiana Dz.U. 2026 poz. 1585: art. 6 ust. 1c i 4, art. 11, art. 12, art. 21.
- Rozporządzenie o ewidencji przychodów, Dz.U. 2025 poz. 1294, załącznik nr 1 (wzór ewidencji).
- Ordynacja podatkowa: art. 63 § 1 (zaokrąglenia).

## Decyzje

1. **Osobny moduł `Ryczalt`.** Rdzeń go nie zna: dokumenty trafiają do niego przez `ICelKsiegowania` (dokąd księgować w danym dniu), a przychody do składki zdrowotnej przez `PrzychodyEwidencji`. Formę „Ryczałt” można wybrać w danych firmy; wyłącza ją `Firmy:RyczaltDostepny=false`.
2. **Kolumny wzoru, terminy, limity i stawki są w regułach** z datą obowiązywania i źródłem. Nowa stawka albo wzór to nowy rekord.
3. **Stawkę wybiera użytkownik**: na pozycji faktury, a gdy jej brak — obowiązuje domyślna stawka firmy od dnia. Bez obu dokument zostaje odrzucony w rejestrze auto-księgowania, a nie zapisany według zgadniętej stawki.
4. **Zatwierdzona faktura tworzy szkic w ewidencji**, a nie w KPiR. Korekta zapisuje różnicę, różnica kursowa od należności zmienia przychód w stawkach faktury (art. 6 ust. 1c). Zakupy są pomijane, bo koszty nie zmniejszają przychodu.
5. **Kwoty zapisu mają kod stawki, kolumny — stopę procentową.** Stawka z progiem (8,5%, a od nadwyżki 12,5%) dzieli się na kolumny przy księgowaniu, według przychodów od początku roku.
6. **Zaksięgowany zapis jest niezmienny** (także w bazie); poprawia go storno z uzasadnieniem. Zamknięty miesiąc nie przyjmuje zapisów, a jego otwarcie wymaga uzasadnienia.
7. **Ryczałt liczy się narastająco od początku roku** z zaksięgowanych przychodów. Kolejno odejmuje się straty, zapłacone składki społeczne, inne odliczenia i 50% zapłaconej składki zdrowotnej. Odliczenia dzielą się między stawki w stosunku przychodów. Podstawa i podatek są w pełnych złotych.
8. **Zatwierdzenie zapisuje wersję.** Późniejsza zmiana danych daje status „Wymaga korekty”, a korekta to następna wersja z uzasadnieniem.
9. **Okres wpłat (miesiąc albo kwartał) ustala się na początek roku.** Przekroczenie limitów z poprzedniego roku daje ostrzeżenie, nie blokadę.
10. **Zapłacone składki społeczne zawsze zmniejszają przychód ryczałtowca**, bez względu na ustawienie „składki w kosztach”. Próg składki zdrowotnej liczy się z ewidencji.
11. **Wpłaty i odliczenia zostają w module PIT.** Doszedł rodzaj `InneOdPrzychodu`; IKZE przy ryczałcie i podatku liniowym odlicza się dopiero w zeznaniu.

## Konsekwencje

- Raporty `ryczalt.ewidencja` i `ryczalt.zeznanie` zastępują wydruk; plik JPK_EWP powstanie w 16b na tych samych danych.
- Przychód ze stanu początkowego jest opodatkowany jedną stawką — domyślną z początku roku.
- Ograniczenia i pytania: O-16a-1…14 w BACKLOG.
