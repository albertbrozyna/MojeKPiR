# Analiza przepisów KPiR (stan 2026)

Data: 2026-12-15. Zakres: podatkowa księga przychodów i rozchodów (KPiR) dla JDG — wzór księgi, zasady zapisów,
spis z natury, JPK_PKPIR, przepisy ustawy o PIT, z których korzysta księga. Wynik: wymagania dla MojeKPiR
i plan pracy (§8).

## 1. Metoda i źródła

- **Źródła pierwotne** (wartości przepisów bierzemy tylko stąd — CLAUDE.md „Nie zgaduj przepisów”):
  - Rozporządzenie Ministra Finansów i Gospodarki z 6.09.2025 r. w sprawie prowadzenia podatkowej księgi
    przychodów i rozchodów, **Dz.U. 2025 poz. 1299**, w mocy od **2026-01-01** (zastępuje Dz.U. 2019 poz. 2544).
    Pobrane z API ELI Sejmu: `https://api.sejm.gov.pl/eli/acts/DU/2025/1299/text.pdf`, kopia:
    `docs/zrodla/kpir/2026-12-15_rozporzadzenie-kpir-DU-2025-1299.pdf`.
  - Schemat **JPK_PKPIR (3)**, przestrzeń `http://jpk.mf.gov.pl/wzor/2024/10/30/10302/`, z
    `https://www.gov.pl/attachment/70b78fa0-9183-400d-a967-eeacdcb87e57` + importowane schematy CRD
    (`StrukturyDanych_v10-0E`, `ElementarneTypyDanych_v10-0E`, `KodyKrajow_v10-0E`, `KodyUrzedowSkarbowych_v8-0E`).
    Kopia: `docs/zrodla/jpk/PKPIR-3/`.
  - Ustawa o PIT i przepisy przejściowe — §5 (wynik osobnego przeglądu, źródła w tabeli §5.6).
- Wartości przepisów pochodzą wyłącznie ze źródeł pierwotnych.

## 2. Rozporządzenie KPiR 2026 (Dz.U. 2025 poz. 1299) — wymagania dla systemu

| § | Treść (skrót) | Wymaganie dla MojeKPiR |
|---|---|---|
| 3 | Księgę prowadzą osoby fizyczne, spółki cywilne/jawne osób fizycznych, partnerskie, przedsiębiorstwa w spadku — wg wzoru z załącznika | Wzór jako dane z datą obowiązywania (`kpir.wzor`, wersja 2026) |
| 4 ust. 1–3 | Księga rzetelna i niewadliwa (wg wzoru i objaśnień) | Walidacje zgodności z objaśnieniami (§3) |
| 4 ust. 4–5 | Księga nadal rzetelna m.in. gdy błędne/niewpisane przychody ≤ **0,5 %** przychodu; gdy błędy poprawiono przed kontrolą lub w terminie art. 62 ust. 4 ustawy o KAS | Raport „zdrowie księgi” (etap 20) — informacyjny; nie blokuje |
| 5 | Zbroszurowanie i numeracja kart — tylko księga papierowa | Nie dotyczy (program) |
| 6 ust. 1 | Zapisy **po polsku i w PLN** | Kwoty KPiR zawsze PLN; opisy wpisu po polsku niezależnie od języka UI (i18n nie tłumaczy treści księgi) |
| 6 ust. 2 | Poprawki: (1) wpisanie **nowej treści zapisu** (w programie) lub (2) wprowadzenie dowodu korygującego; zapisy zmniejszające ze **znakiem minus** | Zgodne z append-only: korekta treści = nowa wersja zapisu z historią (audyt), korekta kwot = wpis korygujący/storno z minusem. Decyzja → ADR-031 |
| 6 ust. 3 | Dowody: faktury (też VAT RR, rachunki, dokumenty celne); dowody z art. 22p (min. dane a–d); inne dowody (min. dane a–d i numer wiążący z zapisem) | Rejestr typów dowodów z wymaganymi polami (typy dokumentów jako dane — zasada modyfikowalności) |
| 6 ust. 4 | Dowód po polsku; kwota tylko w walucie obcej → przeliczenie na PLN wg ustawy o PIT, wynik na dowodzie lub w załączniku | Przeliczenie (kurs, data kursu, źródło) zapisane w dokumencie i drukowane w załączniku — zależne od V-12/V-30 |
| 6 ust. 5 | Zmniejszenie kosztów z art. 22p — zapis ze znakiem minus | Wpis typu „korekta 22p” (minus) generowany z rozrachunków (11a) |
| 6 ust. 6–7 | Poprawki dowodów: skreślenie z zachowaniem czytelności; dowody obce i wysłane własne — tylko notą/dowodem korygującym | Dokument zatwierdzony niemodyfikowalny; korekta = nota/korekta (05b) |
| 7 | Dowodami są też noty księgowe, dowody opłat pocztowych i bankowych, inne dowody opłat | Typy dokumentów: NOTA, dowód opłaty |
| 8 ust. 1–3 | **Dowody wewnętrzne** — zamknięta lista 8 przypadków (m.in. skup od rolników, diety i podróże służbowe, media w części firmowej, opłaty sądowe/notarialne, parkowanie); delegacja: imię i nazwisko, cel, miejscowość, godziny/dni, stawka i wartość diet | Typ „Dowód wewnętrzny” z **wymaganym wyborem podstawy z listy §8 ust. 2** (słownik jako dane) i walidacją pól delegacji |
| 8 ust. 4 | Paliwo za granicą — paragon/dowód kasowy z danymi + dopisek na odwrocie | Typ dowodu „paragon zagraniczny” z wymaganymi polami |
| 9 | Dostawa przed fakturą → **opis dostawy** jako podstawa zapisu; po otrzymaniu faktury uzupełnienie o numer (dla KSeF — numer KSeF); różnica wpisywana w dniu otrzymania faktury | Typ „Opis dostawy” + powiązanie z późniejszą fakturą (KSeF 06c) i automatyczny wpis różnicy |
| 10 | Wydatki wpisywane wg zasad potrącania kosztów z ustawy o PIT | Strategia metody ujęcia kosztów (07b) — §5 |
| 11 | Przychody: z faktur i raportów fiskalnych **do 20. dnia następnego miesiąca**; dowód wewnętrzny dzienny — raz dziennie po zakończeniu dnia; zestawienie sprzedaży — do 20. dnia, **jedną pozycją na koniec miesiąca** | Kontrola terminów zapisów (ostrzeżenia) + kalendarz (12b); typ wpisu zbiorczego z zestawienia |
| 12 | Kasa fiskalna: zapisy z raportów dobowych (lub miesięcznych na koniec miesiąca) skorygowanych; **nie wpisuje się faktur do paragonów** już ujętych na kasie; korekty z ewidencji lub dowodu wewnętrznego (min. dane, znak minus) | Raport fiskalny jako typ dokumentu; flaga „faktura do paragonu” wyłącza wpis do KPiR |
| 13 | Podatnicy z art. 84 ustawy o VAT mogą wpisywać przychód z VAT i pomniejszać o VAT należny na koniec miesiąca | Opcja firmy + wpis korygujący na koniec miesiąca (niska pilność; do potwierdzenia zakresu art. 84 — BACKLOG) |
| 14 | Pozostałe przychody — do 20. dnia następnego miesiąca | Jak §11 |
| 16 | Kantor — zapisy z ewidencji kupna/sprzedaży wartości dewizowych | Poza zakresem v1 (BACKLOG) |
| 17–18 | **Zestawienie (ewidencja) sprzedaży**: Lp, data przychodu nieudokumentowanego fakturą, kwota; wpisy raz dziennie; nie dotyczy podatników z kasą fiskalną | Osobna ewidencja `ZestawienieSprzedazy` (nowy moduł) + zbiorczy wpis miesięczny do KPiR |
| 19 | Założenie księgi (i zestawienia) na 1 stycznia lub dzień rozpoczęcia działalności | Otwarcie roku/księgi w 07a, data z profilu firmy (03b) |
| 20 | **Spis z natury**: 1 stycznia, koniec roku, rozpoczęcie działalności, utrata ryczałtu, zmiana wspólnika/proporcji, likwidacja; spis 31.12 zastępuje spis 1.01; spisy miesięczne i zarządzone przez naczelnika US też wpisuje się do księgi | `SpisZNatury.Przyczyna` = słownik jako dane z tymi przyczynami |
| 21 | Zawartość spisu: właściciel, data, Lp pozycji, opis, jm, ilość, cena, wartość, suma, klauzula „Spis zakończono na pozycji …”, podpis; wyjątki (księgarnie, kantor, rolnictwo); towary poza zakładem i towary obce (tylko ilościowo, z właścicielem) | Pozycje spisu: pole `Obcy` (bez wyceny, z właścicielem), wydruk z klauzulą |
| 22 | Wycena: cena zakupu/nabycia albo niższa rynkowa; wyroby własne — koszt wytworzenia; odpady — oszacowanie; produkcja w toku w usługach ≥ koszt materiałów; wycena **≤ 14 dni** od zakończenia spisu; pomniejszenia o 22p i o nieuregulowane koszty z art. 22 ust. 4a/4b; przy wycenie niższej — pokazać też cenę zakupu | Metoda wyceny per pozycja, kontrola 14 dni, pomniejszenia z rozrachunków, kolumna „cena zakupu” przy obniżeniu |
| 23–24 | Wnioski i zwolnienia z § 4 starego rozporządzenia — przepisy dotychczasowe | Nie dotyczy |

## 3. Wzór księgi od 2026 r. (załącznik) — 19 kolumn

| Kol. | Nazwa | Objaśnienie (skrót) | JPK_PKPIR(3) |
|---|---|---|---|
| 1 | Lp. | liczba porządkowa zapisów | K_1 |
| 2 | Data zdarzenia gospodarczego | data z dowodu; przy metodzie kasowej (art. 14c) / art. 22 ust. 4a–4b — data powstania przychodu / potrącenia kosztu | K_2 |
| 3 | Numer identyfikujący fakturę w KSeF | numer KSeF, jeśli faktura z KSeF | K_3B (wzorzec `TNumerKSeF`) |
| 4 | Numer dowodu księgowego | inny numer dowodu | K_3A (wymagany) |
| 5 | Identyfikator podatkowy kontrahenta | **z kodem kraju**; jeśli wpisany — nie wypełnia się kol. 6–7 | K_4A (kod kraju), K_4B |
| 6 | Imię i nazwisko (nazwa firmy) | jw.; nie dla dowodu wewnętrznego i raportów fiskalnych | K_5A (**wymagany w JPK**) |
| 7 | Adres | jw. | K_5B (**wymagany w JPK**) |
| 8 | Opis zdarzenia gospodarczego | zwięźle | K_6 |
| 9 | Wartość sprzedanych towarów i usług | | K_7 |
| 10 | Pozostałe przychody | np. zbycie składników, kary umowne, wynagrodzenie płatnika | K_8 |
| 11 | Razem przychód (9+10) | | K_9 |
| 12 | Zakup towarów handlowych i materiałów wg cen zakupu | | K_10 |
| 13 | Koszty uboczne zakupu | transport, załadunek, ubezpieczenie w drodze | K_11 |
| 14 | Wynagrodzenia w gotówce i w naturze | brutto, także zlecenia i dzieło | K_12 |
| 15 | Pozostałe wydatki | m.in. amortyzacja, składki ZUS pracowników, PPK, FP/FS/FGŚP, wyposażenie | K_13 |
| 16 | Razem wydatki (14+15) | | K_14 |
| 17 | (wolna) | inne zdarzenia; wydatki dotyczące przychodów następnych okresów | K_15 („pole wolne”) |
| 18 | Koszty B+R (art. 26e) — opis kosztu, wartość | wszystkie koszty B+R; suma roczna | K_16A, K_16B (para opcjonalna — obie albo żadna) |
| 19 | Uwagi | m.in. zaliczki, opakowania zwrotne, **przychody faktycznie otrzymane** (limit 200 000 euro dla kwartalnego ryczałtu), podatek tonażowy | K_17 |

Objaśnienia ogólne: przy zapisach z zestawienia sprzedaży, ewidencji kantorowej i kas fiskalnych **nie wypełnia się
kol. 3–7** (obj. 1); po miesiącu sumy kol. 9–16, opcjonalnie narastająco (obj. 19); bez sum narastających —
zestawienie roczne (obj. 20); przy przekroczeniu limitu zwolnienia z VAT (art. 113 ust. 5) korekta kosztów o
odliczony VAT (obj. 15); dochód roczny = kol. 11 − [spis początkowy + kol. 12 + kol. 13 − spis końcowy + kol. 16
− wynagrodzenia w naturze ujęte w innych kolumnach] (obj. 22–24, z przykładem liczbowym do testu
referencyjnego); wskaźnik kosztów ubocznych = kol. 13 × 100 / kol. 12 (obj. 21).

**Różnice względem wzoru 2019 (Dz.U. 2019 poz. 2544 z nowelizacją Dz.U. 2024 poz. 1744, obowiązywał do
31.12.2025 — potrzebny dla danych 2025):** wzór 2019 miał 17 kolumn (1 Lp, 2 data, 3 nr dowodu, 4–5 kontrahent,
6 opis, 7–9 przychody, 10–14 wydatki, 15 wolna, 16 B+R, 17 uwagi) oraz **osobny wzór dla rolników**
(załącznik nr 2, 7 kolumn). Wzór 2026 dodaje kolumnę numeru KSeF (3) i identyfikatora podatkowego z kodem
kraju (5), przenumerowuje pozostałe (+2) i **nie ma wzoru dla rolników**. Nowelizacja 2024 wprowadziła daty i
numery dla metody kasowej (obj. 3–4) oraz limit 200 000 euro w uwagach — przeniesione do wzoru 2026.
**Numeracja pól JPK_PKPIR(3) (K_1…K_17) odpowiada wzorowi 2019**, a nie 2026 (KSeF i identyfikator są
podpolami K_3B, K_4A/K_4B) — mapowanie z tabeli wyżej musi być danymi, nie założeniem „K_n = kolumna n”.

## 4. JPK_PKPIR (3) — obserwacje ze schematu

- `KodFormularza` = `JPK_PKPIR`, `kodSystemowy="JPK_PKPIR (3)"`, `wersjaSchemy="1-0"`, `WariantFormularza` = 3.
- `CelZlozenia` (broszura KAS): 0 — na żądanie, 1 — pierwsze złożenie obligatoryjnego JPK, 2 — korekta obligatoryjnego JPK.
- `Podmiot1`: NIP + imię, nazwisko, data urodzenia (osoba fizyczna) lub NIP + pełna nazwa (spółka), e-mail i telefon
  opcjonalne; znaczniki `Kasowy_PIT` (metoda kasowa) i `Rolnik_PIT`.
- `PKPIRInfo` (obowiązkowe): P_1 spis na początek roku, P_2 spis na koniec roku, P_3 razem koszty, P_4 dochód.
  `PKPIRSpis` (0..n): spisy w ciągu roku (P_5A data, P_5B wartość).
- `PKPIRWiersz` — K_1…K_17 jak w §3 + **K_9A/K_14A** (przychody/wydatki rolników „§ 2 ust. 2 rozporządzenia”).
- `PKPIRCtrl`: liczba wierszy, suma przychodów (K_9) i `SumaPrzychodow2` (K_9A).
- Typy: kwoty `decimal(18,2)`; teksty 1–256 znaków (`TZnakowyJPK`, minLength 1 — pustych pól tekstowych nie wolno
  wysyłać; K_3A/K_5A/K_5B są obowiązkowe, choć objaśnienia wzoru każą zostawić kol. 6–7 puste przy podanym
  identyfikatorze i kol. 3–7 przy dowodach wewnętrznych/raportach fiskalnych → potrzebna reguła wypełniania
  (np. „Nie dotyczy”); brak oficjalnej instrukcji — BACKLOG P-04). K_15 („pole wolne”) przyjmuje tylko kwotę.
- **Rozbieżność (rozstrzygnięta przez broszurę KAS — §5 pkt 3):** schemat (3) (wzór z 30.10.2024) powstał do rozporządzenia z 2019 r. — znacznik `Rolnik_PIT`
  i pola K_9A/K_14A odwołują się do „§ 2 ust. 2” i wzoru dla rolników (załącznik nr 2 rozporządzenia 2019);
  rozporządzenie 2025 nie ma takiego przepisu ani wzoru. Aktualność wersji (3) potwierdza §5.

## 5. Ustawa o PIT i przepisy przejściowe

Pełny przegląd z odnośnikami S1–S32: `docs/zrodla/pit/2026-12-15_przeglad-pit-e-kpir.md`. Najważniejsze tezy
sprawdzone dodatkowo w tekstach aktów (✔):

1. **e-KPiR (art. 24a ust. 1e ustawy o PIT, t.j. Dz.U. 2026 poz. 592)** ✔ — KPiR i ewidencję środków trwałych
   prowadzi się **programem komputerowym** i przesyła naczelnikowi US **po zakończeniu roku, do terminu zeznania
   z art. 45 ust. 1 (30 kwietnia)**, w strukturze z art. 193a § 2 Ordynacji. **Nie ma miesięcznego JPK_PKPIR** —
   poza wysyłką roczną tylko „na żądanie” (art. 193a OP; `CelZlozenia=0`). Dz.U. 2026 poz. 779 (od 1.07.2026)
   przeredagowuje ust. 1e (zmiana redakcyjna dla KPiR; osobny termin dla ksiąg rachunkowych).
2. **Od kiedy (art. 66 ust. 1 Polskiego Ładu, Dz.U. 2021 poz. 2105, w brzmieniu Dz.U. 2023 poz. 1059)** ✔ —
   pierwszy raz **za rok 2026** (wysyłka do 30.04.2027) podatnicy przesyłający **JPK_V7M** (art. 109 ust. 3b
   ustawy o VAT); **za rok 2027** (do 30.04.2028) wszyscy pozostali (JPK_V7K, zwolnieni z VAT, poza VAT).
3. **Struktura:** JPK_PKPIR (3) jest aktualna (XSD na stronie KAS bajtowo identyczny z posiadanym); broszura KAS
   (X 2025) ✔: **nie wypełniać** `Rolnik_PIT`, `K_9A`, `K_14A`, `SumaPrzychodow2` — utraciły funkcję po
   rozporządzeniu 2025 poz. 1299. `K_16A/K_16B` to **para opcjonalna** (sekwencja `minOccurs=0`) — obie albo żadna.
4. **Metoda kasowa (art. 14c)** ✔ — przychody w poprzednim roku **≤ 2 000 000 zł** (od 1.01.2026, Dz.U. 2025
   poz. 1858; wcześniej 1 mln), działalność prowadzona samodzielnie, bez ksiąg rachunkowych, oświadczenie do
   20 lutego (rozpoczynający — do 20. dnia następnego miesiąca); koszty wg art. 22 ust. 4a–4b; obowiązkowa
   **ewidencja faktur kasowych** (art. 24a ust. 1da ✔: data wystawienia, numer, kwota należności, data
   uregulowania); znacznik `Kasowy_PIT` w JPK.
5. **Koszty (art. 22 ust. 4–6b):** zasada — koszty bezpośrednie w roku osiągnięcia przychodu, pośrednie w dacie
   poniesienia; w KPiR alternatywa z ust. 6 (stałe stosowanie), dzień poniesienia kosztu z ust. 6b. Nazwy
   „memoriałowa/uproszczona” są potoczne — w danych używać odwołań do przepisów.
6. **Art. 22p** — to nie „ulga na złe długi”: wyłączenie/korekta kosztu przy płatności poza rachunkiem płatniczym
   (do 2026 także spoza białej listy i bez MPP); **od 1.01.2027 (Dz.U. 2026 poz. 1371)** zostaje tylko brak
   rachunku płatniczego; faktury sprzed 2027 — stare zasady. Ulga na złe długi w PIT: art. 26i i art. 44 ust. 17–24.
7. **Zaliczki (art. 44):** do 20. dnia następnego miesiąca (za ostatni okres — do 20 stycznia); kwartalne dla
   małych podatników i rozpoczynających; zaliczki uproszczone; dochód z KPiR wg art. 24 ust. 2 (przychód −
   koszty ± różnica remanentów).
8. **Ryczałt:** od 1.01.2026 nowe rozporządzenie o ewidencji przychodów, Dz.U. 2025 poz. 1294 (zastępuje
   Dz.U. 2021 poz. 2414); struktury JPK_EWP(4) i JPK_ST(1); te same daty startu co e-KPiR.
9. **Zwolnienia z e-KPiR (art. 24a ust. 8):** brak rozporządzenia dla PIT (jest tylko dla CIT — Dz.U. 2026
   poz. 1444); rozporządzenie o dodatkowych danych (Dz.U. 2025 poz. 1311) dotyczy ksiąg rachunkowych i ewidencji
   ŚT, nie KPiR.

**Konsekwencja dla planu:** JPK_PKPIR to plik **roczny** (z możliwością pliku „na żądanie” za dowolny okres),
a nie miesięczny jak JPK_V7. Etap 07c/07d trzeba przestawić: generacja roczna + na żądanie, kontrola
kompletności roku (spis z natury na koniec roku, P_1–P_4), blokada roku po wysyłce, korekta pliku rocznego.
Dla VAT-owców z JPK_V7M obowiązek dotyczy **już roku 2026** — pierwszy plik do 30.04.2027.

## 6. Wnioski projektowe dla MojeKPiR

1. Lp w roku **i** Lp w miesiącu (wydruk miesięczny) — dodać do `WpisKpir`.
2. Korekta treści (§6 ust. 2 pkt 1) — nowa wersja zapisu z historią.
3. Remanent jako osobny typ zapisu (nie kolumna kwotowa wzoru) — wartość spisu wpisuje się do księgi (§22 ust. 6),
   ale do dochodu wchodzi przez wzór z obj. 22.
4. Mapowanie pozycji dokumentu → kolumna KPiR na poziomie kategorii kosztu/stawki,
   z możliwością ręcznej zmiany w buforze.
5. Różnice kursowe i korekty 22p jako generatory wpisów (rejestr `IGeneratorWpisowKpir`), uruchamiane przy
   zamknięciu miesiąca.

## 7. Luki MojeKPiR względem wymagań

| Obszar | Stan w repo | Luka |
|---|---|---|
| Wzór księgi | plan 07a (`kpir.wzor` jako reguła) | brak danych wzoru 2026 — **teraz dostępne** (§3) |
| Wpisy, bufor, Lp, okresy | brak (07a) | cały moduł `Kpir` |
| Dowody źródłowe | numeracja 05a-1; brak agregatu `Faktura` (05a-2 zablokowany V-07/V-25) | 07a zależy od 05a-2/05c/06c → **rozdzielić**: wpisy ręczne i dowody wewnętrzne bez faktur |
| Zestawienie sprzedaży, raporty fiskalne, opis dostawy | brak w planie | nowe typy dokumentów / ewidencja |
| Spis z natury | plan 07b | słownik przyczyn §20, pozycje obce, termin 14 dni, pomniejszenia §22 ust. 5 |
| JPK_PKPIR | plan 07c | XSD **teraz dostępny**; reguły wypełniania pól obowiązkowych do potwierdzenia |
| Terminy (20. dzień, JPK) | katalog terminów pusty (V-15) | dodać terminy KPiR po weryfikacji §5 |
| Metody ujęcia kosztów, kasowy PIT | plan 07b (V-17) | dane z §5 |

## 8. Plan pracy — KPiR (zmiany względem PLAN §6, etapy 07a–07d)

Najważniejsza zmiana: **rozdzielić KPiR od faktur**. 07a zależał od 05a-2 (faktura, zablokowana V-07/V-25),
05c i 06c; wpisy ręczne, dowody wewnętrzne, spis z natury i JPK_PKPIR nie potrzebują agregatu `Faktura`.

| Krok | Zakres | Zależności | Rozmiar |
|---|---|---|---|
| **07a-0** Dane | reguły `kpir.wzor` (wzór 2019+2024 dla roku 2025 i wzór 2026 — kolumny, grupy, sumowanie, mapowanie na JPK K_n) jako dane z `ObowiazujeOd/Do`, status **Zweryfikowana** (V-01); słowniki: podstawy dowodu wewnętrznego (§8 ust. 2), przyczyny spisu (§20), typy dowodów (§6–9); terminy: zapisy do 20. dnia (§11, §14), wysyłka JPK_PKPIR do 30.04 (art. 24a ust. 1e + art. 45 ust. 1) → katalog 12b | 03a, 12b | S |
| **07a-1** Rdzeń księgi | moduł `Kpir`: `WpisKpir` (bufor → zaksięgowany, Lp roczna **i miesięczna**, migawka kontrahenta z identyfikatorem i kodem kraju, numer KSeF, kwoty per kolumna jako dane wzoru), okresy (otwarty/zamknięty/zablokowany), storno i wpis korygujący ze znakiem minus, **korekta treści jako nowa wersja zapisu** (§6 ust. 2 pkt 1, ADR-031), ręczne wpisy i dowody wewnętrzne, otwarcie księgi (§19), układ UI z metadanych + edytor układu, i18n | 07a-0, 04a | L |
| **07a-2** Auto-księgowanie | `IPostingRule` per typ dokumentu (faktura, korekta, nota, raport fiskalny, opis dostawy z późniejszym dopięciem faktury i różnicą — §9), mapowanie pozycji/kategorii → kolumna | 05a-2, 05c, (06c dla numeru KSeF) | M |
| **07b-1** Ewidencje towarzyszące | zestawienie sprzedaży (§17–18) z wpisem zbiorczym miesięcznym, raporty fiskalne dobowe/miesięczne i korekty (§12), ewidencja faktur kasowych (art. 24a ust. 1da) i znacznik metody kasowej (art. 14c, limit jako reguła) | 07a-1 | M |
| **07b-2** Spis z natury i zamknięcia | `SpisZNatury` (§20–22: przyczyny, pozycje obce, metody wyceny, termin 14 dni, pomniejszenia z §22 ust. 5), zamknięcie miesiąca/roku, dochód roczny wg obj. 22 (test referencyjny z przykładu obj. 24: dochód 70 335,74 zł), wskaźnik kosztów ubocznych (obj. 21), wydruk 19 kolumn z sumami strony/miesiąca/narastająco, CSV | 07a-1 | L |
| **07c** JPK_PKPIR(3) | generator **roczny** (`CelZlozenia` 1/2) i **na żądanie** (0, dowolny okres), mapowanie kolumna → K_n z danych wzoru, reguły pól obowiązkowych (P-04), puste pola rolnicze, para K_16A/B, sumy kontrolne, walidacja XSD (pliki z `docs/zrodla/jpk/PKPIR-3/` → `schemas/jpk/PKPIR/3/`), golden files; blokada roku po oznaczeniu wysyłki | 07b-2 | M |
| **07d** Wysyłka | bez zmian (V-28 otwarte) | 07c | M |

Kolejność sesji: 07a-0 → 07a-1 → 07b-2 → 07c (to daje kompletną e-KPiR dla firm bez faktur VAT w systemie,
np. z fakturami z KSeF wprowadzanymi jako dowody) → 07b-1 → 07a-2 (gdy odblokowane 05a-2). Ponieważ ELI i
gov.pl są teraz dostępne z sesji, równolegle można zweryfikować V-07/V-25 (VAT) i odblokować 05a-2.

Plan funkcji poza KPiR (co jeszcze warto dodać dla JDG — VAT czynnych, zwolnionych, na ryczałcie, z
pracownikami): `docs/PLAN-FUNKCJE-JDG.md`.

## 9. Niezweryfikowane / do decyzji

- **P-04 (BACKLOG):** jak wypełniać obowiązkowe pola tekstowe JPK (K_3A, K_5A, K_5B), gdy objaśnienia wzoru każą
  zostawić kolumnę pustą (identyfikator podany, dowód wewnętrzny, raport fiskalny). Propozycja: „Nie dotyczy”;
  brak oficjalnej instrukcji MF — przyjąć regułę jako dane (łatwa zmiana) i zapytać KAS/doradcę.
- **P-05:** art. 66 ust. 1 pkt 1 Polskiego Ładu — na jaki moment ocenia się „przesyłanie JPK_V7M” (zmiana
  V7K ↔ V7M w trakcie 2026). Do czasu wyjaśnienia system pokazuje ostrzeżenie i pozwala wybrać ręcznie.
- **P-06:** §13 rozporządzenia (przychód z VAT pomniejszany na koniec miesiąca, „podatnicy z art. 84 ustawy o
  VAT”) — zakres podmiotowy do sprawdzenia w ustawie o VAT przed implementacją.
- **D-07a-1 (ADR-031, decyzja właściciela):** korekta treści zapisu — nowa wersja zapisu z historią (zgodne z
  §6 ust. 2 pkt 1) obok storna; rekomendacja: tak, dla pól opisowych (kontrahent, opis, numer dowodu, uwagi),
  kwoty wyłącznie wpisem korygującym/stornem.
- Rozporządzenie Dz.U. 2026 poz. 1585 (amortyzacja i limity samochodowe od 2027) — poza zakresem tej analizy
  (etapy 10a/10b).
