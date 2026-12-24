# ADR-098: Paczki przelewów z weryfikacją przed płatnością (11c)

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 11c (korzysta z ADR-033, ADR-092 i ADR-095)
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Użytkownik chce zapłacić kilka zobowiązań naraz. Największe ryzyka to podmieniony rachunek odbiorcy, zapłata dwa razy oraz skutki podatkowe zapłaty na rachunek spoza wykazu albo bez mechanizmu podzielonej płatności. Źródła: V-13, V-19 i V-27 w ZRODLA.md.

## Decyzje

1. **Program tylko tworzy plik.** Nie łączy się z bankiem. Plik wgrywa i zatwierdza człowiek.
2. **Stany:** Robocza → Zweryfikowana → Wygenerowana → Zrealizowana, a z każdego poza ostatnim — Anulowana. Zmiana paczki zastępuje pozycje nowymi, więc kasuje wyniki i akceptacje. Sprawdzenie jest ważne tylko w dniu, w którym je wykonano.
3. **Sprawdzenie dwa razy.** Przy tworzeniu pliku program blokuje rozrachunki i sprawdza wszystko od nowa. Nowy błąd zatrzymuje plik (`przelewy.weryfikacja_zmieniona`).
4. **Rejestry:** rodzaje przelewów (zobowiązanie, podatek, ZUS), reguły sprawdzania i formaty pliku. Nowy element to nowa klasa.
5. **Poziomy wyniku:** ostrzeżenie; błąd, który właściciel może zaakceptować z uzasadnieniem; blokada bez wyjątku (kwota ponad saldo, usunięty rachunek, dane niezgodne z formatem). Wagi części wyników firma zmienia w ustawieniach. Akceptacja dotyczy kodów, które właściciel widział — nowy kod wymaga nowej decyzji.
6. **Wykaz VAT:** sprawdzany jest konkretny rachunek w dniu sprawdzenia. Brak odpowiedzi nie znaczy „w porządku”: powyżej limitu płatności gotówkowych (reguła `platnosci.limit_gotowki`) to błąd, poniżej ostrzeżenie. Domyślnie wykaz działa offline, więc takie wyniki będą częste, dopóki właściciel nie włączy usługi.
7. **Nowy rachunek kontrahenta** (domyślnie młodszy niż 30 dni) daje ostrzeżenie i wymaga ponownego potwierdzenia tożsamości przy tworzeniu pliku. Zmiana numeru to zawsze nowy rachunek w kartotece, a paczka trzyma własną kopię numeru.
8. **Podział uprawnień:** `przelewy.przygotuj` osobno od `przelewy.generuj`, `przelewy.akceptuj-ryzyko` i `przelewy.ustawienia` (trzy ostatnie domyślnie tylko właściciel). Klucze API i agent mogą jedynie przygotować paczkę.
9. **Plik jest niezmienny:** zaszyfrowany, ze skrótem SHA-256 sprawdzanym przy pobraniu i triggerem w bazie. Każde pobranie trafia do audytu.
10. **Jedno rozliczenie.** Oznaczenie paczki jako zrealizowanej zapisuje płatność ze źródłem „Paczka” albo dołącza się do płatności, którą utworzył wcześniej wyciąg. W odwrotnej kolejności parowanie wskazuje istniejącą płatność i nie proponuje rozrachunku drugi raz. Firma może wyłączyć zapisywanie płatności i rozliczać tylko wyciągiem.
11. **Cztery odmiany Elixir-O**, bo banki różnią się kodowaniem, oznaczeniem MPP i przelewem podatkowym: PKO BP, Millennium, mBank, Alior. Separatory i cudzysłowy z nazw są usuwane, a znaki spoza kodowania blokują albo są zamieniane, więc nazwa kontrahenta nie dopisze pola ani wiersza.
12. **Numer KSeF:** od 2027-01-01 zapłata za fakturę z KSeF między czynnymi podatnikami VAT powinna mieć numer KSeF. Program wpisuje go do tytułu albo komunikatu MPP i ostrzega, gdy go brakuje. Data obowiązku jest w regule.

## Konsekwencje

- Karta zakupu ma nowe pole „mechanizm podzielonej płatności”; faktury pobrane z KSeF wypełniają je same.
- Żadnego pliku nie sprawdzono importem w prawdziwym banku (O-11c-1).
- Ograniczenia: O-11c-1…13 w BACKLOG.
