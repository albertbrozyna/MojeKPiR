# Co dalej — przekazanie pracy

Ten plik czyta każda nowa sesja przed rozpoczęciem pracy. Trzymaj go krótko: tylko stan bieżący. Historia sesji jest w `git log -- docs/NEXT-STEPS.md`, opis etapów w `docs/PROGRESS.md`, luki w `docs/BACKLOG.md`.

## Stan na 2026-12-28

Na `main` jest pełny obieg JDG na skali, podatku liniowym i ryczałcie: faktury (korekty, zaliczki, waluty, zagranica), zakupy, KPiR, VAT i JPK_V7, VAT-UE, ZUS, PIT, środki trwałe, pojazdy, rozrachunki, windykacja, wyciągi z parowaniem, kalendarz, raporty, nowy wygląd i firma demo.

Ostatnio dołożone: 14b-1 (kompresja odpowiedzi z uwagą na BREACH, skrypty k6 w `tests/load/`, workflow `load.yml`, budżety p95 w OPERATIONS; build Release 0 ostrzeżeń, testy zielone 2026-12-28), 13a (załączniki: tagi, wyszukiwanie, retencja, kwarantanna, ponowny skan; scalone na `main`, build Release 0 ostrzeżeń, testy zielone 2026-12-27), 04b (wykaz podatników VAT i VIES, ADR-095), 06a/06b/06c (plik FA(3), wysyłka do KSeF, pobieranie zakupów, tryby offline i uzgodnienie, ADR-090, 094, 097, 099 i 101), 10c (JPK_ST, ADR-096), 16a (ryczałt: ewidencja przychodów, ryczałt miesięczny i kwartalny, dane do PIT-28, ADR-038), 11c (paczki przelewów, ADR-098), 05e (wybór z katalogu na fakturze, ADR-100), 12a-2 (raporty startowe i układane przez użytkownika, ADR-102), 24 (faktury cykliczne, ADR-104), 14a-2 (rotacja kluczy, odporność parserów, samoocena ASVS, ADR-103).

**Następne:** 14b-2 (generator danych Bogus, EXPLAIN i indeksy `0035_Indeksy`, HybridCache/Redis, metryki outbox, pula Npgsql — wymaga lokalnych pomiarów, O-14b-1), 16b (JPK_EWP; broszura jest w `docs/zrodla/jpk/EWP-4`, brakuje pliku XSD — 2026-12-24 i 2026-12-27 gov.pl/crd.gov.pl były niedostępne z sesji (proxy zamyka połączenie); schemat ST ma już węzeł EWP — O-10c-7), 10b-2, 14b/25. Z 13a zostały: ekrany SPA załączników (tagi, wyszukiwanie, wersje, kwarantanna, kandydaci), próba ClamAV z prawdziwym `clamd` i EICAR (`docker compose --profile av up`), liczba lat retencji (O-13a-9) — patrz BACKLOG O-13a-9…15. **07d** (wysyłka JPK) czeka na V-28.

## Do właściciela

- Załączniki (13a): ile lat i od jakiej daty liczyć retencję załączników (V-16, O-13a-9) — do tego czasu `Zalaczniki:Retencja:Lata` jest puste; czy fizycznie kasować treść po usunięciu (O-13a-12); próba ClamAV na Dockerze (O-13a-13).
- Akceptacja ADR 079–104.
- Faktury cykliczne: przypomnienie o wysyłce do KSeF (O-24-1), automat włączany przez biuro (O-24-6).
- KSeF: przed pierwszą prawdziwą wysyłką potrzebna próba na środowisku testowym z fikcyjnymi danymi (O-06b-1). Wysyłka i pobieranie są domyślnie wyłączone. Czy importować pobrane faktury od razu do szkiców (O-06c-1-2) i czy zgłaszać zakupy od polskich firm, których nie ma w KSeF (O-06c-3-2).
- Bezpieczeństwo (O-14a2-1…12): ochrona kluczy Data Protection certyfikatem, sprawdzanie haseł w HIBP, terminy usuwania podatności, kasowanie osieroconych plików.
- Budżet GitHub Actions — CI nie działa, testy są uruchamiane w sesji.
- Pytania podatkowe: Q-07, O-09b-1, O-10b-1/2/4, O-10c-1/2/3, O-11a-10/11/16/17/21, O-06a-4, O-16a-2/3/12.
- Parowanie: próg 0,9 i automat (ADR-092), prawdziwy wyciąg do sprawdzenia (O-11b2-8).
- Przelewy: z którego banku korzysta firma i próba pliku na małą kwotę (O-11c-1), domyślne progi ochrony (O-11c-13).
- Przegląd bezpieczeństwa trybu biura (etap 38, ADR-063).
- **Pilne w styczniu 2027:** stopy funduszy i podstawa ryczałtu 2027 (O-09a-1, O-09a-2), stawki ryczałtu dla podmiotów powiązanych (O-16a-1).

## Środowisko w chmurze

- .NET SDK: `curl -sSL https://dot.net/v1/dotnet-install.sh` albo `apt-get install -y dotnet-sdk-10.0`; PostgreSQL: `apt-get install -y postgresql`, `service postgresql start`, `export MOJEKPIR_TEST_PG="Host=localhost;Username=postgres;Password=postgres"`. Dockera nie ma, więc obrazy i compose są niesprawdzone (Q-18).
- E2e bez Dockera: `scripts/e2e-local.sh up` (docs/E2E.md).
- Źródła przepisów działają przez API ELI Sejmu i podatki.gov.pl; pobrane pliki są w `docs/zrodla/`, wykaz w `docs/ZRODLA.md`.

## Zasady

- Commity tylko jako właściciel, bez stopek i wzmianek o narzędziach (CLAUDE.md, sekcja Git).
- Nie zgaduj przepisów: źródło z datą albo wpis w BACKLOG.
- Po scaleniu gałęzi regeneruj OpenAPI, `docs/PERMISSIONS.md` i klienta web, a potem **przebuduj** rozwiązanie — testy MCP czytają OpenAPI skopiowany przy budowaniu.
