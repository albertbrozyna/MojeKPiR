# Co dalej — przekazanie pracy

Stan na 2026-11-26. Ten plik czyta każda nowa sesja (lokalna, chmurowa, zaplanowana) przed rozpoczęciem pracy.

## Stan

| Etap | Status | Branch |
|---|---|---|
| 00a, 00b | zrobione, na `main` | `main` |
| 01b | zrobiony w większości (brak snapshotu OpenAPI, pokrycia Application) | `ccr-61f5c9b9-7ur9se` |
| 01a | zrobiony na tym samym branchu (Domain SharedKernel, 51 testów) | `ccr-61f5c9b9-7ur9se` |
| 00c | zawartość gotowa, niezweryfikowana uruchomieniowo (chmura bez dotnet/Dockera) | `ccr-61f5c9b9-7ur9se` (WIP także w `etap-00c-docker-ci`) |

## Następny krok: domknąć 00c lokalnie

1. `git checkout ccr-61f5c9b9-7ur9se`.
2. `cp .env.example .env`, uzupełnij hasła; `docker compose config`; `docker build -f src/MojeKpir.Api/Dockerfile .`; `docker compose up -d`; `curl localhost:8080/health/live`; `docker compose down -v`.
3. `dotnet build -c Release -v q --nologo` (0 ostrzeżeń), `dotnet test --nologo`.
4. Wypchnij i sprawdź zielone workflowy; popraw to, co padnie (Trivy, gitleaks, CodeQL).
5. Rozstrzygnij D-00c-1 (SeaweedFS vs MinIO) w BACKLOG; dopisz ADR-006.
6. Zmerguj `--ff-only` do `main`, wypchnij, usuń branche pomocnicze.

## Potem

- Następny po scaleniu PR (#1): dokończyć 01b (snapshot OpenAPI + pokrycie Application ≥ 85%), potem **Etap 01c** (Infrastructure: EF Core, UoW, outbox, RLS). Uwaga: w chmurze `apt install dotnet-sdk-10.0` daje 10.0.115, a global.json wymaga 10.0.404 — lokalnie podmień na czas pracy i nie commituj.

- **Etap 01a** (SharedKernel domeny) — plan i ADR-y zaakceptowane (Q-16), można zaczynać po 00c.
- Dalej według kolejności w `docs/PLAN.md` §1: 01b, 01c, 02a… Frontend F0 może ruszyć po 01b. Zmiany po decyzjach z 2026-11-26: nowy etap 07d (wysyłka JPK do MF), 13c odłożony (import stanu otwarcia w 07a), role własne i uprawnienia zasób + akcja w 02b.
- Przy każdym etapie stosuj „PROMPT ETAPU” (CZĘŚĆ C w `MojeKPiR-prompt.md`), branch `etap-NN-nazwa`. Nocne zadanie zaplanowane robi etapy jeden po drugim, dopóki starcza limitu, i każdy domyka commitem, mergem i pushem.
- Branch `etap-00c-docker-ci` ma otwarty PR do `main`. Najpierw zrób rebase na aktualny `main`, bo decyzje z 2026-11-26 są na `main`. Merge `--ff-only` zamknie PR automatycznie.

## Zasady pracy (obowiązkowe)

- **Commity tylko jako właściciel:** bez `Co-Authored-By`, bez stopek i wzmianek o Claude/AI w commitach i PR-ach (patrz `CLAUDE.md`, sekcja Git). Autorem jest użytkownik z `git config`. Lokalnie jest hook `commit-msg`, który wycina takie linie, ale w chmurze go nie ma, więc pilnuj tego sam.
- **Modele:** planowanie i ADR-y na mocniejszym modelu (Opus), implementacja slice'ów na Sonnecie, proste zmiany mechaniczne na Haiku.
- Nie zgaduj przepisów podatkowych: weryfikuj w źródłach, a niejasności zapisuj w `docs/BACKLOG.md`.

## Otwarte pytania do właściciela (szczegóły w `docs/BACKLOG.md`)

- Q-07: zakres ulg PIT/ZUS w v1 i zbieg tytułów ZUS (przed 09a).
- Q-09: usunięcie firmy — natychmiast po pobraniu backupu czy po okresie retencji (przed 13b).
