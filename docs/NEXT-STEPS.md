# Co dalej — przekazanie pracy

Stan na 2026-11-26. Ten plik czyta każda nowa sesja (lokalna, chmurowa, zaplanowana) przed rozpoczęciem pracy.

## Stan

| Etap | Status | Branch |
|---|---|---|
| Plan (`docs/PLAN.md`) | gotowy, czeka na akceptację właściciela | `main` |
| 00a ADR-y + dokumentacja | zrobiony, zmergowany | `main` |
| 00b szkielet solucji + testy architektury | zrobiony, zmergowany (build 0 ostrzeżeń, 39/39 testów) | `main` |
| 00c Docker, compose, CI | **przerwany w trakcie, NIEZWERYFIKOWANY** | `etap-00c-docker-ci` (commit WIP) |

## Następny krok: dokończyć Etap 00c

1. `git checkout etap-00c-docker-ci`. Ostatni commit `chore(wip): ...` zawiera szkice: `src/MojeKpir.Api/Dockerfile`, `docker-compose.yml`, `.env.example`, `.github/workflows/{ci,codeql,container,secrets-scan}.yml`, `.github/dependabot.yml`, `.gitleaks.toml`, `.trivyignore`, `SECURITY.md`, `docker/postgres/init/01-roles.sh`, `docker/seaweedfs/entrypoint.sh`, `scripts/ci/*.sh`, zmiany w README.
2. Przejrzyj je względem sekcji „Etap 00c” w `docs/PLAN.md` (ok. linie 317–356) i uzupełnij braki.
   - Uwaga: szkic używa **SeaweedFS** zamiast MinIO (prawdopodobnie z powodu licencji MinIO, AGPL). Plan i SPEC mówią o MinIO. Uzasadnij to w ADR-006 albo wróć do MinIO, a zmianę zapisz w BACKLOG jako decyzję do właściciela.
   - gitleaks uruchamiaj jako binarkę (MIT), NIE `gitleaks-action` v2 (EULA), zgodnie z ADR-006.
   - Test runner: VSTest + `xunit.v3.mtp-off` (decyzja potwierdzona, ADR-005).
3. Weryfikacja:
   - `docker compose config`
   - `docker build -f src/MojeKpir.Api/Dockerfile .`
   - `docker compose up -d`, potem `curl /health/live`, potem `docker compose down -v`
   - `dotnet build -v q --nologo`
   - `dotnet test --nologo`
   - W chmurze, gdzie nie ma Dockera, zweryfikuj co się da, a resztę zapisz w PROGRESS jako „do weryfikacji lokalnie”.
4. Przed mergem squashuj albo przepisz commit WIP na porządne commity Conventional Commits.
5. Zaktualizuj `docs/PROGRESS.md` (wiersz 00c), `docs/THREAT-MODEL.md` (łańcuch dostaw, obraz), a w razie potrzeby `docs/BACKLOG.md` i `docs/OPERATIONS.md`.
6. Zmerguj `--ff-only` do `main`, wypchnij `main` i branch, a potem zaktualizuj ten plik.

## Potem

- **Etap 01a** (SharedKernel domeny). Wymaga akceptacji planu i ADR-ów przez właściciela (BACKLOG Q-16). Jeśli akceptacji nie ma, zatrzymaj się i zapytaj.
- Dalej według kolejności w `docs/PLAN.md` §1: 01b, 01c, 02a… Frontend F0 może ruszyć po 01b.
- Przy każdym etapie stosuj „PROMPT ETAPU” (CZĘŚĆ C w `MojeKPiR-prompt.md`): jeden etap = jedna sesja, branch `etap-NN-nazwa`, na końcu podsumowanie i STOP.

## Zasady pracy (obowiązkowe)

- **Commity tylko jako właściciel:** bez `Co-Authored-By`, bez stopek i wzmianek o Claude/AI w commitach i PR-ach (patrz `CLAUDE.md`, sekcja Git). Autorem jest użytkownik z `git config`. Lokalnie jest hook `commit-msg`, który wycina takie linie, ale w chmurze go nie ma, więc pilnuj tego sam.
- **Modele:** planowanie i ADR-y na mocniejszym modelu (Opus), implementacja slice'ów na Sonnecie, proste zmiany mechaniczne na Haiku.
- Nie zgaduj przepisów podatkowych: weryfikuj w źródłach, a niejasności zapisuj w `docs/BACKLOG.md`.

## Otwarte pytania do właściciela (szczegóły w `docs/BACKLOG.md`)

- Akceptacja planu i ADR 001–009.
- Licencja QuestPDF (Community poniżej 1 mln USD) albo inna biblioteka PDF; PDFsharp od 6.5 jest na AGPL. Potrzebne przed 05d.
- Wysyłka JPK do MF w v1? MT938 czy MT940 i które banki? Token do testowego KSeF? Azure jako chmura docelowa? Z jakich programów import? Angular Material czy PrimeNG? Od którego roku podatkowego?
