# ADR-083: Terminy VAT, ZUS i PIT w kalendarzu oraz dni ustawowo wolne (12b-2)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 12b
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- Ustawa z 18 stycznia 1951 r. o dniach wolnych od pracy, t.j. Dz.U. 2025 poz. 296, art. 1 (24 grudnia od 2025-02-01, Dz.U. 2024 poz. 1965). Późniejszych zmian w ELI brak (odczyt 2026-12-23). Kopia: `docs/zrodla/kalendarz/`.
- Ordynacja podatkowa art. 12 § 5: termin w sobotę lub dzień ustawowo wolny przechodzi na następny dzień po dniu wolnym.
- Terminy: ustawa o VAT art. 99 ust. 1–3, art. 103, art. 109 ust. 3b–3c; ustawa o PIT art. 44 ust. 6, art. 45; ZUS — art. 47 ustawy systemowej i art. 81 ustawy zdrowotnej (dane w regułach z etapów 08a, 09a, 09b).

## Decyzje

1. **Święta to reguła** `kalendarz.dni_wolne`: stałe daty i liczby dni od Wielkanocy. Wielkanoc liczy algorytm w domenie. Źródło `ustawowe` (`IDniWolneZrodlo`) czyta dane z pliku reguł w bibliotece, bo sprawdzanie dnia jest synchroniczne; seeder pilnuje, że baza ma te same dane. Święta działają od razu we wszystkich wyliczanych terminach.
2. **Terminy firmy mają osobny rejestr** `IZrodloTerminowFirmy`, rejestrowany przez moduł. `IDeadlineSource` zostaje dla terminów niezależnych od danych firmy. Wyłączony moduł nie dodaje terminów. Puste źródło `podatkowe` usunięte.
3. **JPK_V7 co miesiąc, wpłata VAT co okres.** Przy rozliczeniu kwartalnym plik wysyła się za każdy miesiąc, a podatek płaci raz.
4. **Kwota to prognoza tego, co zostało do zapłaty.** Pokazuje się tylko dla okresów, które się zaczęły, i tylko użytkownikowi z uprawnieniem odczytu modułu. Nie trafia do powiadomień ani do pliku `.ics`.
5. **Wykonanie** (`kalendarz_wykonane`) dotyczy jednego wystąpienia, także terminu cyklicznego. Termin jest też wykonany sam z siebie, gdy zatwierdzona kwota jest zapłacona albo plik JPK oznaczono jako wysłany. Wykonany termin nie przypomina o sobie.
6. **Eksport `.ics`** obejmuje niewykonane terminy przedziału jako zdarzenia całodniowe. To jednorazowy plik, nie subskrypcja.

## Konsekwencje

- Przypomnienia o terminach firmy patrzą tylko tyle dni naprzód, ile wynosi największy próg (domyślnie 7), bo wyliczenie kwot jest droższe niż odczyt terminów własnych.
- Zapłaty VAT program jeszcze nie zna (etap 11a), więc wpłatę VAT oznacza się ręcznie.
- Terminy VAT-UE dojdą z resztą etapu 05b.
