# ADR-043: Generowanie klienta API (NSwag)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** F0

## Decyzja

NSwag `nswag.consolecore` 14.6.3 (MIT, `.config/dotnet-tools.json`) generuje klienta TypeScript (Angular `HttpClient`, typy jako interfejsy, daty/kwoty jako `string`) z `docs/api/openapi-v1.json` do `web/src/app/api/generated/api-client.ts` (commitowany, wyłączony z lintu i Prettiera). `npm run api:generate` = generator + `scripts/postprocess-api.mjs`; CI (`web.yml`) regeneruje i wymaga braku różnic.

## Poprawki po generacji (znane wady snapshotu/generatora)

1. Snapshot zawiera ścieżki `/api/v{version}/…` bez parametru wersji → klient dostaje `/api/v1/`. Docelowo naprawić po stronie API (parametr `version` w dokumencie OpenAPI) — BACKLOG O-F0-1.
2. Parametr zapytania `do` (`GET /audyt`) to słowo zastrzeżone JS → zmienna `doDaty`, nazwa w URL bez zmian.
