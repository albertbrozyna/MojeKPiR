# ADR-076: Waluta obca na fakturze sprzedaży (05b-2)

- **Status:** Przyjęty
- **Data:** 2026-12-23
- **Etap:** 05b-2
- **Decydujący:** sesja (domyślne rozstrzygnięcia; pytanie w BACKLOG P-26)

## Źródła

Ustawa o VAT (t.j. Dz.U. 2026 poz. 1263) art. 31a ust. 1–2a, art. 106e ust. 11; ustawa o PIT (t.j. Dz.U. 2026 poz. 592) art. 11a ust. 1, art. 14 ust. 1c
(odczyt 2026-12-23, pliki w `docs/zrodla/`, zestawienie w ADR-075).

## Decyzje

1. Faktura ma jedną walutę; pozycje i sumy są w walucie, a obok liczone jest **podsumowanie w złotych per stawka** (`PodsumowaniePln`) — kwoty VAT w PLN są obowiązkowe
   (art. 106e ust. 11), a KPiR i próg mechanizmu podzielonej płatności liczą się w złotych.
2. **Dzień kursu jest daną** (`vat.kurs_faktury`): wcześniejsza z dat sprzedaży i wystawienia, kurs średni NBP z ostatniego dnia roboczego przed nią. Dla zwykłej sprzedaży
   jest to ten sam dzień w VAT i PIT.
3. Kurs jest migawką na fakturze (kurs, data i numer tabeli, źródło) i jest ustalany **ponownie przy wystawieniu**; kolejne notowania niczego nie zmieniają.
   Bez kursu wolno zapisać szkic, ale nie wolno wystawić (`ck_faktury_kurs` pilnuje tego też w bazie). Kursu dla przyszłej daty nie zgadujemy.
4. Kurs ręczny wymaga uzasadnienia, które zostaje na fakturze.
5. Korekta zachowuje walutę i kurs faktury pierwotnej, żeby różnica w złotych wynikała tylko z korekty (P-26).

## Konsekwencje

- Kurs EBC (art. 31a ust. 1) i zasady PIT dla VAT (ust. 2a) wymagają ustawienia firmy z datą obowiązywania — nie są obsługiwane (O-05b2-1).
- Różnice kursowe (art. 24c ustawy o PIT) powstają przy zapłacie → rozrachunki, etap 11a.
