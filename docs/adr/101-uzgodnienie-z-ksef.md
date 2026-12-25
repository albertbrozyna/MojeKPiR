# ADR-101: Uzgodnienie faktur z KSeF z programem (06c-3)

- **Status:** Zaproponowany (uzupełnia ADR-094, 097 i 099)
- **Data:** 2026-12-25
- **Etap:** 06c-3
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- CIRFMF/ksef-docs, commit `ac7de0f`: `pobieranie-faktur/pobieranie-faktur.md`, `open-api.json` (lista metadanych, `subjectType`). Odczyt 2026-12-24.
- Obowiązek przesyłania: istniejąca reguła `ksef.obowiazek` (V-26). Nowych reguł podatkowych nie dodano.

Sprawdzone **wyłącznie na symulatorze w programie**. Żadne żądanie nie trafiło do środowisk KSeF.

## Decyzje

1. **Uzgodnienie tylko czyta.** Liczy się na bieżąco z danych zapisanych w bazie, nie łączy się z KSeF i nie zmienia dokumentów, ksiąg ani rozliczeń. Okres ma najwyżej 366 dni.
   Odpowiedników szuka też poza okresem, więc wynik dla jednej faktury nie zależy od wybranych dat.
2. **Program mówi, na kiedy dane są aktualne.** Stany: „Zgodne”, „Roznice”, „Niepelne”. Brak różnic przy niepełnej liście z KSeF nigdy nie jest pokazywany jako zgodność.
   Faktury „nie ma w KSeF” dopiero wtedy, gdy lista obejmuje dzień nadania numeru z dobą zapasu.
3. **Rejestr reguł** (`IRegulaRoznicyKsef`): 13 dla sprzedaży i 11 dla zakupów. Nowa różnica to nowa klasa i teksty `ksef.roznica.{kod}` i `.rada`; brak tekstów wykrywa test.
   Trzy wagi: do poprawy, do sprawdzenia, informacja.
4. **Lista sprzedaży z KSeF** (podmiot 1) korzysta z mechanizmu z ADR-097: ta sama zapora `Ksef:PobieranieWlaczone`, ten sam limit żądań i wspólna przerwa po odpowiedzi 429.
   W każdej firmie jest domyślnie wyłączona. Zapisujemy same metadane, bez plików, w niezmiennej tabeli.
5. **Nieprzesłana faktura** ma wagę z reguły `ksef.obowiazek`: przed obowiązkiem brak różnicy, przy progach sprzedaży ostrzeżenie, bez progów błąd. Nabywca bez NIP daje informację,
   bo wyłączeń z art. 106ga ust. 2 program nie ocenia.
6. **Powiązanie zakupu proponuje program, a wykonuje człowiek.** Pewne: numer KSeF albo NIP, numer i rok. Prawdopodobne: część danych się zgadza — wskazówka mówi o tym wprost.
   Powiązanie nie zmienia dokumentu i nie dopisuje mu numeru KSeF.
7. **Wyjaśnienie różnicy** wymaga uzasadnienia. Zapisuje skrót porównanych wartości, więc zmiana danych otwiera różnicę ponownie. Można je cofnąć; historii nie da się zmienić ani usunąć
   (trigger), a każda operacja jest w audycie.
8. **Uprawnienia.** Podgląd: `ksef.odczyt` i `faktury.odczyt` (sprzedaż) albo `zakupy.odczyt` (zakupy); bez obu odmowa. Wyjaśnianie: nowe `ksef.uzgodnienia`. Ustawienia, zlecenie pobrania
   i powiązanie: `ksef.import`. Agent AI tylko czyta. Klucz API może wyjaśniać i wiązać, ale nie zleca pobierania.
9. **Raport** `ksef.uzgodnienie` w istniejącym rejestrze raportów. **Kalendarz:** pozycja 5 dni roboczych przed terminem JPK (`Ksef:UzgodnienieDniPrzedTerminem`), tylko dla czynnego
   podatnika VAT z połączeniem KSeF. Znika z zaległych, gdy nie ma otwartych błędów, a lista zakupów obejmuje cały miesiąc.
10. **Numer KSeF w ewidencji VAT i na dokumentach** oceniamy tylko dla produkcji — numery testowe tam nie trafiają (ADR-097).

## Konsekwencje

Firma bez pobranej listy sprzedaży widzi tylko stan własnych wysyłek. Dokumentu zakupu, którego w KSeF nie ma, a powinien być, program nie zgłasza. Braki: BACKLOG O-06c-3-*.
