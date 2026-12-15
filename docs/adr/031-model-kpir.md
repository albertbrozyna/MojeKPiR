# ADR-031: Model księgi KPiR — zapisy z kolumnami wg wzoru, bufor, Lp, storno, korekta treści, okresy

- **Status:** Proponowany (domyślna decyzja D-07a-1 do potwierdzenia przez właściciela)
- **Data:** 2026-12-15
- **Etap:** 07a-1
- **Decydujący:** właściciel projektu

## Kontekst

Etap 07a-0 wprowadził wzór KPiR jako dane reguł (`kpir.wzor`: wersja „2019” dla 2025 — 17 kolumn, wersja 2026 —
19 kolumn z mapowaniem na JPK_PKPIR (3)) i słowniki (`kpir.slowniki`). Etap 07a-1 ma dać rdzeń księgi niezależny
od faktur: zapis, bufor i księgowanie z liczbą porządkową, poprawianie błędów, okresy miesięczne i sumy
(`docs/ANALIZA-KPIR-2026.md` §8). Ograniczenia: księgowość append-only, zamknięte okresy niemodyfikowalne,
reguły podatkowe jako dane z datą obowiązywania (ADR-021), multi-tenant z RLS (ADR-015), maksymalna
modyfikowalność (CLAUDE.md).

## Decyzja

1. **Kolumny jako dane wzoru, nie kolumny tabeli.** `WpisKpir` (`kpir_wpisy`) przechowuje pola tekstowe (`teksty`),
   kwoty (`kwoty`) i dane dowodu wewnętrznego jako `jsonb` słowników *kod pola wzoru → wartość*. Zapis wiąże
   wersję wzoru obowiązującą w **dniu zdarzenia** (`wersja_wzoru`); walidacja (`WpisKpir.Normalizuj`) sprawdza
   pola i rodzaje względem tej wersji, pola wyliczane (`SumaZ`) liczy domena, kwoty to `decimal` ze skalą 2
   (max 999 999 999 999,99, co najmniej jedna niezerowa). Zmiana wzoru = nowa wersja reguły, bez migracji.
2. **Bufor → księgowanie.** Zapis powstaje jako `Roboczy` (edycja i usuwanie dozwolone); `kpir/wpisy/zaksieguj`
   nadaje **Lp roczną** i **Lp w miesiącu** w kolejności (data zdarzenia, utworzono, id) z licznika
   `kpir_lp_liczniki` (upsert w transakcji; miesiąc 0 = licznik roczny). Unikalne indeksy częściowe
   gwarantują ciągłość i brak duplikatów także przy równoległym księgowaniu.
3. **Kwoty, data, Lp, rodzaj i wzór zaksięgowanego zapisu są niezmienne.** Błąd kwotowy poprawia się
   **stornem** (`kpir/wpisy/{id}/storno`): nowy zapis z zanegowanymi kwotami nie-wyliczanymi, opisem
   „Storno zapisu Lp X/RRRR: …”, od razu zaksięgowany; jedno storno na zapis, storna storna nie ma.
4. **D-07a-1 — korekta treści (decyzja domyślna, do potwierdzenia):** w zaksięgowanym zapisie wolno poprawić
   wyłącznie pola tekstowe (numer dowodu, kontrahent, opis, uwagi, identyfikator, dane dowodu wewnętrznego)
   przez `kpir/wpisy/{id}/korekta-tresci` z uzasadnieniem (5–500 znaków). Poprzednia treść trafia do
   `kpir_wpisy_wersje` (append-only, kto/kiedy/dlaczego), `wersja_tresci` rośnie o 1. Kwot korekta treści nie
   zmienia nigdy.
5. **Okresy miesięczne** (`kpir_okresy`): `Otwarty` → `Zamkniety` (wymaga pustego bufora w miesiącu) →
   `Zablokowany`; odblokowanie tylko z uzasadnieniem, uprawnieniem `kpir.odblokuj` (tylko właściciel) i
   świeżym uwierzytelnieniem (step-up). W okresie nieotwartym nie tworzy się, nie zmienia, nie księguje ani nie
   koryguje zapisów; strażnik ustawień firmy (`KpirOkresZamknietyGuard`) blokuje zmianę ustawień wstecz do
   zamkniętego okresu.
6. **Obrona w głąb w bazie:** wyzwalacz `kpir_wpisy_ochrona` blokuje DELETE zaksięgowanego zapisu i zmianę
   kolumn kluczowych (kwoty, data, Lp, rodzaj, wzór, status wstecz); UPDATE zaksięgowanego wiersza przechodzi
   tylko z `wersja_tresci = stara + 1`. `kpir_wpisy_wersje` jest append-only. Wyjątek: `purge_tenant`
   (SECURITY DEFINER, ustawienie `mojekpir.purge_tenant`). RLS na wszystkich czterech tabelach.
7. **Wyszukiwanie** po treści: `teksty::text ILIKE` (bez kolumny generowanej, bo przywracanie kopii robi
   `INSERT … SELECT * FROM jsonb_populate_record`).
8. **Uprawnienia:** `kpir.odczyt`, `kpir.edycja`, `kpir.ksieguj`, `kpir.korekty`, `kpir.okresy`,
   `kpir.odblokuj` (tylko właściciel). Klucze API: odczyt, bufor i księgowanie; korekty i okresy — nie.

## Alternatywy

| Alternatywa | Zalety | Wady | Powód odrzucenia |
|---|---|---|---|
| Kolumna tabeli na każdą kolumnę księgi | proste SQL, typy w bazie | migracja przy każdej zmianie wzoru (2025→2026 to już 17→19 kolumn) | sprzeczne z ADR-021 i zasadą modyfikowalności |
| Tylko storno, bez korekty treści | najprostsze append-only | literówka w opisie wymaga storna i nowego zapisu, zaśmieca księgę i JPK | gorsze UX, rozporządzenie dopuszcza poprawienie zapisu (analiza §9) |
| Korekta treści nadpisująca bez historii | brak dodatkowej tabeli | brak śladu zmian | niezgodne z audytem i append-only |
| Lp nadawana przy utworzeniu | brak kroku księgowania | luki w numeracji po usunięciu roboczych, kolejność ≠ chronologia | bufor jest standardem programów KPiR |

## Konsekwencje

- **Pozytywne:** nowy wzór/kolumna bez migracji; pełna historia zmian treści; Lp ciągła także przy współbieżności;
  podwójne zabezpieczenie (domena + wyzwalacz).
- **Negatywne / koszty:** sumy i filtry po kwotach liczone z `jsonb` (indeksy funkcyjne w razie potrzeby);
  wyszukiwanie ILIKE bez indeksu pełnotekstowego; UI (formularz/lista z metadanych + edytor układu) w 07a-1b.
- **Egzekwowanie:** testy domeny (`WpisKpirTests`, `OkresKpirTests`), integracyjne (`KsiegaKpirTests`, w tym
  wyzwalacz przez surowe połączenie — SqlState 42501), izolacja (`KpirWpisIsolation`), kompletność kopii
  (`KpirBackup`), testy RLS migracji.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| Rozporządzenie MF w sprawie prowadzenia KPiR, Dz.U. 2025 poz. 1299 | `docs/zrodla/` (API ELI Sejmu) | 2026-12-15 | wzór 2026, bufor/zapis, poprawianie zapisów — analiza w `docs/ANALIZA-KPIR-2026.md` |
| Struktura JPK_PKPIR (3) + broszura KAS | `docs/zrodla/` | 2026-12-15 | mapowanie kolumn (07a-0) |
