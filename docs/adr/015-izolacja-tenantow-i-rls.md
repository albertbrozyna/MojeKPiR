# ADR-015: Izolacja tenantów i RLS

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02b

## Decyzja — trzy warstwy

1. **Aplikacja:** tenant wyłącznie z tokenu (claim `tid`, wydawany przez `auth/switch-tenant` po sprawdzeniu członkostwa); `TenantContextBehavior`/`AuthorizationBehavior` wymagają aktywnego członkostwa i uprawnienia przy każdym żądaniu (uprawnienia nie są w tokenie).
2. **EF Core:** globalny query filter dla każdej encji `ITenantOwned` (nakładany automatycznie w `AppDbContext`); `TenantSaveChangesInterceptor` uzupełnia pusty `TenantId` i rzuca `CrossTenantWriteException` przy zapisie poza kontekstem. `IgnoreFilter(powód)` wyłącza **wyłącznie** filtr EF i jest dozwolony tylko w `*.Jobs`/`*.System` (test architektury).
3. **PostgreSQL RLS:** dla każdej tabeli z `tenant_id` `ENABLE` + `FORCE ROW LEVEL SECURITY` i polityka `tenant_isolation` (`USING` i `WITH CHECK`) po `current_setting('app.current_tenant')`. `TenantConnectionInterceptor` ustawia `app.current_tenant` i `app.current_user` po **każdym** otwarciu połączenia (pusty string przy braku — wtedy zero wierszy); `ITenantContext.SwitchAsync` aktualizuje wartość na otwartym połączeniu. Helper `TenantRls.Enable(tabela)` używany w migracjach; test pilnuje, że każda tabela z `tenant_id` (poza `outbox_messages`) ma RLS i politykę — także dla przyszłych migracji.

## Rozstrzygnięcia

- **Tabele systemowe bez RLS:** `tenants` (rejestr), `outbox_messages`/`inbox_consumed`, `qrtz_*`, `identity_*`, `sesje_uzytkownikow`, `refresh_tokens`, klucze. (D-01c-1: outbox/inbox/qrtz pozostają systemowe; `tenant_id` w outboxie to metadana routingu.)
- **`czlonkostwa`:** odczyt dopuszcza też wiersze własne (`user_id = app.current_user`) — „moje firmy” i przełączanie bez kontekstu tenanta; zapis zawsze wymaga zgodności z tenantem (`WITH CHECK`). Zaproszenia akceptowane są po tokenie niosącym id tenanta (nie tajne), po czym kontekst jest przełączany na ten tenant.
- Obcy zasób → **404** (filtr i RLS go nie widzą), nieodróżnialny od nieistniejącego.
- Uprawnienia i role członków jako kolumny tablicowe (`role.uprawnienia text[]`, `czlonkostwa.role_ids uuid[]`) zamiast tabel łączących — mniej tabel z RLS, prostsze zapytania.

## Konsekwencje

- Rola `mojekpir_app` nie ma `BYPASSRLS` (test z 01c); migracje wykonuje owner (nie wstawia danych tenantów).
- Pula połączeń: `set_config` przy każdym otwarciu + reset Npgsql (test `Pula_polaczen_nie_przenosi_kontekstu_tenanta`).
- Joby systemowe iterują po tenantach (`ITenantRepository.ListIdsAsync`) i ustawiają kontekst per tenant — RLS nadal obowiązuje.
