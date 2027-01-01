# ADR-115: Umowa leasingu samochodu z harmonogramem (etap 10b-3)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 10b-3
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Limit wartości samochodu dotyczy tylko części raty spłacającej jego wartość (art. 23 ust. 1 pkt 47a i ust. 5c ustawy o PIT, t.j. Dz.U. 2026 poz. 592). Program wymagał podania tego podziału przy każdej fakturze, ale nie pomagał go ustalić. Nie było też widać, ile kosztu zostało do końca umowy.

## Decyzje

1. **Umowa leasingu operacyjnego na karcie pojazdu** (kolumna `leasing`, jsonb): jeden samochód, jedna umowa. Zostaje na karcie także po wykupie.
2. **Ratę podaje człowiek, oprocentowanie liczy program.** W umowie pewna jest kwota raty, a oprocentowanie często trudno znaleźć. Suma części kapitałowych, opłaty wstępnej i wykupu to co do grosza wartość samochodu.
3. **Koszt opłaty liczony jak w zakupach**, tą samą regułą i z tym samym zaokrągleniem, więc harmonogram i zatwierdzona faktura dają tę samą kwotę (test).
4. **Warunki z art. 23b:** opłaty niższe niż wartość samochodu są odrzucane, a umowa krótsza niż 40% normatywnego okresu amortyzacji (24 raty dla samochodu osobowego) daje uwagę.
5. **Terminy opłat w kalendarzu** z kwotą brutto (źródło `leasing`).

## Konsekwencje

- Harmonogram nie tworzy zakupów ani zapisów. Kosztem jest faktura, którą wpisuje człowiek.
- Przy zmiennym oprocentowaniu rata na fakturze może być inna; wtedy liczą się kwoty z faktury.
- Poza zakresem: leasing finansowy, leasing innych rzeczy niż pojazdy, harmonogram wpisywany ręcznie (BACKLOG O-10b3-1 do 3).
