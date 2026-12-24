# ADR-097: Pobieranie faktur zakupu z KSeF 2.0 (06c-1)

- **Status:** Zaproponowany (zastępuje część KSeF z zaplanowanego ADR-029: pobieranie)
- **Data:** 2026-12-24
- **Etap:** 06c-1
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

Dokumentacja i OpenAPI KSeF 2.0 z repozytorium CIRFMF/ksef-docs, commit `ac7de0f`: `przyrostowe-pobieranie-faktur.md`, `hwm.md`, limity API, `POST /invoices/query/metadata`,
`GET /invoices/ksef/{numer}`. Odczyt 2026-12-24, V-06. Klient był sprawdzany **wyłącznie na symulatorze w programie**. Żadne żądanie nie trafiło do środowisk KSeF.

## Decyzje

1. **Osobny wyłącznik, wspólna zapora.** `Ksef:PobieranieWlaczone=false` domyślnie i niezależnie od wysyłki. Brama sprawdza każde żądanie: `sessions/*` wymaga wysyłki, `invoices/*` pobierania,
   logowanie i klucze któregokolwiek z nich, a środowisko zawsze musi być dopuszczone. Nieznana ścieżka jest zabroniona.
2. **Automat włącza firma** (domyślnie wyłączony, co 15 minut do doby). „Pobierz nowe faktury” działa bez automatu, ale tylko zleca przebieg: żądania wysyła zadanie w tle.
3. **Punkt pobierania** to data trwałego zapisu w KSeF (`PermanentStorage`), osobno dla firmy i środowiska. Faktury strony i nowy punkt zapisuje jedna transakcja. Po przerwaniu program zaczyna od daty
   ostatniej zapisanej faktury i odsiewa powtórzenia po numerze KSeF (unikalny indeks). Po odczytaniu okna punkt przechodzi na znacznik HWM, więc nie ma luk ani dubli.
4. **Punkt cofa tylko człowiek**, wybierając wcześniejszy dzień początkowy, albo zmiana NIP połączenia. Odpowiedź „od daty późniejszej niż HWM” (21183) oznacza brak nowych faktur, a nie błąd.
5. **Okna i limity:** zapytanie obejmuje najwyżej 90 dni (API: 100), strona 250 pozycji, 5 stron i 15 plików na przebieg, ciąg dalszy po 15 minutach. Po 429 program czeka tyle, ile podał KSeF,
   także gdy użytkownik zleci pobranie ręcznie. Listę uciętą przez KSeF kontynuuje od daty ostatniej faktury.
6. **Nieczytelna pozycja zatrzymuje stronę** z widocznym błędem. Pominięcie jej byłoby luką, o której nikt by nie wiedział.
7. **Plik XML jest niezmienny** (trigger i kontrola skrótu w bazie). Trafia do archiwum tylko, gdy zgadza się skrót SHA-256 z listy, a w fakturze FA także numer i NIP sprzedawcy.
   Numer KSeF ze złą sumą albo cudzym NIP jest pokazany jako problem i pliku nie pobieramy.
8. **Import tworzy szkic zakupu** odczytem z 06a i zwykłą komendą zapisu, więc obowiązują te same reguły i uprawnienia (`zakupy.edycja`). Data wpływu to dzień nadania numeru KSeF.
   Numer KSeF trafia na dokument tylko z produkcji, bo z dokumentu biorą go VAT i JPK.
9. **Bez drugiego dokumentu:** gdy jest już dokument z tym numerem KSeF albo z tym samym NIP, numerem i rokiem, faktura zostaje z nim powiązana. Dokumentu nie zmieniamy, a różnicę kwoty pokazujemy.
   Usunięcie albo anulowanie dokumentu zwalnia fakturę do ponownego importu.
10. **Kontrahent** jest dopasowany po NIP. Brakującego program zakłada z nazwy i NIP, jeśli użytkownik ma `kontrahenci.edycja`; adres z faktury (dwie linie tekstu) zostaje na dokumencie.
11. **Uprawnienie `ksef.import`** obejmuje ustawienia, zlecenie, import i pominięcie; odczyt to `ksef.odczyt`. Zlecenia żądań do KSeF nie przyjmują klucza API i nie są narzędziami MCP.
    Import, pominięcie i przywrócenie działają na danych lokalnych, więc są dostępne także tam.
12. **Kopia zapasowa** zawiera faktury i pliki. Stanu pobierania nie, bo połączenie też nie jest w kopii.

## Konsekwencje

Tryby offline i KOD II to 06c-2, uzgodnienia 06c-3. Bardzo duże wolumeny wymagają paczek (`/invoices/exports`). Braki: BACKLOG O-06c-1-*.
