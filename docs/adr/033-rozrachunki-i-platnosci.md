# ADR-033: Rozrachunki i płatności (11a-1)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 11a, część pierwsza (różnice kursowe, odsetki, wezwania i limit gotówki — kolejne części; parowanie wyciągów — 11b)
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 21 ust. 1 i 6 (metoda kasowa, zapłata częściowa, 180. dzień), art. 86 ust. 10e (odliczenie po zapłacie), art. 106b ust. 1 pkt 4 (faktura zaliczkowa dokumentuje otrzymaną zapłatę). Odczyt 2026-12-23.

## Decyzje

1. **Rozrachunek na dokument.** Wystawiona faktura tworzy należność, zatwierdzony zakup — zobowiązanie (przez outbox, najwyżej raz). Proforma i dowód wewnętrzny nie tworzą nic. Rozrachunek ręczny służy do stanu otwarcia.
2. **Korekta zmienia kwotę** rozrachunku dokumentu pierwotnego i zostaje w jego historii. Anulowany dokument zeruje kwotę.
3. **Jedno saldo ze znakiem.** Dodatnie to kwota do zapłaty, ujemne — nadpłata do zwrotu. Przypisanie płatności zawsze zbliża saldo do zera i nie może go przekroczyć. Status jest wyliczany, nie zapisywany.
4. **Płatność jest niezmienna.** Pomyłkę się anuluje, z powodem; pilnuje tego także baza. Kwotę można rozdzielić na wiele rozrachunków, a resztę zostawić wolną. Waluta płatności i rozrachunku musi być ta sama.
5. **Potrącenie to para płatności** ze wspólnym identyfikatorem, tylko dla tego samego kontrahenta (kartoteka albo NIP). Anulowanie jednej strony znosi obie.
6. **Faktura zaliczkowa** od razu dostaje zapłatę z dniem otrzymania pieniędzy, bo sama ją potwierdza.
7. **Równoległe zmiany** kończą się konfliktem: rozrachunek i płatność mają własne sumy i wersję wiersza, więc tych samych pieniędzy nie da się przypisać dwa razy.
8. **Metoda kasowa VAT.** Pełna zapłata w jednym miesiącu ustala okres czekającego zapisu ewidencji. Gdy zapłaty wypadły w różnych miesiącach, rozrachunek miał korektę albo sprzedaż zapłacono po 180 dniach, okres wskazuje człowiek. Cofnięcie płatności cofa też okres, o ile nie został rozliczony.
9. **Do rozszerzenia:** formy płatności to rejestr (`FormaPlatnosci`, także z pluginu), granice przedziałów w raporcie wiekowania podaje użytkownik, listy i formularze mają układy.

## Konsekwencje

- Inne moduły reagują na `rozrachunek.settled` i `rozrachunek.reopened`, nie znając płatności. Zastępują one planowane `DokumentZaplacony`.
- Zapłata nie zmienia jeszcze księgi KPiR ani ewidencji faktur kasowych PIT.
- Otwarte: O-11a-1…8 w BACKLOG.
