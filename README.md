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

> Sekcja zostanie uzupełniona w etapie 00c (Docker, `docker compose`).

Docelowo:

```bash
git clone https://github.com/albertbrozyna/MojeKPiR.git
cd MojeKPiR
cp .env.example .env   # uzupełnij wartości lokalne, nigdy nie commituj .env
docker compose up -d
```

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
