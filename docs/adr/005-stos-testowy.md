# ADR-005: Stos testowy i testy architektury

- **Status:** Proponowany
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu

## Kontekst

SPEC §10–11 wymaga: xUnit, Shouldly lub AwesomeAssertions, Testcontainers, Bogus, FsCheck, golden files dla XML, Stryker.NET, progów pokrycia (Domain ≥ 90%, Application ≥ 85%) i testów architektury łamiących build.

## Decyzja

| Obszar | Wybór | Licencja (NuGet, 2026-11-26) |
|---|---|---|
| Framework | **xUnit v3** (`xunit.v3`, stabilna 4.0.3); powrót do 2.x tylko, jeśli w 00b okaże się, że FsCheck/Verify nie mają stabilnej integracji z v3 | Apache-2.0 |
| Asercje | **Shouldly** | BSD-3-Clause |
| Mocki | **NSubstitute** | BSD-3-Clause |
| Dane testowe | **Bogus** + buildery | MIT |
| Property-based | **FsCheck** 3.x | BSD-3-Clause |
| Baza w testach | **Testcontainers.PostgreSql** + **Respawn** | MIT / Apache-2.0 |
| Snapshoty / golden files | **Verify** (`Verify.XunitV3`) | MIT |
| Czas | `Microsoft.Extensions.TimeProvider.Testing` | MIT |
| Architektura | **NetArchTest.eNhancedEdition** + testy refleksyjne + `Microsoft.CodeAnalysis.BannedApiAnalyzers` | MIT / MIT |
| Mutacje | **Stryker.NET** (`dotnet-stryker`) | Apache-2.0 |
| Pokrycie | **coverlet** (`coverlet.collector`) | MIT |

Projekty testowe wg SPEC §3. Testy integracyjne wyłącznie na prawdziwym PostgreSQL (Testcontainers), bez providera InMemory.

## Alternatywy

| Alternatywa | Licencja | Powód odrzucenia |
|---|---|---|
| FluentAssertions ≥ 8.0.0 | Xceed Community License (tylko użycie niekomercyjne) / komercyjna | Ograniczenie do użycia niekomercyjnego — wykluczone (ADR-006). |
| AwesomeAssertions (fork FA) | Apache-2.0 | Dopuszczalna alternatywa; Shouldly prostsze i wskazane w SPEC. |
| ArchUnitNET (`TngTech.ArchUnitNET`) | Apache-2.0 | Bogatsze API, ale cięższe; NetArchTest + testy refleksyjne wystarczą. Rezerwowo. |
| xUnit 2.x | Apache-2.0 | Linia utrzymaniowa; v3 to bieżąca linia. |

## Konsekwencje

- **Pozytywne:** wyłącznie licencje permisywne, realna baza w testach (RLS, `xmin`, `SKIP LOCKED`).
- **Negatywne:** testy integracyjne wymagają Dockera lokalnie i w CI; dłuższy czas testów.
- **Egzekwowanie:** Central Package Management, raport licencji w CI (ADR-006), progi pokrycia w CI od 01a/01b.

## Źródła i data weryfikacji

Pełna tabela licencji z URL-ami i wersjami: ADR-006. Data weryfikacji: 2026-11-26.
