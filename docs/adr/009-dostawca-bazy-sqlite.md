# ADR-009: Dostawca bazy i strategia SQLite

- **Status:** Zaakceptowany (2026-11-26)
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu

## Kontekst

SPEC §2 i §6 wskazują PostgreSQL jako bazę, wymagają dostawcy za konfiguracją (`Database:Provider`) z izolacją funkcji specyficznych w `IDbProviderStrategy` i każą przed trybem SQLite napisać ADR z kosztami. Bezpieczeństwo multi-tenant opiera się na RLS (ADR-015), którego SQLite nie ma.

## Decyzja

1. **W v1 wyłącznie PostgreSQL.** `Database:Provider` jest walidowany przy starcie (`ValidateOnStart`); jedyna dopuszczalna wartość: `PostgreSQL`.
2. Funkcje specyficzne dla PostgreSQL (RLS i `set_config`, `jsonb`, `FOR UPDATE SKIP LOCKED`, `pg_trgm`, `xmin`) za `IDbProviderStrategy` w Infrastructure.
3. **SQLite odroczony** do etapu opcjonalnego 26 z osobnym ADR-040 (analiza kosztów: osobny zestaw migracji, brak RLS → wyłącznie tryb single-tenant, brak `SKIP LOCKED`, inne typy i precyzja `decimal`, brak `xmin`).
4. Minimalna wspierana wersja PostgreSQL ustalana w 00c (obraz w `docker compose`) i zapisywana w `docs/OPERATIONS.md`.

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| SQLite od początku | Podwaja koszt migracji i testów; brak RLS osłabia izolację tenantów. |
| Abstrakcja wielu dostawców (SQL Server, MySQL) | Brak wymagania; koszt bez konsumenta (SPEC §11: brak abstrakcji „na zapas” poza portami §6). |

## Konsekwencje

- **Pozytywne:** pełne wykorzystanie PostgreSQL (RLS, `jsonb`, `SKIP LOCKED`), jeden zestaw migracji i testów.
- **Negatywne:** instalacja lokalna wymaga kontenera PostgreSQL (rozwiązane przez `docker compose`).
- **Egzekwowanie:** walidacja opcji przy starcie; testy integracyjne wyłącznie na PostgreSQL (Testcontainers).

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| PostgreSQL Row Security Policies | https://www.postgresql.org/docs/current/ddl-rowsecurity.html | 2026-11-26 | RLS |
| SQLite — brak RLS (dokumentacja funkcji SQL) | https://www.sqlite.org/lang.html | 2026-11-26 | brak mechanizmu polityk wierszy |
