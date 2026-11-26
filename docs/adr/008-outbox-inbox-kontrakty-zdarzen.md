# ADR-008: Outbox/inbox i kontrakty zdarzeń

- **Status:** Zaakceptowany (2026-11-26)
- **Data:** 2026-11-26
- **Etap:** 00a (implementacja: 01c)
- **Decydujący:** właściciel projektu

## Kontekst

SPEC §3 i §10 wymagają komunikacji modułów przez zdarzenia oraz Transactional Outbox (at-least-once, idempotentni konsumenci). SPEC §9.8 wymaga wersjonowanych kontraktów zdarzeń. Instalacja domowa nie może wymagać brokera wiadomości.

## Decyzja

1. **Tabela `outbox_messages`:** `id` (UUIDv7), `type` (`"{modul}.{zdarzenie}.v{N}"`), `payload jsonb`, `tenant_id`, `correlation_id`, `causation_id`, `occurred_at`, `processed_at`, `attempts`, `next_attempt_at`, `last_error` (przycięty, bez danych wrażliwych), `dead_lettered_at`.
2. **Zapis w tej samej transakcji** co zmiana agregatu — interceptor `SaveChanges` zbiera zdarzenia z agregatów.
3. **Procesor** jako `BackgroundService`: pobieranie partii `FOR UPDATE SKIP LOCKED`, retry z wykładniczym backoffem i jitterem, dead-letter po N próbach (widoczny w API admina).
4. **Gwarancja at-least-once**; konsumenci idempotentni przez tabelę `inbox_consumed(message_id, consumer)` zapisywaną w transakcji konsumenta.
5. **Kontrakty:** klasy zdarzeń z atrybutem `[EventContract("nazwa", wersja)]`, payload wyłącznie z typów prostych (bez typów domenowych); zmiana niezgodna wstecz = nowa wersja + upcaster dla starych wiadomości.
6. Kontekst tenanta przy przetwarzaniu ustawiany z `tenant_id` wiadomości (RLS — ADR-015); outbox/inbox to tabele systemowe bez RLS, dostępne tylko z Infrastructure.

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| MassTransit outbox | v9+ licencja komercyjna (ADR-006); v8 bez wsparcia. |
| Wolverine outbox | Ciężki, narzuca model aplikacji (ADR-003). |
| CDC (Debezium) | Dodatkowe komponenty (Kafka/Connect) — za ciężkie dla instalacji domowej. |
| Publikacja w pamięci po commit | Utrata zdarzeń przy awarii między commitem a publikacją. |

## Konsekwencje

- **Pozytywne:** brak brokera, spójność transakcyjna, gotowość do późniejszego wydzielenia modułu (wymiana procesora na publikację do brokera bez zmian w modułach).
- **Negatywne:** opóźnienie przetwarzania (polling), obciążenie bazy; wymagane czyszczenie przetworzonych wiadomości (job retencji).
- **Egzekwowanie:** test architektury (payload z typów prostych, atrybut `[EventContract]` na każdym zdarzeniu integracyjnym), testy integracyjne współbieżności procesora (01c).

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| PostgreSQL `SELECT … FOR UPDATE SKIP LOCKED` | https://www.postgresql.org/docs/current/sql-select.html | 2026-11-26 | klauzula blokowania |
| MassTransit licencja v9 | https://massient.com/license | 2026-11-26 | komercyjna (ADR-006) |
