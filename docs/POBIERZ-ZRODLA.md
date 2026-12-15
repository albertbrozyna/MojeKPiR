# Co pobrać, żeby odblokować etapy z przepisami

Cel: dać sesji agenta **źródła pierwotne** (z których wolno brać wartości przepisów — CLAUDE.md, „Nie zgaduj przepisów”). Z środowiska chmurowego ISAP i podatki.gov.pl są niedostępne (proxy 403), więc źródła wrzuca właściciel. **Aktualizacja 2026-12-15:** z sesji działa API ELI Sejmu (`api.sejm.gov.pl/eli`, teksty PDF Dz.U.) oraz załączniki gov.pl/crd.gov.pl — sesja może pobierać akty i XSD sama (pobrane: KPiR, PIT, Ordynacja, ryczałt, JPK_PKPIR(3), JPK_ST(1); patrz `docs/zrodla/INDEKS.md`).

## Jak to zrobić

1. Pobierz pliki z poniższej listy (najlepiej **PDF/HTML ze strony urzędowej**, XSD jako pliki `.xsd`).
2. Wrzuć je do katalogu `docs/zrodla/` w repo, w podkatalogach jak w kolumnie „Gdzie”. Nazwa pliku: `RRRR-MM-DD_krotki-opis.rozszerzenie`, gdzie data to dzień pobrania (np. `2026-12-13_ustawa-vat-tekst-jednolity.pdf`).
3. Do pliku `docs/zrodla/INDEKS.md` dopisz po jednej linii na plik: adres URL, z którego pobrano, data pobrania, numer Dz.U./wersja (jeśli widoczne w dokumencie).
4. Napisz mi, które V-xx są gotowe. Wynik weryfikacji wpiszę do `docs/ZRODLA.md` i dopiero wtedy odblokuję dane reguł (nie zgaduję liczb).

Kolejność: **P1** odblokowuje wiele etapów, **P2** pojedyncze, **P3** „na później”. Zawsze bierz **aktualny tekst jednolity** i ewentualne zmiany ogłoszone, ale jeszcze niewchodzące w życie (z datą wejścia).

## Lista

| Prio | Co | Skąd | Gdzie w `docs/zrodla/` | Odblokowuje |
|---|---|---|---|---|
| P1 | Ustawa o podatku od towarów i usług — tekst jednolity (z tabelą stawek, art. 106e, 106f, 106j, 108a, 31a, kasowy VAT, MPP, zwolnienia) | isap.sejm.gov.pl (wyszukaj „o podatku od towarów i usług”, ostatni tekst jednolity) | `vat/` | V-07, V-25, V-12, V-26 → 05a, 05b, 08a |
| P1 | Ustawa o podatku dochodowym od osób fizycznych — tekst jednolity | isap.sejm.gov.pl | `pit/` | V-08, V-10, V-17, V-30 → 07, 09 |
| P1 | Rozporządzenie MF w sprawie prowadzenia podatkowej księgi przychodów i rozchodów (z załącznikiem — wzór księgi) oraz ewentualne nowelizacje | isap.sejm.gov.pl | `kpir/` | V-01, V-18 → 07a, 07b |
| P1 | KSeF: schemat FA(3) (`.xsd`), broszura informacyjna FA(3), opis struktury | ksef.podatki.gov.pl oraz crd.gov.pl (struktury logiczne e-Dokumentów) | `ksef/` | V-05, V-26 → 06a |
| P1 | KSeF: dokumentacja API 2.0 (OpenAPI/specyfikacja, uwierzytelnianie, sesje, tryby offline, kody QR, adresy środowisk test/demo/prod) | ksef.podatki.gov.pl (sekcja dla deweloperów / dokumentacja techniczna) | `ksef/` | V-06 → 06b, 06c |
| P1 | JPK_V7M i JPK_V7K: schemat (`.xsd`), opis struktury, kody GTU/procedur, broszura | podatki.gov.pl (sekcja „Jednolity Plik Kontrolny” → struktury) | `jpk/` | V-03 → 08b |
| P1 | JPK_PKPIR (`.xsd` + opis) | podatki.gov.pl (struktury JPK) | `jpk/` | V-02 → 07c |
| P1 | ZUS: składki na bieżący rok (podstawy, stawki, preferencje, Mały ZUS Plus, ulga na start, rachunek składkowy), komunikaty MRPiPS/ZUS | zus.pl (przedsiębiorcy → składki) | `zus/` | V-09 → 09a |
| P1 | Składka zdrowotna przedsiębiorców — zasady na bieżący rok (ustawa o świadczeniach opieki zdrowotnej, objaśnienia MF/ZUS) | isap.sejm.gov.pl, podatki.gov.pl, zus.pl | `zus/` | V-09 → 09a |
| P2 | Ustawa o zryczałtowanym podatku dochodowym (ryczałt) + rozporządzenie o ewidencji przychodów | isap.sejm.gov.pl | `ryczalt/` | V-14 → 09c, 16a |
| P2 | JPK_EWP (`.xsd`, opis) | podatki.gov.pl (struktury JPK) | `jpk/` | V-14 → 16b |
| P2 | JPK_ST (`.xsd`, opis) | podatki.gov.pl (struktury JPK) | `jpk/` | V-04 → 10c |
| P2 | Klasyfikacja Środków Trwałych (rozporządzenie Rady Ministrów) + wykaz stawek amortyzacyjnych (załącznik do ustawy o PIT) | isap.sejm.gov.pl | `srodki-trwale/` | V-11 → 10a |
| P2 | Pojazdy: przepisy o limitach (leasing, amortyzacja), VAT 50%/100%, VAT-26, ewidencja przebiegu, stawki za 1 km (rozporządzenie MI/MIiR) | isap.sejm.gov.pl, objaśnienia MF na podatki.gov.pl | `pojazdy/` | V-10 → 10b |
| P2 | Terminy: Ordynacja podatkowa (art. 12 i okolice), ustawa o dniach wolnych od pracy (lista świąt), terminy VAT/PIT/ZUS (kalendarz podatnika MF) | isap.sejm.gov.pl, podatki.gov.pl | `terminy/` | V-15 → 12b (i dni wolne) |
| P2 | Biała Lista VAT: opis API i warunki użycia; VIES: opis usługi i warunki | wl-api.mf.gov.pl (dokumentacja API), ec.europa.eu (VIES, sekcja usług sieciowych) | `weryfikacja-kontrahentow/` | V-13 → 04b |
| P2 | VAT-UE (informacja podsumowująca): schemat i opis | podatki.gov.pl (e-Deklaracje, struktury) | `jpk/` | V-24 → 08b |
| P2 | Wysyłka JPK do MF (bramka e-Dokumenty): specyfikacja interfejsu, autoryzacja, adresy | podatki.gov.pl / gov.pl (e-Deklaracje — dokumentacja integracji) | `jpk/` | V-28 → 07d |
| P2 | Odsetki za opóźnienie, rekompensata 40/70/100 euro, limit płatności gotówkowych (Prawo przedsiębiorców art. 19), aktualne obwieszczenia o stopach | isap.sejm.gov.pl, monitorpolski.gov.pl | `rozrachunki/` | V-20 → 11a |
| P3 | Formaty bankowe: opis Elixir-O (KIR), MT940 (przykładowe wyciągi z 2–3 banków — **zanonimizowane**), format przelewu MPP i na mikrorachunek podatkowy | strony KIR i banków, podatki.gov.pl | `banki/` | V-19 → 11b-2, 11c |
| P3 | Retencja dokumentów (Ordynacja podatkowa art. 86, ustawa o rachunkowości jeśli dotyczy), wytyczne UODO | isap.sejm.gov.pl, uodo.gov.pl | `retencja/` | V-16 → 13b (okresy) |
| P3 | Numer KSeF w przelewie (komunikaty MF) | ksef.podatki.gov.pl, podatki.gov.pl | `ksef/` | V-27 → 11c |
| P3 | OWASP ASVS (aktualna wersja) i Password Storage Cheat Sheet | owasp.org | `bezpieczenstwo/` | V-22 → 14a |

## Wskazówki

- **Zawsze aktualna wersja.** Dla ustaw i rozporządzeń najlepiej tekst ze strony ISAP z opcją „tekst ujednolicony” (jednolity) i datą stanu prawnego; dopisz tę datę w `INDEKS.md`.
- **XSD i broszury:** pobierz wszystkie pliki schematu z jednej paczki/strony (często kilka `.xsd` importujących się nawzajem), nie samo główne.
- **Przykładowe pliki** (przykładowa faktura FA(3), przykładowy JPK_V7M, wyciąg bankowy) bardzo pomagają w testach „golden files” — tylko **zanonimizowane**, bez prawdziwych NIP-ów i nazwisk.
- **Zmiany przyszłe:** jeśli jest już ogłoszona nowelizacja z datą wejścia w przyszłości, pobierz też ją — reguły mają daty obowiązywania.
- **Nic nie jest zgadywane.** Jeśli czegoś nie ma w źródle, trafia do `docs/BACKLOG.md` jako pytanie, a nie do kodu.
- Nie wrzucaj do repo nic z danymi osobowymi ani poufnymi; jeśli coś jest płatne lub objęte licencją, wpisz to do `INDEKS.md` (czy wolno redystrybuować plik w publicznym repo — **zanim** repo zostanie upublicznione sprawdź licencje dokumentów; w razie wątpliwości trzymaj je poza repo i podaj mi ścieżkę lokalną).
