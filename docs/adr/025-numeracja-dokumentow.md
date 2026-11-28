# ADR-025: Numeracja dokumentów bez luk

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-28
- **Etap:** 05a-1

## Decyzja

- Seria numeracji: kod, typy dokumentów, wzorzec z tokenami `{NR}`, `{NR:000}`, `{MM}`, `{RRRR}`, `{RR}`, `{KW}` i stałym tekstem, reset Brak/Roczny/Miesięczny. Reset wymaga w wzorcu elementów okresu (rok; rok+miesiąc), inaczej numery powtarzałyby się między okresami.
- Dla każdego typu dokumentu co najwyżej jedna **aktywna** seria — wybór serii przy zatwierdzaniu jest jednoznaczny.
- Licznik w tabeli `serie_numeracji_liczniki` (PK tenant, seria, okres), zwiększany atomowo `INSERT … ON CONFLICT DO UPDATE … RETURNING` w transakcji wywołującego: blokada wiersza szereguje równoległe zatwierdzenia, a rollback wycofuje zwiększenie — brak luk i duplikatów (test: 50 równoległych nadań → 1..50; rollback nie zużywa numeru).
- Wzorzec i reset nie mogą się zmienić po wydaniu numeru w bieżącym okresie resetu.
- Numer nadaje wyłącznie `INumeracjaService` przy zatwierdzeniu dokumentu (05a-2); podgląd nie zwiększa licznika.

## Konsekwencje

- Wymóg „kolejne numery” z przepisów o fakturach (w tym jednoznaczność i ciągłość) do weryfikacji w źródłach (V-25) — ADR opisuje mechanizm, nie interpretację przepisu.
