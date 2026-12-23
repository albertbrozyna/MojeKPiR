# ADR-085: Sprzedaż zagraniczna na fakturze i w VAT (05b-4)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 05b-4
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-23)

- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 2 pkt 3, 8 i 22, art. 20 ust. 1, art. 21 ust. 6, art. 28b, art. 29a ust. 15 i 18, art. 41 ust. 4–9a, art. 42 ust. 1, 12 i 12a, art. 97 ust. 10, art. 100, art. 106a pkt 2, art. 106b ust. 1 pkt 4, art. 106e ust. 1 pkt 18 i 24, art. 109 ust. 3a, art. 113.
- Zmiany: Dz.U. 2026 poz. 1446 (dowody wywozu w eksporcie), poz. 1270 i 1509 (bez wpływu na ten zakres do 2028 r.).
- Broszura MF JPK_VAT (3): pola K_11, K_12, K_21, K_22, P_37.
- Krajowe odwrotne obciążenie jest uchylone (art. 17 ust. 1 pkt 7 i 8). Wyjątek dla gazu, energii i uprawnień do emisji (art. 145e) jest poza zakresem programu.

## Decyzje

1. **Rodzaje transakcji są danymi.** Reguła `vat.transakcje_zagraniczne` ma cztery rekordy: `wdt`, `eksport`, `np-ue` (usługa dla podatnika z UE, art. 28b) i `np` (inna sprzedaż poza krajem). Kod pełni na pozycji rolę klucza stawki, podatek wynosi zero. Zweryfikowana reguła `vat.stawki` zostaje bez zmian.
2. **Warunki wystawienia.** `wdt` i `np-ue` wymagają numeru VAT-UE nabywcy z innego państwa. Prefiks XI jest dopuszczony tylko przy towarach. WDT nie ma faktury zaliczkowej. WDT i eksport są na osobnym dokumencie, bo mają własny okres ujęcia (ograniczenie programu, nie przepisu).
3. **Numer nabywcy** trafia na fakturę z kodem kraju, a w JPK jest rozdzielany na kod i numer. Adnotacja „odwrotne obciążenie” wynika z reguły i jest w polu `adnotacje`.
4. **Okres ujęcia.** Obowiązek przy WDT: dzień wystawienia, najpóźniej 15. dzień następnego miesiąca. WDT i eksport czekają w ewidencji na dowody. Użytkownik podaje dzień ich otrzymania:
   - WDT wraca zawsze do okresu obowiązku (art. 42 ust. 12a);
   - eksport wchodzi do okresu obowiązku, do następnego albo do okresu otrzymania dowodów (art. 41 ust. 6, 7 i 9).
5. **Stawka krajowa bez dowodów** nie jest naliczana automatycznie. Rozliczenie pokazuje ostrzeżenie od okresu, w którym jest należna (O-05b4-1).
6. **Korekty** sprzedaży zagranicznej nie wymagają potwierdzenia odbioru i nie wyprzedzają ujęcia faktury pierwotnej.
7. **Limit zwolnienia** nie obejmuje sprzedaży poza terytorium kraju; WDT i eksport do niego wchodzą (art. 2 pkt 22).

## Konsekwencje

- Nowy rodzaj transakcji lub zmiana warunków to rekord reguły, bez zmiany kodu.
- Zakup z zagranicy (WNT, import usług) i informacja VAT-UE są w kolejnych podetapach.
