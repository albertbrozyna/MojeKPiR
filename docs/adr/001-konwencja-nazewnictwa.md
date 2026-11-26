# ADR-001: Konwencja nazewnictwa PL/EN

- **Status:** Zaakceptowany (2026-11-26)
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu

## Kontekst

SPEC §2 wymaga kodu po angielsku, ale dopuszcza polską terminologię domenową tam, gdzie jest to termin prawny, i każe wybrać **jedną** konwencję. Terminy prawne (KPiR, remanent, spis z natury, MPP, ryczałt, biała lista) oraz pola oficjalnych XSD (JPK, FA(3)) są polskie i nie mają precyzyjnych odpowiedników angielskich.

## Decyzja

1. **Pojęcia i operacje domenowe — po polsku, bez znaków diakrytycznych:** encje, agregaty, value objects, zdarzenia domenowe, nazwy komend i zapytań, nazwy modułów (`Kontrahent`, `WpisKpir`, `Faktura`, `ZatwierdzFaktureCommand`, `PobierzKontrahentaQuery`, zdarzenie `FakturaZatwierdzona`, moduł `Kpir`).
2. **Wzorce techniczne i infrastruktura — po angielsku:** sufiksy i typy techniczne (`Command`, `Query`, `Handler`, `Validator`, `Repository`, `Configuration`, `Endpoint`, `Options`, `Behavior`, `Provider`, `Strategy`) oraz cała warstwa infrastruktury i hosta (`AppDbContext`, `OutboxProcessor`, `TenantContext`).
3. **Komentarze techniczne i komunikaty logów — po angielsku.** Komunikaty dla użytkownika i etykiety metadanych UI — po polsku.
4. **Uprawnienia i ścieżki API zasobów biznesowych — po polsku** (`faktury.zatwierdz`, `/api/v1/kontrahenci/{id}`); zasoby techniczne tożsamości po angielsku (`/api/v1/auth/...`, `/api/v1/account/...`).
5. **Kody błędów:** `{modul}.{opis_snake_case}` po polsku (`faktury.okres_zamkniety`).
6. **Glosariusz PL→EN** w `docs/GLOSSARY.md` jest obowiązkowy; każdy nowy termin domenowy trafia tam w tym samym PR.
7. Zakaz polskich znaków diakrytycznych w identyfikatorach, nazwach plików, ścieżkach i kluczach konfiguracji.

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| (a) Wszystko po angielsku + glosariusz | Dwa słowniki (prawny i kodowy), ryzyko błędnych tłumaczeń terminów prawnych, trudniejsze mapowanie na pola XSD i przepisy. |
| (b) Polski także w warstwie technicznej (`Obsluga`, `Repozytorium`) | Niespójne z ekosystemem .NET, bibliotekami i dokumentacją; utrudnia rozpoznawanie wzorców. |

## Konsekwencje

- **Pozytywne:** zgodność 1:1 z językiem przepisów i XSD, mniej błędów interpretacji, jasna granica „domena vs technika”.
- **Negatywne:** hybrydowe nazwy (`ZatwierdzFaktureCommandHandler`), konieczność dyscypliny w PR.
- **Egzekwowanie:** test architektury (od 00b) sprawdzający brak znaków spoza ASCII w nazwach typów; przegląd PR; wpisy w `GLOSSARY.md`.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| SPEC §2 | `docs/SPEC.md` | 2026-11-26 | wymóg wyboru jednej konwencji |
| PLAN §3.2, §4 | `docs/PLAN.md` | 2026-11-26 | konwencje API i tabela ADR |
