# MojeKPiR

System do samodzielnego prowadzenia uproszczonej księgowości jednoosobowej działalności gospodarczej (z możliwością obsługi wielu firm): faktury i KSeF, Księga Przychodów i Rozchodów (KPiR), VAT i JPK, zaliczki na podatek dochodowy, ZUS, środki trwałe, rozrachunki, terminy.

> **Zastrzeżenie:** MojeKPiR jest narzędziem pomocniczym i **nie zastępuje doradcy podatkowego ani biura rachunkowego**. Przepisy (KSeF, JPK, wzór KPiR, stawki, limity, terminy) często się zmieniają. Wartości reguł podatkowych w systemie mają źródło i datę weryfikacji, ale odpowiedzialność za poprawność rozliczeń i deklaracji ponosi użytkownik. W razie wątpliwości skonsultuj się z doradcą podatkowym.

## Status

Projekt na etapie przygotowania (dokumentacja i decyzje architektoniczne). Postęp: [`docs/PROGRESS.md`](docs/PROGRESS.md).

## Technologie

- **Backend:** .NET 10, ASP.NET Core (Minimal API), Clean Architecture (Domain / Application / Infrastructure / Api), DDD, CQRS, multi-tenant (TenantId + filtry EF + PostgreSQL RLS).
- **Baza:** PostgreSQL (EF Core + Npgsql).
- **Frontend:** Angular + TypeScript w katalogu `web/` (etapy F, od F0).
- **Uruchomienie:** `docker compose` (lokalnie), kontener + Terraform (chmura, etap późny).

## Uruchomienie w 5 minut

Wymagania: Docker z `docker compose` v2 (do budowy i testów bez Dockera: .NET SDK z `global.json`).

```bash
git clone https://github.com/albertbrozyna/MojeKPiR.git
cd MojeKPiR
cp .env.example .env   # zmień hasła i klucze; .env nigdy nie trafia do repozytorium
docker compose up -d --build
curl http://127.0.0.1:8080/health/live   # 200 = API działa
```

Usługi (porty wyłącznie na `127.0.0.1`, zmienne w `.env`):

| Usługa | Adres | Uwagi |
|---|---|---|
| API | http://127.0.0.1:8080 | `/health/live`, `/health/ready`; w `Development` także `/openapi/v1.json` i `/scalar` |
| PostgreSQL 17 | `127.0.0.1:5432`, baza `mojekpir` | role `mojekpir_owner` (właściciel), `mojekpir_app` (aplikacja, bez `BYPASSRLS`) |
| Magazyn S3 (SeaweedFS) | http://127.0.0.1:8333 | bucket `mojekpir`; klucze aplikacji ograniczone do bucketu |
| Mailpit | UI http://127.0.0.1:8025, SMTP `127.0.0.1:1025` | przechwytuje pocztę wysyłaną lokalnie |
| Ollama (profil `ai`) | http://127.0.0.1:11434 | `docker compose --profile ai up -d` |
| Aspire Dashboard (profil `observability`) | http://127.0.0.1:18888 | ustaw `OTEL_EXPORTER_OTLP_ENDPOINT=http://aspire-dashboard:18889` w `.env` |

Zatrzymanie: `docker compose down` (z usunięciem danych: `docker compose down -v`).
Budowa i testy bez kontenerów: `dotnet build -v q --nologo`, `dotnet test --nologo`.

## Dokumentacja

| Dokument | Zawartość |
|---|---|
| [`docs/SPEC.md`](docs/SPEC.md) | Specyfikacja wymagań |
| [`docs/PLAN.md`](docs/PLAN.md) | Plan etapów realizacji |
| [`docs/PROGRESS.md`](docs/PROGRESS.md) | Stan realizacji etapów |
| [`docs/BACKLOG.md`](docs/BACKLOG.md) | Odłożone funkcje, pytania o przepisy, dług techniczny |
| [`docs/adr/`](docs/adr/) | Decyzje architektoniczne (ADR) |
| [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) | Architektura (C4 w Mermaid), warstwy, moduły |
| [`docs/THREAT-MODEL.md`](docs/THREAT-MODEL.md) | Model zagrożeń (STRIDE) |
| [`docs/OPERATIONS.md`](docs/OPERATIONS.md) | Konfiguracja, migracje, backup, rotacja kluczy, runbook |
| [`docs/GLOSSARY.md`](docs/GLOSSARY.md) | Glosariusz PL→EN |
| [`docs/ZRODLA.md`](docs/ZRODLA.md) | Rejestr weryfikacji przepisów w źródłach pierwotnych |
| [`docs/PERMISSIONS.md`](docs/PERMISSIONS.md) | Uprawnienia i mapowanie ról |
| [`CLAUDE.md`](CLAUDE.md) | Zasady pracy w repozytorium |

## Bezpieczeństwo

Sekretów nie przechowuje się w repozytorium. Podatności zgłaszaj prywatnie właścicielowi repozytorium (nie przez publiczne issue).
