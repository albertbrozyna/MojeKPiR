# MojeKPiR

System do samodzielnego prowadzenia uproszczonej księgowości jednoosobowej działalności gospodarczej (z możliwością obsługi wielu firm): faktury i KSeF, Księga Przychodów i Rozchodów (KPiR), VAT i JPK, zaliczki na podatek dochodowy, ZUS, środki trwałe, rozrachunki, terminy.

> **Zastrzeżenie:** MojeKPiR jest narzędziem pomocniczym i **nie zastępuje doradcy podatkowego ani biura rachunkowego**. Przepisy (KSeF, JPK, wzór KPiR, stawki, limity, terminy) często się zmieniają. Wartości reguł podatkowych w systemie mają źródło i datę weryfikacji, ale odpowiedzialność za poprawność rozliczeń i deklaracji ponosi użytkownik. W razie wątpliwości skonsultuj się z doradcą podatkowym.

## Co to jest

MojeKPiR to samodzielnie uruchamiany (self-hosted) program do księgowości jednoosobowej działalności gospodarczej w Polsce — dla właściciela JDG, który chce prowadzić dokumenty i rozliczenia u siebie, bez zewnętrznego abonamentu. Cel produktu: pokryć podstawową działalność JDG (faktury i KSeF, KPiR/ryczałt, VAT/JPK, ZUS, PIT, środki trwałe, rozrachunki, raporty, kalendarz terminów).

## Funkcje (stan: patrz „Status”)

- Wiele firm (tenantów) na jednej instancji z izolacją danych (filtry EF + PostgreSQL RLS), role i uprawnienia, MFA, klucze API, dziennik audytu z łańcuchem hashy.
- Kontrahenci (rachunki szyfrowane), profil i ustawienia podatkowe firmy z osią czasu, numeracja dokumentów, reguły podatkowe jako dane z datą obowiązywania i źródłem.
- Interfejs sterowany przez backend (formularze, listy, menu i **przyciski** z serwera) — przyciski konfigurowalne bez kodu (kolejność, etykiety, grupy, ikony, potwierdzenia, skróty, ukrywanie) oraz **akcje własne** wywołujące podpisany webhook ([ADR-047](docs/adr/047-dostosowanie-akcji-i-akcje-wlasne.md)).
- Rozszerzalność przez moduły i (docelowo) pluginy; pola własne w planie ([`docs/PLAN.md`](docs/PLAN.md)).
- Faktury, KSeF, KPiR/VAT/JPK, ZUS i PIT — **w planie**, jeszcze niezaimplementowane.

## Status

Projekt w aktywnym rozwoju (wczesna faza): fundamenty (tożsamość, multi-tenancy, bezpieczeństwo, szyfrowanie, audyt), profil firmy, kontrahenci, numeracja i szkielet interfejsu są gotowe; rdzeń księgowy (faktury, KPiR, VAT) dopiero powstaje. **Nie używaj do prawdziwych rozliczeń.** Postęp: [`docs/PROGRESS.md`](docs/PROGRESS.md), plan: [`docs/PLAN.md`](docs/PLAN.md).

## Licencja

MojeKPiR jest udostępniany na licencji [PolyForm Small Business 1.0.0](LICENSE): **bezpłatnie dla osób prywatnych oraz firm zatrudniających mniej niż 100 osób i osiągających przychód poniżej 1 mln USD rocznie** (próg waloryzowany inflacją, szczegóły w tekście licencji); większe firmy potrzebują osobnej licencji komercyjnej od właściciela. To oprogramowanie **source-available, a nie open source w rozumieniu OSI**. Uzasadnienie i konsekwencje (wkład zewnętrzny, zależności): [ADR-048](docs/adr/048-licencja-projektu.md) (status: zaproponowany). Zasady współpracy: [`CONTRIBUTING.md`](CONTRIBUTING.md), [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).

## Technologie

- **Backend:** .NET 10, ASP.NET Core (Minimal API), Clean Architecture (Domain / Application / Infrastructure / Api), DDD, CQRS, multi-tenant (TenantId + filtry EF + PostgreSQL RLS).
- **Baza:** PostgreSQL (EF Core + Npgsql).
- **Frontend:** Angular + TypeScript w katalogu `web/` (etapy F, od F0).
- **Uruchomienie:** `docker compose` (lokalnie), kontener + Terraform (chmura, etap późny).

## Uruchomienie w 5 minut

Krótszy opis krok po kroku (pierwsze logowanie, poczta lokalna, webhooki): [`docs/QUICKSTART.md`](docs/QUICKSTART.md).

Wymagania: Docker z `docker compose` v2 (do budowy i testów bez Dockera: .NET SDK z `global.json`).

```bash
git clone https://github.com/albertbrozyna/MojeKPiR.git
cd MojeKPiR
scripts/bootstrap.sh   # tworzy .env z losowymi sekretami (nigdy nie trafia do repozytorium); ręcznie: cp .env.example .env i zmień hasła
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

Demo bez własnych danych: `docker compose run --rm -e Security__RequireMfaForPrivilegedRoles=false api seed-demo` (fikcyjna firma, kontrahenci, pola własne, załączniki; szczegóły w [QUICKSTART](docs/QUICKSTART.md#tryb-demo-dane-fikcyjne-bez-przepisów-podatkowych)).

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
| [`docs/QUICKSTART.md`](docs/QUICKSTART.md) | Szybki start |
| [`CONTRIBUTING.md`](CONTRIBUTING.md) | Jak współtworzyć (build, testy, konwencje, DCO) |
| [`CLAUDE.md`](CLAUDE.md) | Zasady pracy w repozytorium |

## Bezpieczeństwo

Sekretów nie przechowuje się w repozytorium. Podatności zgłaszaj prywatnie — zasady w [`SECURITY.md`](SECURITY.md) (nie przez publiczne issue).
