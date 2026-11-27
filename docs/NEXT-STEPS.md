# Co dalej — przekazanie pracy

Stan na 2026-11-27. Ten plik czyta każda nowa sesja (lokalna, chmurowa, zaplanowana) przed rozpoczęciem pracy.

## Stan

| Etap | Status | Branch |
|---|---|---|
| Plan (`docs/PLAN.md`) + ADR-001…009 | zaakceptowane przez właściciela 2026-11-26 (rozstrzygnięcia w PLAN §10 i BACKLOG) | `main` |
| 00a ADR-y + dokumentacja | zrobiony, zmergowany | `main` |
| 00b szkielet solucji + testy architektury | zrobiony, zmergowany (build 0 ostrzeżeń, 39/39 testów) | `main` |
| 00c Docker, compose, CI | zrobiony, zmergowany (build 0 ostrzeżeń, 39/39; Docker/CI do weryfikacji lokalnie) | `main` |

## Następny krok: Etap 01a (SharedKernel domeny)

Plan i ADR-y zaakceptowane (Q-16). Zacznij od `### Etap 01a` w `docs/PLAN.md`, branch `etap-01a-sharedkernel`.

- Środowisko chmurowe nie ma dotnet SDK: `curl -sSL https://dot.net/v1/dotnet-install.sh | bash -s -- --channel 10.0 --install-dir /root/.dotnet`, potem `export PATH=$PATH:/root/.dotnet`. Docker CLI jest, daemona brak.
- Do zweryfikowania lokalnie po 00c (Q-18): `docker build -f src/MojeKpir.Api/Dockerfile .`, `docker compose up -d` + `curl /health/live`, Trivy, uruchomienie workflowów na GitHub, `dotnet format --verify-no-changes`.
- Q-17: SeaweedFS zamiast MinIO w compose (ADR-006) — czeka na akceptację właściciela.

## Potem

- Kolejność wg `docs/PLAN.md` §1: 01b, 01c, 02a… Frontend F0 po 01b. Nowy etap 07d (wysyłka JPK), 13c odłożony, role własne w 02b.
- Przy każdym etapie stosuj „PROMPT ETAPU” (CZĘŚĆ C w `MojeKPiR-prompt.md`), branch `etap-NN-nazwa`.

## Zasady pracy (obowiązkowe)

- **Commity tylko jako właściciel:** bez `Co-Authored-By`, bez stopek i wzmianek o Claude/AI w commitach i PR-ach (patrz `CLAUDE.md`, sekcja Git). Autorem jest użytkownik z `git config`. Lokalnie jest hook `commit-msg`, który wycina takie linie, ale w chmurze go nie ma, więc pilnuj tego sam.
- **Modele:** planowanie i ADR-y na mocniejszym modelu (Opus), implementacja slice'ów na Sonnecie, proste zmiany mechaniczne na Haiku.
- Nie zgaduj przepisów podatkowych: weryfikuj w źródłach, a niejasności zapisuj w `docs/BACKLOG.md`.

## Otwarte pytania do właściciela (szczegóły w `docs/BACKLOG.md`)

- Q-07: zakres ulg PIT/ZUS w v1 i zbieg tytułów ZUS (przed 09a).
- Q-09: usunięcie firmy — natychmiast po pobraniu backupu czy po okresie retencji (przed 13b).
