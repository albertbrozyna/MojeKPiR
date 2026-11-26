# ADR-004: Result/Error i wyjątki

- **Status:** Zaakceptowany (2026-11-26)
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu

## Kontekst

SPEC §10 wymaga `Result<T>`/`Error` zamiast wyjątków w przepływie biznesowym. Błędy muszą mapować się deterministycznie na `ProblemDetails` (RFC 9457) ze stabilnym `code` (PLAN §3.2). Domain zależy wyłącznie od BCL (SPEC §3).

## Decyzja

1. Własne typy w `MojeKpir.Domain/SharedKernel`: `Result`, `Result<T>`, `Error(Code, Message, ErrorType, Metadata)`.
2. `ErrorType`: `Validation`, `NotFound`, `Conflict`, `Forbidden`, `Unauthorized`, `BusinessRule`, `Failure`.
3. Mapowanie na HTTP (w Api): Validation → 400, Unauthorized → 401, Forbidden → 403, NotFound → 404, Conflict → 409, BusinessRule → 422, Failure → 500 (bez szczegółów). Ostateczne mapowanie potwierdza ADR-010 (01b).
4. `Error.Code` jest stabilny, format `{modul}.{opis}` (ADR-001), stanowi część kontraktu API.
5. **Wyjątki tylko dla:** błędów programistycznych i naruszeń niezmienników „niemożliwych” przy poprawnym użyciu (np. dodanie `Money` w różnych walutach, `ArgumentNullException`) oraz awarii infrastruktury. Globalny handler zamienia je na 500 bez treści wyjątku i stack trace.
6. Brak niejawnych konwersji ukrywających błąd; odczyt `Value` przy porażce rzuca `InvalidOperationException`.

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| ErrorOr (MIT, zweryfikowane 2026-11-26) | Zależność zewnętrzna w Domain (sprzeczne z SPEC §3). |
| FluentResults / Ardalis.Result | j.w., bogatsze API niż potrzeba; licencji nie weryfikowano (odrzucone z powodów architektonicznych). |
| Wyjątki domenowe | Niejawny przepływ sterowania, koszt wydajnościowy, trudniejsze testy. |

## Konsekwencje

- **Pozytywne:** Domain bez zależności, jawne błędy w sygnaturach, spójne mapowanie na ProblemDetails.
- **Negatywne:** więcej kodu propagującego błędy; wymaga dyscypliny.
- **Egzekwowanie:** test architektury — handlery zwracają `Result`/`Result<T>`; testy mapowania `ErrorType` → status HTTP (01b).

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| RFC 9457 | https://www.rfc-editor.org/rfc/rfc9457 | 2026-11-26 | Problem Details for HTTP APIs |
| ErrorOr LICENSE.md | https://github.com/error-or/error-or/blob/main/LICENSE.md | 2026-11-26 | MIT |
