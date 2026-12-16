# ADR-067: Generator JPK_PKPIR (3) — roczny i na żądanie, archiwum plików JPK

- **Status:** Zaproponowany (do akceptacji właściciela; punkty do potwierdzenia: P-04, P-09, P-10, P-11 w BACKLOG)
- **Data:** 2026-12-16
- **Etap:** 07c
- **Decydujący:** właściciel projektu

## Kontekst

Księga KPiR (ADR-031, 066) ma od 2026 r. wzór z 19 kolumnami, a numeracja elementów K_n w JPK_PKPIR (3) nie odpowiada numerom kolumn wzoru
(`docs/ANALIZA-KPIR-2026.md` §3–4). JPK_PKPIR nie jest plikiem miesięcznym: **roczny** (za 2026 r. dla podatników z JPK_V7M do 30.04.2027, za 2027 r. dla pozostałych;
art. 24a ust. 1e ustawy o PIT, V-02) oraz **na żądanie** organu. Obowiązują: reguły jako dane z datą obowiązywania (ADR-021), księgowość append-only
(zamknięte okresy niemodyfikowalne), maksymalna modyfikowalność, tłumaczenia (ADR-064). Wysyłkę do MF realizuje później etap 07d (`IJpkGateway`, ADR-045);
tu: generacja, walidacja XSD, archiwizacja i ręczne oznaczenie wysłania (tryb awaryjny).

## Decyzja

1. **Schemat.** Pliki XSD MF (JPK_PKPIR (3), wzór 2024-10-30, przestrzeń `http://jpk.mf.gov.pl/wzor/2024/10/30/10302/`) leżą w `schemas/jpk/PKPIR/3/` (z `SOURCES.md`),
   są wbudowane w assembly Infrastructure i walidowane przez `XsdJpkSchemaValidator` bez dostępu do sieci (adresy `http://crd.gov.pl/…` rozwiązywane do zasobów po nazwie).
   Błąd XSD zwraca numer wiersza księgi (K_1). Plik niezgodny ze schematem nie jest zapisywany (`kpir.jpk_niezgodny_z_xsd`). Nowa wersja schematu = nowy katalog wersji
   i nowe rekordy reguł, bez edycji istniejących plików.
2. **Mapowanie kolumna → K_n jest danymi.** Pole `polaJpk` we wzorze `kpir.wzor` (2026: `K_1…K_17`, para `K_16A/K_16B`, identyfikator → `K_4A` kod kraju + `K_4B`)
   steruje budowniczym XML (`PkpirJpkBudowniczy`); w kodzie jest tylko struktura schematu (nazwy i kolejność elementów wiersza). Wzór bez `strukturaJpk` (np. 2025)
   daje `kpir.jpk_brak_mapowania`; zmiana wzoru w okresie → `kpir.jpk_zmiana_wzoru`.
3. **Reguła `kpir.jpk_pkpir`** (nowy rekord danych od 2026-01-01): kod formularza, `kodSystemowy` „JPK_PKPIR (3)”, wersja schematu „1-0”, wariant 3,
   przyczyny spisów z natury ujmowanych w `PKPIRSpis` oraz **uzupełnienia pól obowiązkowych** (`K_3A`, `K_5A`, `K_5B`) — wartość „Nie dotyczy”, gdy objaśnienia wzoru każą
   zostawić kolumnę pustą, a schemat wymaga min. 1 znaku (**P-04, wartość robocza**; brak wpisu w regule = błąd zamiast zgadywania; każde użycie daje ostrzeżenie).
4. **Pola rolnicze puste.** `Rolnik_PIT`, `K_9A`, `K_14A` i `SumaPrzychodow2` nie są wypełniane — broszura KAS: po rozporządzeniu z 6.09.2025 (Dz.U. 2025 poz. 1299) pola utraciły funkcję.
   `Kasowy_PIT` wynika z danych podatnika podanych przy generowaniu.
5. **Dwa tryby.** *Roczny* (cel 1 złożenie, cel 2 korekta): cały rok 1.01–31.12, wszystkie miesiące zamknięte/zablokowane, pusty bufor; pierwsze złożenie tylko do pierwszego
   oznaczenia jako wysłane, korekta tylko po wysłanym złożeniu. *Na żądanie* (cel 0): dowolny okres w obrębie jednego roku; otwarte miesiące i bufor to ostrzeżenia (P-10).
6. **PKPIRInfo** liczy wspólna logika rozliczenia rocznego (objaśnienie 22; te same reguły i funkcja `RozliczenieRoczne.ObliczDochod` co `GET /kpir/dochod`): P_1/P_2 = remanent
   początkowy/końcowy roku z zatwierdzonych spisów (brak = 0 + ostrzeżenie), P_3 = koszty uzyskania, P_4 = dochód. Dla okresu niepełnego remanent początkowy/końcowy
   uwzględnia się tylko, gdy okres zaczyna się 1.01/kończy 31.12 (ostrzeżenie `okres_niepelny`). Sumy kontrolne: `LiczbaWierszy`, `SumaPrzychodow` = Σ K_9. Pusta księga w okresie
   jest odrzucana (`kpir.jpk_pusta_ksiega`) — schemat wymaga `LiczbaWierszy` > 0 (P-11).
7. **Archiwum `PlikJpk` (`pliki_jpk`)** — agregat wspólny dla rodzin JPK (`Rodzaj` = PKPIR; V7, ST, EWP dojdą jako nowe klasy `IJpkGenerator`): treść XML (text, UTF-8), SHA-256,
   okres, cel, status Wygenerowany → Zatwierdzony → Wysłany | Zastąpiony, numer referencyjny i data wysłania wpisane przez użytkownika. Treść, skrót i okres są niezmienne
   (domena + wyzwalacz `pliki_jpk_ochrona` + CHECK-i), plik wysłany/zastąpiony jest w pełni niemutowalny, brak usuwania (wyjątek: `purge_tenant`). Nowa wersja za ten sam okres i cel
   zastępuje niewysłaną. Pobranie pliku jest komendą audytowaną (eksport danych), nagłówek `X-Content-SHA256`. RLS, filtr EF, kopia zapasowa (moduł `jpk`).
8. **Blokada księgi.** `IJpkBlokadaOkresu` (rejestr per rodzaj; dla PKPIR `PkpirJpkBlokadaOkresu`) sprawdza przy zatwierdzeniu i oznaczeniu wysłania, że roczny plik
   wciąż pokrywa zamkniętą księgę, a po oznaczeniu wysłania przenosi zamknięte miesiące okresu pliku w stan **Zablokowany** (odblokowanie tylko przez właściciela, ADR-031).
   Etap 07d użyje tego samego mechanizmu po `JpkPrzyjety`.
9. **Uprawnienia i API.** `jpk.odczyt`, `jpk.generuj`, `jpk.zatwierdz` (rejestr `IPermissionProvider`; Viewer: odczyt; Accountant: wszystkie). Trasy `/api/v1/kpir/jpk`:
   `POST pkpir` (Idempotency-Key, limit „heavy”), `GET`, `GET {id}`, `GET {id}/plik`, `GET {id}/walidacja`, `POST {id}/zatwierdz`, `POST {id}/oznacz-wyslany`.
   Dane podatnika wymagane w nagłówku (imię, nazwisko, data urodzenia, kod US, metoda kasowa) podaje wywołujący — brak ich w profilu firmy (O-07c-1).
10. **Tłumaczenia** `kpir-jpk` (pl/en): kody błędów, ostrzeżenia, uprawnienia. Ostrzeżenia zapisane w pliku są migawką tekstu w języku generującego.

## Alternatywy

| Alternatywa | Zalety | Wady | Powód odrzucenia |
|---|---|---|---|
| Klasy generowane z XSD (XmlSchemaClassGenerator) | typowane | zależność od generatora, mapowanie nadal ręczne, wzór jest danymi | `XDocument` + walidacja XSD wystarcza i trzyma mapowanie w danych |
| Plik w `IFileStorage` | mniejsza baza | kolejna zależność i spójność dwóch magazynów, szyfrowanie per plik | rząd MB, pełna transakcyjność i kopia zapasowa w jednej tabeli; migracja do storage możliwa (O-07c-3) |
| Wypełnianie pustych pól obowiązkowych na stałe w kodzie | prostsze | zgadywanie przepisu | reguła w danych + ostrzeżenie + P-04 |
| Generacja tylko z zamkniętych okresów także „na żądanie” | spójność | organ może żądać pliku w dowolnej chwili | ostrzeżenia zamiast blokady |

## Konsekwencje

- **Pozytywne:** nowy wzór/numeracja bez zmiany kodu; plik zawsze zgodny z XSD i z dochodem rocznym; niemutowalne archiwum; wysłanie blokuje księgę.
- **Negatywne / koszty:** wartość „Nie dotyczy” jest konwencją roboczą; brak ekranu SPA i wysyłki do MF (07d); dane podatnika wpisywane przy każdym generowaniu.
- **Egzekwowanie:** testy jednostkowe budowniczego (golden files: miesiąc typowy, storno, rok ze spisem; XSD każdego), integracyjne `JpkPkpirTests` (authz, walidacja, roczny vs `/kpir/dochod`,
  blokada, zastąpienie, idempotencja, ochrona bazy, kopia zapasowa), izolacja (`KpirJpkIsolation`), migawki OpenAPI i uprawnień.

## Źródła i data weryfikacji

| Źródło | URL / plik | Data weryfikacji | Uwagi |
|---|---|---|---|
| Schemat JPK_PKPIR (3) i słowniki | `docs/zrodla/jpk/PKPIR-3/*.xsd`, `schemas/jpk/PKPIR/3/` | 2026-12-16 | struktura, typy, ograniczenia długości, kolejność elementów |
| Broszura informacyjna KAS JPK_PKPIR (3) | `docs/zrodla/jpk/PKPIR-3/2026-12-15_broszura-JPK_PKPIR-3.pdf` | 2026-12-16 | tab. 2–9; pola rolnicze „nie należy uzupełniać”; cel złożenia 0/1/2 |
| Rozporządzenie MFiG KPiR, Dz.U. 2025 poz. 1299 | `docs/zrodla/kpir/` | 2026-12-16 | wzór 19 kolumn, objaśnienia 1, 5, 22 |
| Art. 24a ust. 1e ustawy o PIT (Dz.U. 2026 poz. 592) | `docs/zrodla/` | 2026-12-15 | obowiązek rocznego JPK_PKPIR (V-02, ANALIZA §5) |
