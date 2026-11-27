# Co dalej — przekazanie pracy

Stan na 2026-11-27. Ten plik czyta każda nowa sesja (lokalna, chmurowa, zaplanowana) przed rozpoczęciem pracy.

## Stan

| Etap | Status | Branch |
|---|---|---|
| Plan + ADR-001…009 | zaakceptowane (PLAN §10, BACKLOG) | `main` |
| 00a, 00b, 00c | zrobione, na `main` (Docker/CI do weryfikacji lokalnie, Q-18) | `main` |
| 01a SharedKernel, 01b kernel aplikacji | zrobione, PR #1 | `ccr-61f5c9b9-7ur9se` |

## Następny krok: Etap 01c (Infrastructure)

Po scaleniu PR #1. Rozmiar L; testy z Testcontainers wymagają Dockera (w chmurze brak demona — robić lokalnie albo na PostgreSQL z apt).

- Chmura: `apt-get install -y dotnet-sdk-10.0` daje 10.0.115, a `global.json` wymaga 10.0.404 — lokalnie podmień na czas pracy i NIE commituj. Alternatywa: dotnet-install.sh (host builds.dotnet.microsoft.com bywa zablokowany).
- Do zweryfikowania lokalnie (Q-18): `docker build -f src/MojeKpir.Api/Dockerfile .`, `docker compose up -d` + `/health/live`, Trivy, CodeQL (wymaga włączenia code scanning w ustawieniach repo), Stryker dla Domain.
- Q-17: SeaweedFS zamiast MinIO (ADR-006) — czeka na akceptację właściciela. D-01a-1: FsCheck vs pętle z ziarnem. ADR-010/011 do akceptacji.

## Potem

- Kolejność wg `docs/PLAN.md` §1: 01c, 02a… Frontend F0 po 01b. Nowy etap 07d (wysyłka JPK), 13c odłożony, role własne w 02b.
- Przy każdym etapie stosuj „PROMPT ETAPU” (CZĘŚĆ C w `MojeKPiR-prompt.md`), branch `etap-NN-nazwa`.

## Zasady pracy (obowiązkowe)

- **Commity tylko jako właściciel:** bez `Co-Authored-By`, bez stopek i wzmianek o Claude/AI w commitach i PR-ach (patrz `CLAUDE.md`, sekcja Git). Autorem jest użytkownik z `git config`. Lokalnie jest hook `commit-msg`, który wycina takie linie, ale w chmurze go nie ma, więc pilnuj tego sam.
- **Modele:** planowanie i ADR-y na mocniejszym modelu (Opus), implementacja slice'ów na Sonnecie, proste zmiany mechaniczne na Haiku.
- Nie zgaduj przepisów podatkowych: weryfikuj w źródłach, a niejasności zapisuj w `docs/BACKLOG.md`.

## Otwarte pytania do właściciela (szczegóły w `docs/BACKLOG.md`)

- Q-07: zakres ulg PIT/ZUS w v1 i zbieg tytułów ZUS (przed 09a).
- Q-09: usunięcie firmy — natychmiast po pobraniu backupu czy po okresie retencji (przed 13b).
