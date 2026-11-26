# ADR-007: Konwencje danych

- **Status:** Zaakceptowany (2026-11-26)
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu

## Kontekst

CLAUDE.md i SPEC wymagają: `Money` = `decimal` + waluta (zero `double`/`float`), czas przez `TimeProvider`, daty jako `DateOnly`, optymistyczna współbieżność (`xmin`), PostgreSQL. Identyfikatory nie mogą ujawniać liczności danych ani być przewidywalne (bezpieczeństwo, SPEC §7).

## Decyzja

1. **Identyfikatory:** UUIDv7 generowane przez `IIdGenerator` (`Guid.CreateVersion7(timeProvider.GetUtcNow())`), opakowane w silnie typowane `readonly record struct {X}Id` (np. `KontrahentId`); konwertery EF i JSON dla typów ID.
2. **Nazewnictwo w bazie:** snake_case przez `EFCore.NamingConventions`; prefiks tabel per moduł (ADR-002).
3. **Typy liczbowe:**
   - kwoty: `numeric(18,2)`;
   - kursy walut: `numeric(18,6)`;
   - ilości: `numeric(18,4)`;
   - procenty/stawki: `numeric(7,4)`.
   W kodzie zawsze `decimal`; `Money(decimal Kwota, Waluta Waluta)` z zaokrągleniami jawnie określonymi regułą (nie domyślnym `Math.Round`).
4. **Daty i czas:** daty biznesowe `DateOnly` → `date`; znaczniki czasu `DateTimeOffset` w UTC → `timestamptz`. Strefa biznesowa `Europe/Warsaw` przez `IBusinessCalendar` (konwersja instant → `DateOnly`). Zakaz `DateTime.Now/UtcNow` i `DateTimeOffset.Now` (BannedApiAnalyzers) — wyłącznie `TimeProvider`.
5. **Współbieżność:** systemowa kolumna PostgreSQL `xmin` jako token współbieżności; ETag w API (ADR-010).
6. **Enumy:** zapisywane w bazie jako tekst (stabilne kody), nie liczby.
7. **`TenantId`** w każdej tabeli danych tenanta (ADR-015, etap 02b).

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Guid v4 | Losowe — fragmentacja indeksów B-tree przy wstawianiu. |
| ULID | Zewnętrzna biblioteka i typ; .NET 9+ ma natywny UUIDv7 w `Guid`. |
| `bigint` identity | Ujawnia liczność i jest przewidywalny (enumeracja) — odrzucone ze względów bezpieczeństwa. |
| `double`/`float` dla kwot | Błędy zaokrągleń — zakazane (CLAUDE.md). |

## Konsekwencje

- **Pozytywne:** monotoniczne, nieprzewidywalne ID; brak błędów zaokrągleń; jednoznaczne strefy czasowe.
- **Negatywne:** UUIDv7 ujawnia przybliżony czas utworzenia rekordu (akceptowalne — czas utworzenia nie jest tajny); konwertery dla każdego typu ID.
- **Egzekwowanie:** BannedApiAnalyzers (`DateTime.Now`, `Guid.NewGuid` w Domain/Application), test architektury (brak `double`/`float` w Domain), testy konwencji modelu EF (precyzja `decimal`).

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| RFC 9562 (UUIDv7) | https://www.rfc-editor.org/rfc/rfc9562 | 2026-11-26 | format UUID wersji 7 |
| `Guid.CreateVersion7` (.NET) | https://learn.microsoft.com/dotnet/api/system.guid.createversion7 | 2026-11-26 | dostępne od .NET 9 |
| PostgreSQL system columns (`xmin`) | https://www.postgresql.org/docs/current/ddl-system-columns.html | 2026-11-26 | — |
