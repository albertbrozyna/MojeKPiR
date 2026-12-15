# Plan funkcji dla JDG — co dodać do MojeKPiR

Data: 2026-12-15. Uzupełnienie obecnego PLAN.md. Cel: pełne pokrycie podstawowej działalności JDG
(CLAUDE.md „Cel produktu”) dla czterech profili:

- **VAT-czynny** (JPK_V7M/V7K, KSeF, często KPiR + skala/liniowy),
- **zwolniony z VAT** (art. 113 lub przedmiotowo — mało deklaracji, ale pułapki: import usług, WNT),
- **ryczałt** (ewidencja przychodów, JPK_EWP),
- **z pracownikami/zleceniobiorcami** (płace, PIT-4R/PIT-11, ZUS RCA).

Wszystkie wartości przepisów (stawki, limity, terminy) — wyłącznie po weryfikacji w źródłach (V-xx).

Legenda priorytetu: **P1** — bez tego JDG nie rozliczy się w programie; **P2** — duża wygoda/oszczędność czasu,
częsty przypadek; **P3** — nisza lub „na później”.

## 1. Mapa: co ma MojeKPiR i czego brakuje

| Obszar | MojeKPiR dziś | Luka |
|---|---|---|
| KPiR | plan 07a–07d | cały moduł — `ANALIZA-KPIR-2026.md` §8 |
| Ewidencja VAT | plan 08a/08b | VAT-ZD, VAT-9M/VAT-8, proporcja, OSS — brak w planie |
| PIT przedsiębiorcy | plan 09b/09c | zeznanie roczne (PIT-36/36L/28 + załączniki) — brak etapu |
| ZUS przedsiębiorcy | plan 09a | eksport KEDU (DRA/RCA), zgłoszenia, roczne rozliczenie zdrowotnej |
| Płace | brak | moduł „mini-płace” dla 1–5 osób |
| Środki trwałe i wyposażenie | plan 10a | **ewidencja wyposażenia** — brak |
| Pojazdy | plan 10b | — |
| Delegacje | brak | **rozliczenie podróży służbowych** (KPiR §8 ust. 2 pkt 4, ust. 3) |
| Kasa i bank | 11a–11c (11b-core zrobiony) | **raport kasowy KP/KW** — brak |
| Handel i magazyn | 05a–05c, 32–33 | **import raportów fiskalnych**, magazyn → spis z natury |
| RMK | brak | rozliczenie kosztów w czasie (kol. 17 KPiR, art. 22 ust. 5d) |
| Różnice kursowe | 11a (V-12/V-30) | generator wpisów KPiR |
| CRM / zadania / obieg | 12b (kalendarz), 38 (biuro) | obieg akceptacji kosztów (opcja) |
| e-Sprawozdania, CIT, akcyza, PFRON, podatek od nieruchomości | — | poza JDG/KPiR (P3 lub poza zakresem) |
| Agent AI | 29 (agent), 17a (OCR) | — |

### Już zaplanowane w PLAN.md (dla porządku — nie duplikujemy)

| Etap | Funkcja | Stan |
|---|---|---|
| 04b | **Biała lista VAT** (status VAT kontrahenta, rachunki z wykazu, dowód sprawdzenia z identyfikatorem zapytania), **VIES**, cache i tryb offline, ostrzeżenia o rachunkach | do zrobienia (V-13) |
| 11a | Rozrachunki, płatności, kompensaty, noty odsetkowe, wezwania, limit płatności gotówkowych, różnice kursowe | do zrobienia (V-20, V-30) |
| 11b | Import wyciągów (MT940, CSV — rejestr parserów) + automatyczne parowanie z rozrachunkami | rdzeń importu zrobiony (11b-core); parowanie = 11b-2 |
| 11c | **Paczki przelewów** (Elixir-O), **split payment (MPP)**, przelew na mikrorachunek podatkowy, **weryfikacja białej listy przed zapłatą** (konfigurowalnie jako obowiązkowy krok), numer KSeF w tytule | do zrobienia (V-19, V-13, V-27) |
| 05a–05d, 06a–06c | Faktury, korekty, waluty, MPP na fakturze, KSeF (wysyłka, odbiór zakupów, tryb offline) | 05a-1 zrobiony; reszta zablokowana V-07/V-25 (do odblokowania przez API ELI) |

Powiązanie z KPiR: do końca 2026 r. zapłata na rachunek spoza białej listy lub bez MPP skutkuje korektą kosztów
(art. 22p ustawy o PIT); od 2027 r. zostaje tylko zapłata bez rachunku płatniczego (Dz.U. 2026 poz. 1371). Dlatego
11a/11c powinny generować wpis korygujący KPiR (`IGeneratorWpisowKpir`) — kontrola z datą obowiązywania jako reguła.

## 2. Propozycje nowych etapów

### Dla wszystkich JDG

| Etap | Funkcja | Dla kogo | Prio | Weryfikacja | Uwagi projektowe |
|---|---|---|---|---|---|
| **40** | **Zeznanie roczne PIT** (PIT-36 / PIT-36L / PIT-28 z załącznikami, np. PIT/B, PIT/O) — wypełnienie z KPiR/ewidencji, zaliczek i składek, eksport XML e-Deklaracje, podgląd | wszyscy | P1 | wzory formularzy i XSD (nowe V-31) | formularz jako dane (pola, mapowanie z rejestru źródeł), nowy rok = nowe dane; zależny od 09b/09c/16a |
| **41** | **Ewidencja wyposażenia** (składniki niezaliczone do ŚT, powiązanie z wpisem KPiR kol. 15, likwidacja) | KPiR | P2 | próg i zakres obowiązku w ustawie o PIT (V-11) | encja rozszerzalna (pola własne), import z dokumentów zakupu |
| **42** | **Delegacje** — rozliczenie podróży służbowej (właściciel i pracownicy): diety krajowe/zagraniczne, ryczałty, noclegi, przejazdy, dowód wewnętrzny z danymi §8 ust. 3 rozporządzenia KPiR → wpis KPiR | wszyscy | P2 | rozporządzenia o należnościach z tytułu podróży (stawki per kraj z datą) — nowe V-32 | stawki jako reguły z historią |
| **43** | **Raport kasowy** (KP/KW, stan kasy, kasa walutowa), powiązanie z rozrachunkami 11a i limitem płatności gotówkowych | wszyscy z gotówką | P2 | V-20 (limit) | numeracja z 05a, raporty z 12a |
| **44** | **Kasy fiskalne** — import raportów dobowych/miesięcznych (plik/CSV, później sterowniki jako plugin), korekty (§12 rozporządzenia KPiR), oznaczanie faktur do paragonów (bez podwójnego ujęcia) | handel B2C | P2 | rozporządzenie o kasach (V-33) | parser = nowa klasa `IFiscalReportParser` (plugin), jak parsery wyciągów |
| **45** | **RMK / koszty w czasie** — rozliczanie kosztów dotyczących wielu okresów (np. ubezpieczenie roczne), wpisy w kol. 17 lub rozkład miesięczny wg wybranej metody | KPiR | P3 | art. 22 ust. 5c–5d, 6 (V-17) | generator wpisów `IGeneratorWpisowKpir` |
| **46** | **Pulpit przedsiębiorcy** — wynik narastająco, prognoza zaliczki PIT i VAT do zapłaty, terminy, należności przeterminowane, limit metody kasowej / zwolnienia VAT / ryczałtu kwartalnego (licznik do progu) | wszyscy | P2 | progi z reguł (V-07, V-08, V-14) | kafelki z rejestru (plugin może dodać własne), układ edytowalny (ADR-062) |

### VAT-czynni

| Etap | Funkcja | Prio | Weryfikacja | Uwagi |
|---|---|---|---|---|
| 08a (rozszerzenie) | **Proporcja i prewspółczynnik** (działalność mieszana: sprzedaż zwolniona + opodatkowana; korekta roczna) | P2 | art. 86 ust. 2a, 90, 91 ustawy o VAT (V-07) | — |
| **47** | **Ulga na złe długi VAT** (korekta należnego przez wierzyciela, zwiększenie przez dłużnika; zawiadomienie VAT-ZD) — powiązanie z rozrachunkami 11a | P2 | art. 89a–89b ustawy o VAT (V-34) | ta sama mechanika „zdarzenie płatności → korekta” co art. 22p w PIT |
| 08b (rozszerzenie) | **Oznaczenia KSeF w JPK_V7** (numer KSeF, oznaczenia OFF/BFK/DI) z kontrolą spójności | P1 | specyfikacja JPK_V7(3) (V-03) | — |
| **48** | **OSS/IOSS** (sprzedaż wysyłkowa B2C w UE, usługi elektroniczne) — ewidencja i deklaracja VIU-DO | P3 | dział XII ustawy o VAT (V-35) | dla e-commerce |
| 08a (rozszerzenie) | **Korekta kosztów o odliczony VAT po utracie zwolnienia** (obj. 15 wzoru KPiR, art. 113 ust. 5 ustawy o VAT) | P2 | zweryfikowane w rozporządzeniu KPiR; art. 113 (V-07) | automatyczny wpis korygujący KPiR po zmianie statusu VAT |
| 10b | VAT-26 i odliczenie 50/100% dla pojazdów | P1 (z autem) | V-10 | już w planie |

### Zwolnieni z VAT

| Etap | Funkcja | Prio | Weryfikacja | Uwagi |
|---|---|---|---|---|
| **49** | **VAT-9M i VAT-8** — import usług (np. reklamy online, oprogramowanie z UE) i WNT przez podatnika zwolnionego: wykrywanie z dokumentu zakupu (kraj sprzedawcy, rodzaj), wyliczenie i deklaracja, przypomnienie o rejestracji VAT-UE | P1 dla zwolnionych | art. 28b, 97, 99 ust. 8–9 ustawy o VAT (V-36) | częsty błąd małych JDG |
| 46 | **Licznik limitu zwolnienia podmiotowego** (sprzedaż narastająco vs limit z reguły, ostrzeżenia, data utraty zwolnienia) | P1 | V-07 (`vat.limit_zwolnienia_podmiotowego`) | element pulpitu + reguła domenowa |

### Ryczałt

| Etap | Funkcja | Prio | Weryfikacja | Uwagi |
|---|---|---|---|---|
| 16a | Ewidencja przychodów wg **rozporządzenia Dz.U. 2025 poz. 1294** (od 2026) | P1 | V-14 (źródło już w `docs/zrodla/ryczalt/`) | ten sam mechanizm wpisów co KPiR, inne kolumny (stawki) → wzór jako dane |
| 16b | JPK_EWP(4) roczny + na żądanie (te same daty startu co e-KPiR) | P1 | V-14 | jak 07c |
| 40 | PIT-28 z ewidencji | P1 | V-31 | |

### Z pracownikami / zleceniobiorcami

| Etap | Funkcja | Prio | Weryfikacja | Uwagi |
|---|---|---|---|---|
| **50** | **Mini-płace**: umowy (praca, zlecenie, dzieło), lista płac, składki, zaliczki PIT, wypłata → wpis KPiR kol. 14 i 15 (składki pracodawcy), PIT-11/PIT-4R, PPK (opcja) | P2 | ustawa o PIT (art. 31–42), ustawa o SUS, PPK (V-37) | duży moduł — najpierw zlecenie/dzieło (najczęstsze w JDG), etat później |
| 09a (rozszerzenie) | **Eksport KEDU** (DRA, RCA dla właściciela i osób współpracujących), roczne rozliczenie składki zdrowotnej, zgłoszenia ZUA/ZZA/ZWUA | P1 | V-09 + specyfikacja KEDU (V-38) | — |

## 3. Kolejność (rekomendacja)

1. **KPiR** wg `ANALIZA-KPIR-2026.md` §8 (07a-0 → 07a-1 → 07b-2 → 07c) — VAT-owcy z JPK_V7M muszą wysłać
   e-KPiR za 2026 do 30.04.2027.
2. **Weryfikacja VAT (V-07, V-25)** — źródła są teraz osiągalne z sesji (API ELI) → 05a-2 faktura → 07a-2.
3. **09a/09b + 40** (ZUS, zaliczki, zeznanie roczne) — zamyka rozliczenie roku.
4. **08a/08b + 49** (VAT, JPK_V7, VAT-9M/VAT-8), potem **46** (pulpit z licznikami limitów).
5. **41, 42, 43, 44** (wyposażenie, delegacje, kasa, kasy fiskalne) — w dowolnej kolejności, małe etapy.
6. **47, 50, 45, 48** — wg zapotrzebowania.

Każdy nowy etap stosuje zasady z CLAUDE.md: elementy jako dane/rejestry (typy dokumentów, formularze,
stawki), edytor układu na każdym ekranie, i18n od początku, działanie w modelu biura rachunkowego, testy authz
/ izolacji / walidacji, reguły podatkowe tylko po weryfikacji źródeł.

## 4. Nowe zadania weryfikacji (do `docs/ZRODLA.md`)

| ID | Temat | Etap |
|---|---|---|
| V-31 | Wzory i XSD zeznań PIT-36, PIT-36L, PIT-28 (+ załączniki) na dany rok | 40 |
| V-32 | Należności z tytułu podróży służbowych (diety krajowe i zagraniczne, ryczałty) | 42 |
| V-33 | Kasy rejestrujące — raporty fiskalne (rozporządzenie o kasach), zakres danych | 44 |
| V-34 | Ulga na złe długi VAT (art. 89a–89b), VAT-ZD | 47 |
| V-35 | OSS/IOSS (dział XII ustawy o VAT), VIU-DO | 48 |
| V-36 | Import usług i WNT u podatnika zwolnionego, VAT-9M, VAT-8, VAT-UE | 49 |
| V-37 | Płace: zaliczki PIT od wynagrodzeń, składki, PIT-11/PIT-4R, PPK | 50 |
| V-38 | Specyfikacja KEDU (DRA, RCA), zgłoszenia ZUS | 09a |
