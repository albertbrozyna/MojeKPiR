# ADR-109: „Zdrowie księgi” — kontrole spójności (etap 20)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 20
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Przed wysłaniem JPK i zamknięciem miesiąca trzeba sprawdzić wiele miejsc: numerację, auto-księgowanie, bufor, ewidencję VAT, uzgodnienie z KSeF, limity i kalendarz. Każdy moduł ma swój ekran, ale nikt nie mówi „ten miesiąc jest w porządku” albo „zostały trzy sprawy”.

## Decyzje

1. **Rejestr `IKontrolaSpojnosci`.** Jedna klasa = jedna kontrola (kod, kolejność, wymagane uprawnienie, `SprawdzAsync`), wykrywana skanem włączonych assembly. Nowa kontrola to nowy plik i teksty `zdrowie.kontrola.{kod}` oraz `.opis`.
2. **Kontrole tylko czytają i nie liczą niczego po swojemu.** Używają portów i serwisów modułów (auto-księgowanie, `IVatRepository.BezZapisuAsync`, `UzgadnianieKsef`, `StanLimituZwolnienia`, rejestr `IOstrzezeniePlatnosci`, kalendarz), więc wynik jest taki jak na ekranie modułu. Wyniku nie zapisujemy; nie ma migracji. Kontrola KSeF nie łączy się z KSeF.
3. **Kontrole wbudowane:** `numeracja`, `ksiegowanie`, `bufor_kpir`, `bufor_ewidencji`, `vat`, `limit_vat`, `limit_ryczaltu`, `pojazdy`, `ksef`, `platnosci`, `terminy`.
   - *Numeracja* porównuje licznik serii z numerami na dokumentach (`WzorzecNumeru.Odczytaj`), w całym okresie licznika, czyli dla serii rocznej w całym roku. Gdy żaden numer nie pasuje do obecnego wzorca, kontrola mówi, że serii nie sprawdziła.
   - *Dokumenty bez księgowania* to odrzucone auto-księgowania i dokumenty, których auto-księgowanie w ogóle nie rozpatrzyło. Dokument pominięty świadomie (np. metoda kasowa) nie jest błędem. To pokrywa też „jest VAT, nie ma KPiR”; kierunek odwrotny pokrywa kontrola `vat`.
4. **Uprawnienia modułów obowiązują.** `zdrowie-ksiegi.odczyt` otwiera ekran, ale kontrola bez uprawnienia swojego modułu ma stan `Niedostepna` i nie podaje żadnych liczb. Link do dokumentu dostaje tylko ten, kto może go otworzyć. Cudzych terminów prywatnych nie ma.
5. **Brak danych to nie „w porządku”.** Kontrola, której nie da się wykonać (brak połączenia z KSeF, brak statusu VAT), ma stan `Niesprawdzona` z powodem, a cały wynik `pelne = false`.
6. **Dwa poziomy:** `Blad` (trzeba poprawić) i `Ostrzezenie` (trzeba sprawdzić). Odpowiedź API zawiera do 100 spraw na kontrolę, liczniki dotyczą wszystkich; pełna lista jest w raporcie `zdrowie-ksiegi`.
7. **Powiadomienia.** Job `zdrowie-ksiegi` (`ZdrowieKsiegi:Cron`, domyślnie poniedziałek rano) sprawdza poprzedni miesiąc i pisze do osób z uprawnieniem. Skrót zestawu spraw jest w kluczu powiadomienia, więc ta sama lista nie wraca co tydzień, a każda zmiana daje nową wiadomość. Liczby liczone są według uprawnień odbiorcy.

## Alternatywy odrzucone

- *Zapisywanie wyników w tabeli*: starzałyby się po każdej zmianie dokumentu, a sprawdzenie miesiąca jest tanie.
- *Blokada zamknięcia miesiąca przy błędach*: to decyzja właściciela księgi (O-20-4); na razie kontrole tylko informują.

## Konsekwencje

- Kontrole z zakresu etapu, na które nie ma jeszcze danych, są w BACKLOG O-20-1…5.
