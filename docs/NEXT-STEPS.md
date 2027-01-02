# Co dalej — przekazanie pracy

Ten plik czyta każda nowa sesja przed rozpoczęciem pracy. Trzymaj go krótko: tylko stan bieżący. Historia sesji jest w `git log -- docs/NEXT-STEPS.md`, opis etapów w `docs/PROGRESS.md`, luki w `docs/BACKLOG.md`.

## Stan na 2027-01-01

Na `main` jest pełny obieg JDG na skali, podatku liniowym i ryczałcie: faktury (korekty, zaliczki, waluty, zagranica), zakupy, KPiR, VAT i JPK_V7, VAT-UE, ZUS, PIT, środki trwałe, pojazdy, rozrachunki, windykacja, wyciągi z parowaniem, kalendarz, raporty, nowy wygląd i firma demo.

Ostatnio dołożone: 07b-3 (ostrzeżenie o dacie spisu), 14a-3 (API bez zapisu w przeglądarce, sprzątanie kluczy idempotencji), 12a-4 (rachunek firmy w raportach), 08j (kody GTU korekty z zapisu pierwotnego), 11n (wiekowanie na wybrany dzień), 11m (metoda kasowa PIT w walutach), 11l (przychód z faktury kasowej po 2 latach bez zapłaty), 11k (przychody i koszty w dniu zapłaty przy metodzie kasowej PIT, ADR-122), 11j (daty zapłaty z rozrachunków w ewidencji faktur kasowych PIT), 08i (oznaczanie wielu zapisów VAT naraz), 11i (okres z zapłaty dla dokumentu dopisanego później), 13c-2 (import i eksport katalogu), 08h (kod GTU z katalogu w ewidencji VAT), 05b-6 (rejestracja do VAT-UE w ustawieniach firmy), 09d–09e (zawieszenie działalności w ZUS, podatkach, terminach i amortyzacji, ADR-121), 11h (zakup zapłacony od razu tworzy płatność), 08g (informacja VAT-UE firmy zwolnionej z VAT, ADR-120), 25e (pulpit z kart z układem osobistym i firmowym, ADR-119), 25d (wygląd zapisany na koncie i paleta firmy, ADR-118), 08f (uwagi o nadpłacie VAT i wpłacie z niewłaściwym okresem), 20d (zgodność ewidencji ryczałtu z fakturami), 12a-3 (źródła raportów: środki trwałe, pojazdy, ZUS, PIT, VAT, wyciągi), 08e (zakup od dostawcy na metodzie kasowej, ADR-117), 20c (zgodność księgi z dokumentami), 11c-6 (dzień wolny w paczce przelewów), 08d (ewidencja wpłat VAT, ADR-116), 04b-2 (alerty z wykazu VAT i VIES), 10b-4 (faktura za ratę z harmonogramu), 10b-3 (umowa leasingu samochodu z harmonogramem, ADR-115), 10c-4 (termin JPK_PKPIR w kalendarzu), 10a-4 (środki trwałe sprzed przejścia na program: stan otwarcia, import i eksport kart, ADR-114), 10b-2 (korekta VAT od zakupu samochodu po zmianie używania lub sprzedaży, ADR-113), 10a-3 (automat odpisów, raporty ewidencji i planu, ADR-112; poprawka powiązań po odtworzeniu kopii — firmy odtworzone wcześniej trzeba odtworzyć ponownie, O-KOPIA-1), 13a-3 (załączniki faktur i zakupów), 10a-2 (koszt niezamortyzowanej wartości przy zbyciu środka, ADR-111), 20b (kontrole limitu ryczałtu i pojazdów, powiadomienie o plikach po retencji), 21 (symulator zakupu: gotówka, kredyt, leasing; ekran `/symulacje/zakup`, ADR-110; koszt odpisu auta liczony narastająco), 20 („Zdrowie księgi”: 9 kontroli spójności, raport, powiadomienia, ekran `/zdrowie-ksiegi`, ADR-109), 13a-2 (ekrany SPA załączników: lista z filtrami i kwarantanną, karta z wersjami, tagami i retencją, kandydaci po retencji), 25b (ekran SPA raportu zgodności, vitest 504 zielone 2026-12-31), 25 (raport zgodności dla kontroli: paczka ZIP z manifestem SHA-256 i podpisem HMAC, rejestr sekcji, weryfikacja kopii, ADR-108; build Release 0 ostrzeżeń, testy zielone 2026-12-30), 16c (stawka 15% od podmiotów powiązanych od 2027, zwolnienie z JPK_ST za 2026–2028, ADR-107), 14b-2 (bufor reguł, jedno połączenie na zapytanie, indeksy, metryki i retencja kolejki, pomiary w OPERATIONS §5, ADR-106), 16b (JPK_EWP i wykaz JPK_ST ryczałtowca, ADR-105), 14b-1 (kompresja odpowiedzi z uwagą na BREACH, skrypty k6 w `tests/load/`, workflow `load.yml`, budżety p95 w OPERATIONS; build Release 0 ostrzeżeń, testy zielone 2026-12-28), 13a (załączniki: tagi, wyszukiwanie, retencja, kwarantanna, ponowny skan; scalone na `main`, build Release 0 ostrzeżeń, testy zielone 2026-12-27), 04b (wykaz podatników VAT i VIES, ADR-095), 06a/06b/06c (plik FA(3), wysyłka do KSeF, pobieranie zakupów, tryby offline i uzgodnienie, ADR-090, 094, 097, 099 i 101), 10c (JPK_ST, ADR-096), 16a (ryczałt: ewidencja przychodów, ryczałt miesięczny i kwartalny, dane do PIT-28, ADR-038), 11c (paczki przelewów, ADR-098), 05e (wybór z katalogu na fakturze, ADR-100), 12a-2 (raporty startowe i układane przez użytkownika, ADR-102), 24 (faktury cykliczne, ADR-104), 14a-2 (rotacja kluczy, odporność parserów, samoocena ASVS, ADR-103).

**Sprawdzone 2027-01-02:** ustawa budżetowa na 2027 nadal nieogłoszona w ELI (O-09a-1), obwieszczenie o przeciętnym wynagrodzeniu z IV kwartału 2026 (O-09a-2) zwykle pojawia się pod koniec stycznia — sprawdzić ponownie.

**Następne:** dowolny punkt z BACKLOG bez blokady. (25c, 2027-01-01: pozycja menu „Raport zgodności” w grupie Raporty, testy zielone; dane na 2027 O-09a-1/2 do sprawdzenia w styczniu.) Dane na 2027 (O-09a-1/2) nadal nieogłoszone 2026-12-31 (ELI: brak ustawy budżetowej 2027; płaca minimalna 2027 już w `docs/zrodla/zus/`) — sprawdzić w styczniu. Gov.pl i ELI były 2026-12-29 dostępne z sesji, więc warto spróbować też danych na 2027 (O-09a-1/2) i V-28 (07d). Z 13a zostały: próba ClamAV z prawdziwym `clamd` i EICAR (`docker compose --profile av up`), liczba lat retencji (O-13a-9) — patrz BACKLOG O-13a-9…15. **07d** (wysyłka JPK) czeka na V-28.

## Do właściciela

- **Instalacja zaktualizowana 2027-01-01 do wersji z 10c-4 (commity `12a1077`–`7ff493f`):** jeśli uruchomiono w niej `seed-rules`, następne uruchomienie zgłosi różnicę w `kpir.jpk_pkpir`. Trzeba wtedy raz usunąć ten rekord z `reguly_wartosci` rolą właściciela i powtórzyć `seed-rules`. Starszych instalacji to nie dotyczy.
- Raport zgodności (etap 25): podpis asymetryczny/kwalifikowany pakietu (O-25-3), dokładne granice okresu w księdze (O-25-5), pola wrażliwe w pakiecie (O-25-7), UPO JPK czeka na 07d.
- Załączniki (13a): ile lat i od jakiej daty liczyć retencję załączników (V-16, O-13a-9) — do tego czasu `Zalaczniki:Retencja:Lata` jest puste; czy fizycznie kasować treść po usunięciu (O-13a-12); próba ClamAV na Dockerze (O-13a-13).
- Akceptacja ADR 079–116.
- Zdrowie księgi: czy błędy mają blokować zamknięcie miesiąca (O-20-4).
- Faktury cykliczne: przypomnienie o wysyłce do KSeF (O-24-1), automat włączany przez biuro (O-24-6).
- KSeF: przed pierwszą prawdziwą wysyłką potrzebna próba na środowisku testowym z fikcyjnymi danymi (O-06b-1). Wysyłka i pobieranie są domyślnie wyłączone. Czy importować pobrane faktury od razu do szkiców (O-06c-1-2) i czy zgłaszać zakupy od polskich firm, których nie ma w KSeF (O-06c-3-2).
- Bezpieczeństwo (O-14a2-1…12): ochrona kluczy Data Protection certyfikatem, sprawdzanie haseł w HIBP, terminy usuwania podatności, kasowanie osieroconych plików.
- Budżet GitHub Actions — CI nie działa, testy są uruchamiane w sesji.
- Pytania podatkowe: Q-07, O-09b-1, O-10b-1/2/4, O-10c-1/2/3, O-11a-10/11/16/17/21, O-06a-4, O-16a-2/3/12.
- Parowanie: próg 0,9 i automat (ADR-092), prawdziwy wyciąg do sprawdzenia (O-11b2-8).
- Przelewy: z którego banku korzysta firma i próba pliku na małą kwotę (O-11c-1), domyślne progi ochrony (O-11c-13).
- Przegląd bezpieczeństwa trybu biura (etap 38, ADR-063).
- **Pilne w styczniu 2027:** stopy funduszy i podstawa ryczałtu 2027 (O-09a-1, O-09a-2) — 2026-12-29 jeszcze nieogłoszone. Podział wspólnego progu ryczałtu 100 000 zł (O-16c-1).

## Środowisko w chmurze

- .NET SDK: `curl -sSL https://dot.net/v1/dotnet-install.sh` albo `apt-get install -y dotnet-sdk-10.0`; PostgreSQL: `apt-get install -y postgresql`, `service postgresql start`, `export MOJEKPIR_TEST_PG="Host=localhost;Username=postgres;Password=postgres"`. Dockera nie ma, więc obrazy i compose są niesprawdzone (Q-18).
- E2e bez Dockera: `scripts/e2e-local.sh up` (docs/E2E.md).
- Źródła przepisów działają przez API ELI Sejmu i podatki.gov.pl; pobrane pliki są w `docs/zrodla/`, wykaz w `docs/ZRODLA.md`.

## Zasady

- Commity tylko jako właściciel, bez stopek i wzmianek o narzędziach (CLAUDE.md, sekcja Git).
- Nie zgaduj przepisów: źródło z datą albo wpis w BACKLOG.
- Po scaleniu gałęzi regeneruj OpenAPI, `docs/PERMISSIONS.md` i klienta web, a potem **przebuduj** rozwiązanie — testy MCP czytają OpenAPI skopiowany przy budowaniu.
