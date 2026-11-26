# Co dalej — przekazanie pracy

Stan na 2026-11-26. Ten plik czyta każda nowa sesja (lokalna, chmurowa, zaplanowana) przed rozpoczęciem pracy.

## Stan

| Etap | Status | Branch |
|---|---|---|
| Plan (`docs/PLAN.md`) + ADR-001…009 | zaakceptowane przez właściciela 2026-11-26 (rozstrzygnięcia w PLAN §10 i BACKLOG) | `main` |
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
