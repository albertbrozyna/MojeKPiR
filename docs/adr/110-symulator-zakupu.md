# ADR-110: Symulator zakupu — gotówka, kredyt, leasing (etap 21)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 21
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Przed większym zakupem przedsiębiorca pyta, ile rzecz naprawdę kosztuje po odliczeniu VAT, podatku i składki zdrowotnej oraz czy lepszy jest leasing. Program zna już formę opodatkowania, księgę, metody amortyzacji i limity samochodów.

## Decyzje

1. **Nic nie liczymy drugi raz.** Podatek i składkę liczą te same formy co symulator PIT (`IFormaSymulacjiPit`): oszczędność roku = wynik bez zakupu − wynik z wyższym kosztem. Plan odpisów daje prawdziwa karta środka trwałego (`SrodekTrwaly.Przyjmij` + `Plan`), więc symulator nie pokaże metody, którą ewidencja by odrzuciła. Limity i VAT samochodu pochodzą z reguł pojazdów.
2. **Rejestr `ISposobFinansowania`.** Jedna klasa = jeden sposób zapłaty: przepływy, wartość do amortyzacji, liczba rat. Wbudowane: gotówka, kredyt, leasing operacyjny, leasing finansowy. Kredyt i leasing liczą się po podaniu liczby rat.
3. **Zasady podatkowe** (ustawa o PIT, t.j. Dz.U. 2026 poz. 592; ustawa o VAT, t.j. Dz.U. 2026 poz. 1263):
   - prowizja do dnia przyjęcia zwiększa wartość początkową, zapłacone odsetki są kosztem (art. 22g ust. 3, art. 23 ust. 1 pkt 32 i 33);
   - opłaty leasingu operacyjnego są kosztem, gdy umowa trwa co najmniej 40% normatywnego okresu amortyzacji (art. 23b ust. 1 pkt 1; reguła `leasing.zasady`); krótsza umowa jest pominięta z podanym powodem;
   - w leasingu finansowym kosztem jest część odsetkowa, a odpisów dokonuje korzystający (art. 23f); w VAT to dostawa towaru, więc VAT płaci się z góry (art. 7 ust. 1 pkt 2 i ust. 9);
   - limit wartości samochodu dotyczy odpisów i spłaty wartości w leasingu operacyjnym, nie odsetek (art. 23 ust. 1 pkt 4 i 47a, ust. 5a).
4. **Limit liczony narastająco (`LimitKosztu`).** Koszt miesiąca to różnica zaokrąglonych sum, więc suma kosztów nie przekracza limitu. Ta sama reguła działa od teraz w naliczaniu odpisów; wcześniej zaokrąglenia mogły przekroczyć limit o kilkanaście groszy. Odpisów już zaksięgowanych nie zmieniamy.
5. **Całość rat w horyzoncie.** Raty muszą skończyć się w wybranych latach (1–10), bo inaczej porównanie pomijałoby część zapłaty. Koszt, który zostaje na później, jest pokazany osobno.
6. **Uproszczenia są w odpowiedzi API**, nie tylko w dokumentacji: stałe dane firmy i przepisy w każdym roku, brak wartości pieniądza w czasie, brak przenoszenia strat, brak kosztów używania.
7. **Uprawnienie `pit.odczyt`; nic nie jest zapisywane.** Powód odrzucenia metody może zdradzić wykorzystany limit z ewidencji, dlatego szczegół widzi tylko osoba ze `srodki-trwale.odczyt`.

## Alternatywy odrzucone

- *Ręczne stawki podatku w formularzu*: pomijałyby progi, kwotę wolną i składkę zdrowotną.
- *Dyskontowanie przepływów*: wymaga stopy, której użytkownik zwykle nie zna; kolejność zapłat widać w tabeli rok po roku.

## Konsekwencje

- Nowy sposób finansowania to nowa klasa, rejestracja i tekst `symzakup.finansowanie.{kod}`.
- Otwarte sprawy: BACKLOG O-21-1…4.
