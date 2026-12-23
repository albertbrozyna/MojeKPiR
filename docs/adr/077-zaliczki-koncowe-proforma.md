# ADR-077: Faktury zaliczkowe, końcowe i proforma (05b-3)

- **Status:** Przyjęty
- **Data:** 2026-12-23
- **Etap:** 05b-3
- **Decydujący:** sesja (domyślne rozstrzygnięcia; pytania w BACKLOG P-27, P-28)

## Źródła

Ustawa o VAT (t.j. Dz.U. 2026 poz. 1263) art. 106b ust. 1 pkt 4, art. 106f; ustawa o PIT (t.j. Dz.U. 2026 poz. 592) art. 14 ust. 3 pkt 1 (odczyt 2026-12-23).

## Decyzje

1. **Jeden agregat `Faktura` z polem `Rodzaj`** (Podstawowa, Zaliczkowa, Koncowa, Proforma) i osobnymi typami w rejestrze (`FZAL`, `FROZ`, `PRO`) — numeracja, układy, pola własne,
   uprawnienia, historia i lista działają bez nowych modułów. Odstępstwo od PLAN: bez osobnych tras `/proformy` i uprawnień `proformy.*`.
2. **Pozycje faktury zaliczkowej opisują zamówienie**, a sumy — zaliczkę: `KP = ZB × SP / (100 + SP)`. Zapłata za zamówienie z kilkoma stawkami jest rozkładana
   proporcjonalnie do kwot pozostałych w stawkach (suma co do grosza).
3. **Łańcuch zamówienia** (`zamowienie_id` = pierwsza zaliczka, `nr_w_zamowieniu`): następny dokument powstaje dopiero po wystawieniu poprzedniego, a unikalny indeks wyklucza równoległe
   szkice. Dzięki temu suma zaliczek nie przekroczy zamówienia.
4. **Faktura końcowa** = cała sprzedaż minus zaliczki po ich korektach, z listą numerów. Korekta zaliczki po utworzeniu szkicu końcowej wymaga ponownego zapisu szkicu
   (`faktura.zaliczki_zmienione`). Gdy zaliczki obejmują całość, końcowej się nie wystawia (art. 106f ust. 3–4).
5. **KPiR:** zaliczki i ich korekty nie są księgowane; faktura końcowa księguje całą wartość sprzedaży w dniu sprzedaży.
6. **Proforma** nie jest fakturą: bez KSeF, VAT, KPiR, korekt i wymogu kursu. Powstaje z niej najwyżej jeden dokument (faktura albo zaliczkowa).

## Konsekwencje

- Zaliczka na 100%: przychód w dniu sprzedaży trzeba zaksięgować ręcznie — faktura pokazuje ostrzeżenie (O-05b3-1).
- 06a mapuje rodzaje na `RodzajFaktury` FA(3) (ZAL, ROZ, KOR_ZAL, KOR_ROZ), a pozycje zaliczki na węzeł zamówienia.
- Ewidencje VAT (08a) muszą pomijać `Rodzaj = Proforma`.
