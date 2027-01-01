# ADR-116: Ewidencja wpłat VAT (etap 08d)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 08d
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Wpłaty PIT i ZUS miały swoją ewidencję, a VAT nie. Wpłata VAT z wyciągu tylko opisywała transakcję, paczka przelewów jej nie zapisywała, a termin zapłaty w kalendarzu trzeba było odhaczać ręcznie.

## Decyzje

1. **Osobna tabela `vat_wplaty`**, wzorowana na wpłatach PIT: dzień, okres (`RRRR-MM` albo `RRRR-Qn`), kwota, opis. Wpłaty się nie zmienia: pomyłkę usuwa się i wpisuje od nowa.
2. **Rozliczenie pokazuje `zaplacono` i `pozostaloDoZaplaty`.** Liczone przy odczycie; zatwierdzone wersje rozliczenia nie zmieniają się od wpłat.
3. **Termin w kalendarzu** podaje kwotę, która została, i zamyka się sam, gdy rozliczenie jest zatwierdzone, a wpłaty je pokrywają.
4. **Wyciąg i paczka przelewów zapisują wpłatę tą samą komendą** co formularz. Paczka wybiera ewidencję po kodzie z reguły `przelewy.ewidencje_wplat` (`IEwidencjaWplatPodatku`): nowy podatek to nowa klasa i wpis w regule. Osobna reguła, bo zweryfikowanego rekordu `przelewy.publiczne` nie wolno zmienić.
5. **Wpłatę VAT z wyciągu może zapisać osoba z uprawnieniem `vat.edycja`**, tak jak przy PIT (`pit.edycja`).

## Konsekwencje

- Dopasowania VAT zrobione wcześniej nadal tylko opisują transakcję. Żeby powstała wpłata, trzeba cofnąć dopasowanie i przyjąć je ponownie albo wpisać wpłatę ręcznie.
- Paczki zrealizowane wcześniej nie dopisują wpłat wstecz.
- Poza zakresem: odsetki za zwłokę, nadpłaty i ich zaliczenie na inne zobowiązania, saldo z urzędu (BACKLOG O-08d-1 i 2).
