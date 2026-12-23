# ADR-075: Faktury korygujące (05b-1) i weryfikacja V-12, V-25, V-30

- **Status:** Przyjęty
- **Data:** 2026-12-23
- **Etap:** 05b-1
- **Decydujący:** sesja (domyślne rozstrzygnięcia; pytania w BACKLOG P-24, P-25)

## Źródła

`docs/zrodla/vat/2026-12-18_ustawa-vat-tj-DU-2026-1263.pdf`, `docs/zrodla/pit/2026-12-15_ustawa-pit-tj-DU-2026-592.pdf` (odczyt 2026-12-23).

| Temat | Przepis | Wynik |
|---|---|---|
| Kiedy korekta | VAT art. 106j ust. 1 | zmiana podstawy lub podatku, zwrot towaru/opakowań, zwrot zapłaty, pomyłka w dowolnej pozycji → słownik `vat.przyczyny_korekt` |
| Treść korekty | art. 106j ust. 2 | numer i data korekty, dane z art. 106e ust. 1 pkt 1–5 faktury korygowanej, nazwa towaru/usługi, **kwota korekty per stawka** (pkt 5), a gdy kwoty się nie zmieniają — prawidłowa treść (pkt 6); przyczyna fakultatywna (ust. 2a) |
| Okres in minus (VAT) | art. 29a ust. 13–13c, 14, 15 | faktura ustrukturyzowana: okres wystawienia; poza KSeF: okres otrzymania potwierdzenia (z wyjątkami) → do 08a |
| Okres in plus (VAT) | art. 29a ust. 17 | okres powstania przyczyny zwiększenia → do 08a |
| Okres (PIT) | PIT art. 14 ust. 1m, 1n | przyczyna inna niż błąd rachunkowy/oczywista omyłka — okres wystawienia korekty; nadwyżka ponad przychody zwiększa koszty |
| Kurs VAT (V-12) | VAT art. 31a ust. 1–2a | średni NBP z ostatniego dnia roboczego przed dniem powstania obowiązku podatkowego; faktura wystawiona wcześniej — przed dniem wystawienia; dopuszczony wybór EBC albo zasad PIT (min. 12 miesięcy) |
| Kurs PIT (V-12/V-30) | PIT art. 11a ust. 1–2 | średni NBP z ostatniego dnia roboczego przed dniem uzyskania przychodu/poniesienia kosztu |
| Różnice kursowe (V-30) | PIT art. 24c | różnica między kursem średnim z dnia przychodu/kosztu a kursem faktycznie zastosowanym w dniu zapłaty (brak — średni NBP z dnia poprzedzającego) → 11a |
| Zaliczki (V-25) | VAT art. 106f | KP = ZB × SP / (100 + SP), dane zamówienia; faktura końcowa pomniejszona o zaliczki i z numerami faktur zaliczkowych → 05b-3 |

## Decyzje

1. **Korekta to `Faktura` typu `FVK`** z migawką stanu przed (`DaneKorektyFaktury`). Pozycje = stan po, `Podsumowanie` i sumy = **różnica**. Dzięki temu
   zdarzenie `faktura.issued`, listy i księgowanie sumują się bez wyjątków, a oba układy FA(3) (różnicowy i przed/po) są osiągalne w 06a.
2. **Łańcuch zawsze od faktury pierwotnej:** kolejna korekta bierze „przed” ze stanu po poprzedniej. `ux_faktury_korekta` (faktura, nr) wyklucza dwa
   równoległe szkice. Faktury pierwotnej nie zmieniamy (trigger niezmienności bez wyjątków) — status „skorygowana” wynika z `GET /faktury/{id}/korekty`.
3. Sprzedawca, metoda liczenia i nabywca pochodzą z dokumentu korygowanego; bieżące dane kartoteki tylko z `aktualizujNabywce=true`.
4. **Charakter przyczyny jest daną:** `Nastepcza` → KPiR w dacie korekty, `Pierwotna` → w dacie przychodu faktury pierwotnej; zamknięty okres daje odrzucenie w rejestrze.
5. Reguła księgowania ma własny klucz (`IPostingRule.KluczDanych`, `kpir.reguly_ksiegowania_korekt`), bo zweryfikowanych rekordów reguł nie wolno zmieniać (seeder).

## Konsekwencje

- Firma musi mieć serię numeracji dla typu `FVK`.
- 08a dostaje charakter przyczyny i różnice per stawka, ale musi dołożyć potwierdzenie odbioru korekty (art. 29a ust. 13a).
