# ADR-092: Parowanie wyciągów z rozrachunkami, ZUS i podatkami (11b-2)

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 11b, część druga (rozszerza ADR-056 i ADR-033; zamyka O-11b-1, O-11a-4)
- **Decydujący:** sesja (do akceptacji właściciela)

## Decyzje

1. **Dwa rejestry.** `IMatchingRule` ocenia, czy przelew pasuje do rozrachunku (kwota, numer dokumentu, numer KSeF, znany rachunek, NIP, nazwa, termin). `ICelDopasowania` mówi, co z przelewu powstaje i jak to cofnąć: rozrachunki, płatność już wpisana, ZUS, PIT, VAT. Nowa reguła albo cel to jedna klasa; jej waga lub wzorzec sam pojawia się w ustawieniach.
2. **Pewność = 1 − ∏(1 − waga · siła).** Niezależne powody się wzmacniają, a żaden zestaw nie przekracza 1. Każda propozycja pokazuje powody. Próg „pewna” to domyślnie 0,9, najniższa pokazywana 0,3.
3. **Numer dokumentu musi wystąpić w tytule w całości.** `FV/1/2026` nie pasuje do `FV/11/2026`, a sam numer bez separatora (`12`) się nie liczy.
4. **Domyślnie decyduje człowiek.** Auto-akceptacja po imporcie jest wyłączona; włączyć ją może tylko osoba z uprawnieniami do wszystkich celów automatycznych. Automat i „Dopasuj wszystkie pewne” biorą tylko propozycję jednoznaczną, pewną i rozliczającą dokładnie kwotę przelewu. Pomija przelewy z przyszłą datą.
5. **Przyjęcie wskazuje klucz propozycji.** Serwer liczy propozycje ponownie; gdy coś się zmieniło, zwraca 409 zamiast dopasować co innego, niż widział użytkownik.
6. **Dopasowanie jest niezmienne** (także w bazie): jedno na transakcję i jeden zapis na dopasowanie. Zmiana to cofnięcie i nowe dopasowanie; ślad zostaje w audycie. Zapisy blokują wiersz transakcji, więc z równoległych prób udaje się jedna, a reszta dostaje „już dopasowana”. Cofnięcie anuluje płatność lub wpłatę, którą dopasowanie utworzyło, a wpisanej wcześniej nie rusza. Anulowanie płatności w rozrachunkach zwalnia transakcję przez zdarzenie.
7. **Uprawnienia się sumują.** `wyciagi.dopasuj` i uprawnienie celu (np. rejestracja płatności, wpłaty ZUS, PIT). Cofania i zmiany ustawień nie wykona klucz API.
8. **ZUS i podatki rozpoznaje początek rachunku** (ustawienie firmy) i tytuł przelewu podatkowego (`/OKR/`, `/SFP/`). Gdy tytuł nie podaje okresu, proponowany jest poprzedni miesiąc. Wpłata VAT tylko opisuje przelew, bo program nie prowadzi ewidencji wpłat VAT.
9. **Import z dopasowaniami** nie daje się wycofać, a rachunek z wyciągami usunąć.

## Konsekwencje

- Trasy to `/wyciagi/transakcje/{id}/…` i `/wyciagi/parowanie/…` zamiast `/transakcje-bankowe/…` z PLAN — razem z istniejącą listą transakcji.
- W kopii zapasowej są dopasowania i ustawienia.
- Ograniczenia i pytania: O-11b2-1…8 w BACKLOG.
