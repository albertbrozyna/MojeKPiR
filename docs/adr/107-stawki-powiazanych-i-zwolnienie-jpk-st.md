# ADR-107: Ryczałt od podmiotów powiązanych i zwolnienie z JPK_ST (16c)

- **Status:** Zaproponowany
- **Data:** 2026-12-29
- **Etap:** 16c (uzupełnia ADR-038, ADR-096 i ADR-105)
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Źródła sprawdzone 2026-12-29 w API ELI:

- Dz.U. 2026 poz. 1585, art. 3 i 4: od przychodów uzyskanych od 1.01.2027 nadwyżka ponad 100 000 zł w stawce 8,5% od podmiotu powiązanego ma 15% zamiast 12,5%.
- Dz.U. 2026 poz. 1695 (PIT) i poz. 1697 (ryczałt), § 1: za lata 2026–2028 nie trzeba prowadzić programem ani przesyłać ewidencji i wykazu środków trwałych.

## Decyzje

1. **Osobna reguła `pit.ryczalt_powiazani`.** Zweryfikowany rekord `pit.ryczalt` na 2027 zostaje bez zmian. Zasady ryczałtu czyta się przez `IRuleSet.Ryczalt()`, które łączy obie listy; nowa stawka ma kod `8_5_15`.
2. **Wspólny próg nie jest dzielony.** Gdy przychody 12,5% i 15% razem przekraczają 100 000 zł, program odmawia zaksięgowania zapisu i wyjaśnia powód. Ciche przyjęcie jednego ze sposobów podziału dałoby zły podatek. Symulator w tej sytuacji liczy progi osobno i ostrzega.
3. **Zwolnienie z JPK_ST to reguła z datą końca** (`st.jpk_zwolnienie`, do 31.12.2028). Roczny plik nadal można wygenerować, ale program mówi, że nie trzeba go składać, i podaje podstawę. Kalendarz przy JPK_EWP przestaje wspominać o wykazie. Plik na żądanie organu nie ma tej uwagi, bo opiera się na innych przepisach.

## Konsekwencje

- Od 2029 r. uwaga zniknie sama, jeśli zwolnienie nie zostanie przedłużone (O-16c-3).
- Kwalifikację kontrahenta jako podmiotu powiązanego robi użytkownik, wybierając stawkę.
