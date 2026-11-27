# ADR-019: Audyt z łańcuchem hashy

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02c

## Decyzja

- **Zakres:** domyślnie wszystkie komendy (`IBaseCommand`) są audytowane; wyłączenie tylko przez `[NieAudytowane("powód")]`. `AuditBehavior` [800] działa **w transakcji komendy** (wpis i zmiana powstają razem albo wcale); `AuditFailureBehavior` [150] zapisuje porażki (poza walidacją — także odmowy uprawnień i nieudane logowania) w **osobnej transakcji**, bo komenda wycofuje własną. Zasób: `IAuditSubject` na żądaniu lub odpowiedzi. Przed/po: `IAuditChangeCollector` czyta różnice z `ChangeTracker` (tylko encje tenanta; pola `[Wrazliwe]` oraz hashe/tokeny maskowane `***`).
- **Łańcuch:** per tenant (`audit_chain_heads`, `tenant_id` = `Guid.Empty` dla łańcucha instancji); głowa blokowana `FOR UPDATE` → `seq` ciągły, zapisy jednego tenanta szeregowane. `hash = SHA-256(kanoniczny JSON pól wpisu z prev_hash)`; kanoniczny JSON: posortowane klucze, bez białych znaków, czas UTC z mikrosekundami (jsonb nie zachowuje formatowania — hash liczony po parsowaniu).
- **Append-only:** aplikacja ma tylko `SELECT/INSERT` na `audit_entries`; trigger `BEFORE UPDATE/DELETE/TRUNCATE` blokuje także właściciela (można go jedynie wyłączyć świadomie jako owner). Manipulacja przez właściciela jest wykrywana przez `POST /audyt/weryfikacja` (zły hash, zła ciągłość `seq`/`prev_hash`, obcięcie względem głowy).
- **RLS:** wpisy tenanta po `tenant_id`; wpisy instancji (`tenant_id IS NULL`) zapisywane i czytane tylko bez kontekstu tenanta; aplikacja zawsze filtruje po tenancie. Zdarzenia konta (logowanie, reuse tokenu) → łańcuch instancji.
- **Maskowanie logów:** `SensitiveDestructuringPolicy` (Serilog) maskuje właściwości `[Wrazliwe]` i nazwy typu hasło/token/sekret/rachunek/authorization/cookie, IBAN skracany; `LoggingBehavior` nie loguje treści żądań. `Log.Logger` nie jest nadpisywany (`preserveStaticLogger`).

## Konsekwencje

- Łańcuch instancji serializuje wszystkie komendy bez tenanta (logowanie, rejestracja) — krótka blokada; do zmierzenia w 14b.
- Zapis porażki w osobnej transakcji nie jest atomowy z komendą (świadomie).
- Brak endpointu `GET /admin/audyt` (instancja) — BACKLOG.
