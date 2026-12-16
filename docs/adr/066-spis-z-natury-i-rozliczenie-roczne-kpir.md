# ADR-066: Spis z natury, dochód roczny, wskaźnik kosztów ubocznych i zamknięcie roku księgi KPiR

- **Status:** Zaproponowany (do akceptacji właściciela; punkty do potwierdzenia: P-07, P-08 w BACKLOG)
- **Data:** 2026-12-16
- **Etap:** 07b-2
- **Decydujący:** właściciel projektu

## Kontekst

Etap 07a-1 (ADR-031) dał rdzeń księgi niezależny od faktur. Etap 07b-2 domyka księgę o to, czego wymaga rozporządzenie w sprawie prowadzenia KPiR
(Dz.U. 2025 poz. 1299 od 2026 r.; Dz.U. 2019 poz. 2544 do 2025 r.): spis z natury (§ 20–22), objaśnienia 21–24 (wskaźnik kosztów ubocznych, dochód roczny
z przykładem liczbowym), wydruk z sumami (objaśnienie 19) i zamknięcie roku. Obowiązują: reguły podatkowe jako dane z datą obowiązywania (ADR-021),
księgowość append-only, maksymalna modyfikowalność, tłumaczenia (ADR-064), raporty jako rejestr (ADR-050).

## Decyzja

1. **`SpisZNatury` (`kpir_spisy`)** — agregat z pozycjami w `jsonb` (lista zamknięta po zatwierdzeniu, do 5000 pozycji). Przyczyna spisu pochodzi ze słownika
   danych `kpir.przyczyny_spisu_z_natury` (§ 20), metoda wyceny pozycji ze słownika `kpir.metody_wyceny_spisu` (§ 22 ust. 1, 3, 4, 8; flagi danych:
   wymagana cena zakupu przy wycenie niższej, wymagany koszt materiałów przy produkcji niezakończonej, stosowanie wskaźnika kosztów ubocznych).
   **Towary obce** (§ 21 ust. 3) to pozycje tylko ilościowe z właścicielem, bez ceny i metody. Wartość spisu = suma pozycji − pomniejszenia z § 22 ust. 5
   (pkt 1: art. 22p; pkt 2: nieuregulowane koszty z art. 22 ust. 4a/4b) — kwoty podaje użytkownik (automat z rozrachunków 11a → BACKLOG).
2. **Termin wyceny** — zatwierdzenie wymaga daty zakończenia i daty wyceny nie później niż `kpir.spis_termin_wyceny_dni` (14) po zakończeniu (§ 22 ust. 7); daty
   z przyszłości są odrzucane. Zatwierdzony spis jest niezmienialny (domena + wyzwalacz `kpir_spisy_ochrona`); `otworz` cofa zatwierdzenie tylko, gdy wartość nie
   została wpisana do księgi.
3. **Wpis do księgi (§ 22 ust. 6)** — `wpisz-do-ksiegi` tworzy zapis zbiorczy w buforze: opis „Spis z natury na dzień …”, wartość w **kolumnie wolnej wzoru**
   (kol. 17 od 2026, kol. 15 do 2025; pole znajdowane po grupie wzoru, nie po numerze). Kolumna wolna nie wchodzi do sum kol. 9–16 i dochodu, więc zapis nie wpływa
   na rozliczenie — dochód liczy się z zatwierdzonych spisów. Spis zerowy nie wymaga wpisu. Powiązanie spis → zapis: `wpis_kpir_id` z kluczem obcym
   `DEFERRABLE INITIALLY DEFERRED ON DELETE SET NULL` (usunięcie zapisu z bufora uwalnia spis). **Decyzja do potwierdzenia (P-07):** wybór kolumny wolnej jako
   miejsca wpisu — rozporządzenie nie wskazuje kolumny dla wartości spisu.
4. **Dochód roczny (objaśnienie 22)** i **wskaźnik kosztów ubocznych (objaśnienie 21)** — czyste funkcje domeny (`RozliczenieRoczne`); *które pola wzoru* i *które spisy
   są remanentem* określa reguła `kpir.rozliczenie_roczne` (pola `przychod_razem`, `zakup_towarow`, `koszty_uboczne`, `wydatki_razem`; remanent początkowy: spis „koniec
   roku” roku poprzedniego, a gdy go brak — „początek roku”, potem „rozpoczęcie działalności” (§ 20 ust. 2); końcowy: „koniec roku”, „likwidacja”). Wersje reguły:
   2020–2025 (Dz.U. 2019 poz. 2544) i od 2026 (Dz.U. 2025 poz. 1299). Test referencyjny: przykład z objaśnienia 24 (dochód **70 335,74 zł**; koszty 385 265,01 zł) —
   zweryfikowany w tekstach obu rozporządzeń (`docs/zrodla/kpir/`). Wynagrodzenia w naturze ujęte w innych kolumnach podaje użytkownik (nie wynikają z zapisów).
   Brak spisu → remanent 0 i flagi `brakSpisuPoczatkowego`/`brakSpisuKoncowego` (ostrzeżenie, nie błąd).
5. **Zamknięcie roku** (`POST /kpir/lata/{rok}/zamknij`, `kpir.okresy`) — rok musi być zakończony (po 31 grudnia), bufor pusty we wszystkich miesiącach, zatwierdzony spis na
   koniec roku albo jawne `bezSpisu` (podatnik bez zapasów); otwarte miesiące przechodzą w stan zamknięty (zablokowane zostają), odpowiedź zawiera dochód roczny. Operacja jest
   idempotentna i audytowana; odblokowanie — istniejącą ścieżką odblokowania miesiąca (właściciel, step-up). Brak osobnej tabeli „rok zamknięty” (migawka wyniku → BACKLOG).
6. **Wydruk księgi i spisu jako raporty** (`kpir.ksiega`, `kpir.spis`; `IReportDefinition`, ADR-050): kolumny z wzoru obowiązującego w danym roku, po każdej stronie
   (`wierszeNaStronie`) suma strony, po miesiącu suma miesiąca, opcjonalnie „od początku roku do poprzedniego miesiąca” i „razem od początku roku” (objaśnienie 19; kol. B+R tylko
   w sumie rocznej). Eksport CSV/XLSX przez istniejące eksportery (uprawnienie `raporty.eksport`, audyt eksportu). PDF graficzny wg wzoru — BACKLOG.
7. **Uprawnienia:** nowe `kpir.spis` (sporządzanie, zatwierdzanie, wpis do księgi); odczyt — `kpir.odczyt`; zamknięcie roku — `kpir.okresy`. Żadne z nowych żądań nie jest
   dostępne kluczem API (poza MCP z tokenem użytkownika).
8. **Dane i izolacja:** `kpir_spisy` z RLS (`TenantRls`), filtrem EF, kopią zapasową (`kpir_spisy`, moduł `kpir_spisy`) i wyzwalaczem chroniącym zatwierdzony spis także przed
   bezpośrednim SQL (wyjątek: `purge_tenant`).

## Alternatywy

| Alternatywa | Zalety | Wady | Powód odrzucenia |
|---|---|---|---|
| Pozycje spisu w osobnej tabeli | zapytania po pozycjach | kolejna tabela/RLS/backup, brak potrzeby zapytań po pozycjach | pozycje są niezmienne po zatwierdzeniu i czytane zawsze z nagłówkiem |
| Wzór dochodu w kodzie | prostsze | zmiana numeracji kolumn (17→19) wymagałaby kodu; sprzeczne z ADR-021 | reguła `kpir.rozliczenie_roczne` z kodami pól wzoru |
| Spis wpisywany do księgi automatycznie | mniej klików | brak kontroli okresu, Lp nadawana bez wiedzy użytkownika | zapis trafia do bufora jak każdy inny |
| Zamknięcie roku bez spisu zawsze dozwolone | prostsze | łatwo pominąć obowiązek z § 20 ust. 1 | wymagany spis albo jawne `bezSpisu` |

## Konsekwencje

- **Pozytywne:** nowy wzór/numeracja kolumn bez zmiany kodu; dochód roczny zgodny z przykładem z rozporządzenia; spis chroniony w domenie i w bazie; wydruk i CSV bez osobnego kodu eksportu.
- **Negatywne / koszty:** pomniejszenia z § 22 ust. 5 i wynagrodzenia w naturze wpisuje użytkownik; brak PDF wzoru graficznego i ekranu SPA (BACKLOG O-07b2-*).
- **Egzekwowanie:** testy domeny (`SpisZNaturyTests`, w tym przykład z obj. 24), integracyjne (`SpisyKpirTests`: authz, walidacja, przepływ, dochód 70 335,74, zamknięcie roku, wydruk,
  CSV, kopia zapasowa, ochrona bazy), izolacja (`KpirSpisIsolation`), kompletność kopii, migawka OpenAPI i katalog uprawnień.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| Rozporządzenie MFiG w sprawie prowadzenia KPiR, Dz.U. 2025 poz. 1299 | `docs/zrodla/kpir/2026-12-15_rozporzadzenie-kpir-DU-2025-1299.pdf` | 2026-12-16 | § 20–22, objaśnienia 19, 21–24 (przykład: dochód 70 335,74 zł) |
| Rozporządzenie MF w sprawie prowadzenia KPiR, Dz.U. 2019 poz. 2544 (zm. 2024 poz. 1744) | `docs/zrodla/kpir/2026-12-15_rozporzadzenie-kpir-DU-2019-2544.pdf` | 2026-12-16 | § 24–26 (spis, wycena, termin 14 dni), objaśnienia 21–24 — wersje reguł dla lat 2020–2025 |
