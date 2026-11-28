# Co dalej — przekazanie pracy

Stan na 2026-11-28 (sesja nocna: F0+F1a-1 przeniesione z brancha `ccr-e93a9175-obujfg` na main z autorem właściciela; dotnet niedostępny w sesji, backend bez zmian). Ten plik czyta każda nowa sesja (lokalna, chmurowa, zaplanowana) przed rozpoczęciem pracy.

## Stan

| Etap | Status | Branch |
|---|---|---|
| Plan + ADR-001…009 | zaakceptowane (PLAN §10, BACKLOG) | `main` |
| 00a, 00b, 00c | zrobione, na `main` (Docker/CI do weryfikacji lokalnie, Q-18) | `main` |
| 01a, 01b | zrobione, zmergowane | `main` |
| 01c (Infrastructure: EF Core, UoW, outbox/inbox, Quartz, migrator, test rozszerzalności) | zrobione, zmergowane | `main` |
| 02a (Tożsamość) | zrobione, zmergowane (PR #7) | `main` |
| 02b (Multi-tenancy, role, uprawnienia, RLS, idempotencja) | zrobione, zmergowane (PR #8) | `main` |
| 02c (Szyfrowanie kopertowe + audyt z łańcuchem hashy) | zrobione, zmergowane (PR #9) | `main` |
| 02d (MFA TOTP, step-up, klucze API) | zrobione, zmergowane (PR #10) | `main` |
| 02e (szablony slice/modułu, harness izolacji) | zrobione, zmergowane (PR #11) | `main` |
| 02f (BFF, sesja cookie, CSRF, hosting SPA, nawigacja) | zrobione, zmergowane (PR #12) | `main` |
| 03a (reguły podatkowe jako dane) | zrobione (dane niezweryfikowane), zmergowane (PR #13) | `main` |
| 04a (kontrahenci: CRUD, wyszukiwanie, rachunki, metadane UI) | zrobione | `main` |
| 03b (profil firmy, osie czasu, rachunki, ulgi, stan początkowy; reszta w BACKLOG O-03b-1) | zrobione | `main` |
| F0 (szkielet `web/`, CI, klient API, Playwright+axe) | zrobione i zmergowane (lint/test/build/prettier zielone; CI/Docker/Playwright niezweryfikowane) | `main` |

## Następny krok: F3 (widoki firmy/numeracji/kontrahentów przez silnik F2; backend gotowy) — 05a-2 (faktura) blokowane przez V-25/V-07 (źródła przepisów, BACKLOG O-05a-1). Wcześniej w kolejce: F3 (firma, kontrahenci+Biała Lista — widoki przez silnik F2; backend firmy/kontrahentów gotowy) albo 05a (dokumenty: rejestr typów, numeracja bez luk, faktura sprzedaży; wymaga 03b/04a — gotowe; przepisy VAT/FA — źródła V-xx niedostępne, sprawdź BACKLOG) lub 04b (Biała Lista/VIES — wymaga V-13). Frontend: F2 (silnik UI) ma już kontrakt z 04a (backend — `apt-get install -y dotnet-sdk-10.0 postgresql`, `global.json` zgodny z 10.0.115). Wcześniej w kolejce: F2 (silnik backend-driven UI) wymaga `_actions`/metadanych z backendu (O-F1b-1) — najpierw 04a (kontrahenci, backend) wg PLAN §1; e2e F1a/F1b na stacku z compose (BACKLOG) — F1a, F1b zrobione. Backend: Etap 03b (firma: profil, ustawienia podatkowe z osią czasu) — wymaga zweryfikowanych źródeł (V-07 itd.); środowisko wykonawcze nie ma dostępu do ISAP/podatki.gov.pl

1. Otwórz PR `etap-02a-tozsamosc` → `main`. CI z Testcontainers powinno przejść; lokalnie zweryfikowano na PostgreSQL 16 z apt (`MOJEKPIR_TEST_PG`), **nie** na Testcontainers. Po merge usuń branch etapu.
2. Chmura: `apt-get install -y postgresql` daje lokalny serwer do testów bez Dockera (`service postgresql start`, hasło `postgres`/`postgres`, `export MOJEKPIR_TEST_PG="Host=localhost;Username=postgres;Password=postgres"`). `apt-get install -y dotnet-sdk-10.0` daje 10.0.115, a `global.json` wymaga 10.0.404 — lokalnie podmień na czas pracy i NIE commituj.
3. Do zweryfikowania lokalnie/w CI z Dockerem (Q-18): `docker build --target migrator` i `--target runtime`, `docker compose up -d` (pełny przepływ migrator→api) + `/health/ready`, Trivy, CodeQL (wymaga włączenia code scanning w ustawieniach repo), Stryker dla Domain.
4. Decyzje właściciela: Q-17 (SeaweedFS vs MinIO), D-01a-1 (FsCheck), D-01c-1 (RLS dla outbox/inbox/qrtz_*), ADR-010/011/012 do akceptacji.
5. Do weryfikacji po 02a: V-02a-1/2/3 w `docs/BACKLOG.md` (parametry PBKDF2 wg OWASP, warunki HIBP, SMTP z TLS); akceptacja ADR-013/014.
6. **Blokada merytoryczna:** etapy z przepisami (03b+, 05b…) wymagają weryfikacji w źródłach pierwotnych (V-xx) — z tego środowiska ISAP/podatki.gov.pl są niedostępne (proxy 403). Najpierw V-03a-1 (BACKLOG) wykonaj lokalnie. Etapy bez przepisów (np. F0 frontend, 04a kontrahenci, 13a) można prowadzić dalej. Nowe slice'y generuj `scripts/new-slice.sh` (zob. ARCHITECTURE). Odstępstwa 02b–02e w BACKLOG, ADR-015…020 do akceptacji.

## Potem

- Kolejność wg `docs/PLAN.md` §1: 002b… Frontend F0 może ruszyć równolegle (zależy od 01b, zrobione). Nowy etap 07d (wysyłka JPK), 13c odłożony, role własne w 02b.
- Przy każdym etapie stosuj „PROMPT ETAPU” (CZĘŚĆ C w `MojeKPiR-prompt.md`), branch `etap-NN-nazwa`.

## Zasady pracy (obowiązkowe)

- **Commity tylko jako właściciel:** bez `Co-Authored-By`, bez stopek i wzmianek o Claude/AI w commitach i PR-ach (patrz `CLAUDE.md`, sekcja Git). Autorem jest użytkownik z `git config`. Lokalnie jest hook `commit-msg`, który wycina takie linie, ale w chmurze go nie ma, więc pilnuj tego sam.
- **Modele:** planowanie i ADR-y na mocniejszym modelu (Opus), implementacja slice'ów na Sonnecie, proste zmiany mechaniczne na Haiku.
- Nie zgaduj przepisów podatkowych: weryfikuj w źródłach, a niejasności zapisuj w `docs/BACKLOG.md`.

## Otwarte pytania do właściciela (szczegóły w `docs/BACKLOG.md`)

- Q-07: zakres ulg PIT/ZUS w v1 i zbieg tytułów ZUS (przed 09a).
- Q-09: usunięcie firmy — natychmiast po pobraniu backupu czy po okresie retencji (przed 13b).
