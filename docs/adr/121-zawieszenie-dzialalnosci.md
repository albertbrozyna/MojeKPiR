# ADR-121: Zawieszenie działalności (etapy 09d i 09e)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 09d, 09e
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Firma nie miała osi czasu zawieszeń, więc program naliczał składki ZUS, zaliczki i terminy także za okres zawieszenia (BACKLOG O-09a-4, O-16a-10). Podstawy (akty w `docs/zrodla`):

- ustawa o s.u.s. (Dz.U. 2026 poz. 1474): art. 13 pkt 4 i art. 36a — w czasie zawieszenia nie ma obowiązku ubezpieczeń społecznych, deklaracji ani składek; art. 18 ust. 9 — podstawa za część miesiąca proporcjonalnie do dni;
- ustawa zdrowotna (Dz.U. 2025 poz. 1461): art. 69 ust. 1 — obowiązek powstaje i wygasa jak w ubezpieczeniach społecznych; art. 79 ust. 2 — składka miesięczna i niepodzielna; art. 81 ust. 2b i 2e — rok liczony miesiącami podlegania; art. 81 ust. 2zd pkt 1 — przychody i koszty z okresu zawieszenia nie wchodzą do podstawy;
- ustawa o PIT (Dz.U. 2026 poz. 592): art. 44 ust. 10 i 13; ustawa o ryczałcie (Dz.U. 2025 poz. 843): art. 21 ust. 1d i 1g–1k; ustawa o VAT (Dz.U. 2026 poz. 1263): art. 99 ust. 7a i 7b;
- Prawo przedsiębiorców (Dz.U. 2026 poz. 1484): art. 24 ust. 7 — zawieszenie trwa do dnia poprzedzającego wznowienie.

## Decyzje

1. **Zawieszenie jest okresem firmy w rejestrze ulg** (`IRodzajUlgi` „Zawieszenie”), a nie osobną tabelą. Rejestr ma już listę, zakończenie, kontrolę nakładania, kopię, izolację firm i API.
2. **Składki społeczne:** wariant `ZawieszenieZus` o najwyższym priorytecie wyłącza dni z ubezpieczenia. Mechanizm proporcji był gotowy.
3. **Składka zdrowotna** znika tylko za miesiąc zawieszony w całości. Dochód i przychód z dni zawieszenia są pomijane w podstawie miesięcznej i rocznej, ale zostają w podatku.
4. **PIT:** okres (miesiąc albo kwartał) zawieszony w całości nie ma zaliczki i nie da się jej zatwierdzić. Dochód wchodzi narastająco do pierwszej zaliczki po wznowieniu.
5. **Ryczałt:** tak samo, ale ostatni okres roku zawsze liczy się zwyczajnie, bo ryczałt za zawieszenie przechodzące na kolejny rok płaci się do 20 stycznia.
6. **VAT:** znikają terminy JPK i wpłaty za okres zawieszony w całości, o ile nie ma w nim żadnych zapisów. Przy zapisach termin zostaje, bo może działać wyjątek z ust. 7b.
7. Składki i zaliczki **zatwierdzone** przed dopisaniem zawieszenia zostają; składki pokażą „Wymaga korekty”.
8. **Amortyzacja (09e):** art. 22c pkt 5 ustawy o PIT — bez odpisów od miesiąca po miesiącu zawieszenia. Przerwa obejmuje miesiące zawieszone w całości, więc miesiąc zawieszenia i miesiąc wznowienia mają odpis. Plan przesuwa się, a suma odpisów zostaje ta sama. Miesiąc z zaksięgowanym odpisem nie znika z planu. Okresy podaje karcie repozytorium przy wczytaniu, dlatego plan, naliczanie, automat, JPK i koszt zbycia widzą to samo.

## Konsekwencje

- Mały ZUS Plus w roku po zawieszeniu prosi o dane z poprzedniego roku w ustawieniach ZUS, bo ustawa nie mówi wprost, jak liczyć wtedy dni działalności.
- Program nie sprawdza minimalnych 30 dni zawieszenia (art. 23 ust. 1).
- Dobrowolne ubezpieczenia emerytalne i rentowe w czasie zawieszenia (art. 36a ust. 1) nie są liczone.
- Przepis nie mówi wprost o miesiącu wznowienia; przyjęto, że środek używany choć przez część miesiąca ma odpis (do potwierdzenia, BACKLOG O-09e-1).
- Program zakłada, że w czasie zawieszenia środki nie są używane. Odpis jednorazowy zostaje w wybranym miesiącu.
