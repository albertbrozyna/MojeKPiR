# ADR-012: Joby w tle i migracje

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 01c

## Kontekst

Potrzebujemy harmonogramu zadań cyklicznych odpornego na wiele instancji API (klaster) i migracji bazy, które nigdy nie uruchamiają się z poziomu API.

## Decyzja

- **Quartz.NET 4.8.1** z `AdoJobStore` (`UsePersistentStore` + `UseClustering`), magazyn PostgreSQL (`Provider = "Npgsql"`, `PostgreSQLDelegate`, serializacja `SystemTextJsonObjectSerializer`). Tabele `qrtz_*` tworzone oficjalnym skryptem Quartz dla wersji pakietu (osadzony zasób, wykonywany `migrationBuilder.Sql` w migracji `Init`); rola `mojekpir_app` dostaje `SELECT/INSERT/UPDATE/DELETE` na tych tabelach.
- Abstrakcja `IRecurringJob` (Application) niezależna od Quartz; `RecurringJobAdapter : IJob` (Infrastructure) rozwiązuje job po nazwie przez DI i zamienia błąd na `JobExecutionException` bez `refireImmediately` (brak natychmiastowego powtórzenia — harmonogram i tak go wywoła ponownie zgodnie z cronem).
- Port `IBackgroundJobs` (zadania jednorazowe) odłożony do pierwszego konsumenta (06b — wysyłka KSeF), zgodnie z PLAN.
- **Migracje:** `dotnet ef migrations bundle` budowany w osobnym etapie Dockerfile (`migrator`, bazowany na `mcr.microsoft.com/dotnet/runtime-deps` chiseled, samowystarczalny `linux-x64`). Serwis `migrator` w compose łączy się rolą `mojekpir_owner` i kończy przed uruchomieniem `api` (`depends_on: service_completed_successfully`). API łączy się wyłącznie rolą `mojekpir_app` i nigdy nie wywołuje `Database.Migrate()` — reguła wymuszona testem architektury (do dodania: sprawdzenie braku `Database.Migrate` w assembly Api).

## Odrzucone alternatywy

- **Hangfire** — odrzucony w ADR-006/V-21 (licencja LGPL + wersja Pro dla klastrowania).
- **`IHostedService` bez persystencji** — nie przeżywa restartu ani wielu instancji; nie spełnia wymogu klastra.

## Konsekwencje

- Pierwsza instancja Quartz dodająca job/trigger "wygrywa" (upsert), kolejne węzły tylko dołączają się do klastra — potwierdzone testem `QuartzTests` (dwa węzły, jedno wykonanie).
- `ApiFactory` (testy integracyjne) usuwa rejestracje `IHostedService` (Quartz, procesor outboxa), żeby testy API były deterministyczne — zgodnie z PLAN ("ApiFactory... wyłącza OutboxProcessor hostowany").
