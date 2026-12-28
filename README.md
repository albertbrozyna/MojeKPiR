# MojeKPiR

System do samodzielnego prowadzenia uproszczonej księgowości jednoosobowej działalności gospodarczej (z możliwością obsługi wielu firm): faktury i KSeF, Księga Przychodów i Rozchodów (KPiR), VAT i JPK, zaliczki na podatek dochodowy, ZUS, środki trwałe, rozrachunki, terminy.

> **Zastrzeżenie:** MojeKPiR jest narzędziem pomocniczym i **nie zastępuje doradcy podatkowego ani biura rachunkowego**. Przepisy (KSeF, JPK, wzór KPiR, stawki, limity, terminy) często się zmieniają. Wartości reguł podatkowych w systemie mają źródło i datę weryfikacji, ale odpowiedzialność za poprawność rozliczeń i deklaracji ponosi użytkownik. W razie wątpliwości skonsultuj się z doradcą podatkowym.

## Co to jest

Samodzielnie uruchamiany (self-hosted) program do księgowości dla właściciela JDG, który chce prowadzić dokumenty i rozliczenia u siebie, bez abonamentu. Obsługuje też małe biuro rachunkowe z wieloma firmami klientów.

> **In English:** a self-hosted bookkeeping system for Polish sole traders: invoicing and KSeF (national e-invoicing), tax ledger, VAT/JPK, social security, income tax and settlements. .NET 10, PostgreSQL with row-level security, Angular. Built with heavy use of AI coding agents (see [below](#jak-powstał-ten-projekt)).

| Start i terminy | Faktury sprzedaży |
|---|---|
| ![Ekran startowy z najbliższymi terminami](docs/img/start.png) | ![Lista faktur sprzedaży](docs/img/faktury.png) |
| **Rozliczenia VAT** | **Rozrachunki** |
| ![Rozliczenia VAT według miesięcy](docs/img/vat.png) | ![Lista rozrachunków](docs/img/rozrachunki.png) |

Zrzuty pokazują firmę demo z fikcyjnymi danymi.

## Funkcje

- **Sprzedaż i zakupy:** faktury VAT, korekty, zaliczki, proformy, waluty z kursem NBP, faktury cykliczne, katalog towarów i usług, dokumenty zakupu.
- **KSeF:** plik FA(3), wysyłka, pobieranie zakupów, tryby offline i uzgodnienie. Domyślnie wyłączone.
- **Księgowość:** KPiR z auto-księgowaniem, ryczałt, spis z natury, środki trwałe, pojazdy, JPK_PKPIR i JPK_ST.
- **Podatki i składki:** ewidencja i rozliczenia VAT, JPK_V7, VAT-UE, zaliczki PIT, symulator form opodatkowania, ZUS.
- **Pieniądze:** rozrachunki, windykacja, import wyciągów z parowaniem wpłat, paczki przelewów.
- **Wiele firm:** role i uprawnienia, MFA, klucze API, tryb biura rachunkowego, dziennik audytu.
- **Dostosowanie bez zmian w kodzie:** pola własne, układy formularzy, przyciski, raporty, webhooki i pluginy (osobne DLL).

## Na co warto spojrzeć w kodzie

| Problem | Rozwiązanie | Gdzie |
|---|---|---|
| Dane jednej firmy nie mogą wyciec do drugiej | trzy warstwy: uprawnienia w aplikacji, filtry EF Core, PostgreSQL RLS na roli bez `BYPASSRLS` | [ADR-015](docs/adr/015-izolacja-tenantow-i-rls.md) |
| Zdarzenie nie może zginąć po zapisie do bazy | outbox/inbox, ponowienia z narastającym opóźnieniem, dead-letter | [ADR-008](docs/adr/008-outbox-inbox-kontrakty-zdarzen.md) |
| Manipulacja historią ma być wykrywalna | audyt tylko do dopisywania, z łańcuchem hashy SHA-256 dla każdej firmy | [ADR-019](docs/adr/019-audyt-lancuch-hashy.md) |
| Przepisy zmieniają się co roku | reguły podatkowe jako dane z datą obowiązywania i źródłem | [ADR-021](docs/adr/021-reguly-podatkowe-jako-dane.md) |
| Architektura nie może się rozjechać | testy zależności warstw i analizatory, które przerywają build | [ADR-005](docs/adr/005-stos-testowy.md) |

Wszystkie decyzje: [`docs/adr/`](docs/adr/).

## Jak powstał ten projekt

Większość kodu napisali agenci AI (Claude Code). Rolą autora było określanie wymagań, zakresu i zasad architektury, a także decyzje, których agent nie mógł podjąć sam. Zasady, według których pracowali agenci, są jawne w [`CLAUDE.md`](CLAUDE.md), a otwarte pytania w [`docs/BACKLOG.md`](docs/BACKLOG.md).

Poprawności pilnują automaty: 2272 testy backendu (jednostkowe, integracyjne na prawdziwym PostgreSQL, bezpieczeństwa i architektury) oraz 497 testów frontendu. Wszystkie przeszły 2026-12-28; 2 testy backendu są pomijane.

## Status

Projekt w aktywnym rozwoju. Podstawowy obieg JDG działa na danych demo, ale rozliczeń nie sprawdził doradca podatkowy, a wysyłka do KSeF nie przeszła jeszcze próby w środowisku testowym. **Nie używaj do prawdziwych rozliczeń.**

W planie: JPK_EWP, wysyłka plików JPK, pomiary i optymalizacja wydajności. Szczegóły: [`docs/PROGRESS.md`](docs/PROGRESS.md) i [`docs/PLAN.md`](docs/PLAN.md).

## Licencja

MojeKPiR jest udostępniany na licencji [PolyForm Small Business 1.0.0](LICENSE): **bezpłatnie dla osób prywatnych oraz firm zatrudniających mniej niż 100 osób i osiągających przychód poniżej 1 mln USD rocznie** (próg waloryzowany inflacją, szczegóły w tekście licencji); większe firmy potrzebują osobnej licencji komercyjnej od właściciela. To oprogramowanie **source-available, a nie open source w rozumieniu OSI**. Uzasadnienie i konsekwencje (wkład zewnętrzny, zależności): [ADR-048](docs/adr/048-licencja-projektu.md) (status: zaproponowany). Zasady współpracy: [`CONTRIBUTING.md`](CONTRIBUTING.md), [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md).

## Technologie

- **Backend:** .NET 10, ASP.NET Core (Minimal API), Clean Architecture (Domain / Application / Infrastructure / Api), DDD, CQRS, multi-tenant (TenantId + filtry EF + PostgreSQL RLS).
- **Baza:** PostgreSQL (EF Core + Npgsql).
- **Frontend:** Angular 22 + TypeScript w katalogu `web/`, klient API generowany z OpenAPI.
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

Demo bez własnych danych: `docker compose run --rm -e Security__RequireMfaForPrivilegedRoles=false api seed-demo` (fikcyjna firma, kontrahenci, faktury, koszty, zapłaty, załączniki; szczegóły w [QUICKSTART](docs/QUICKSTART.md#tryb-demo-dane-fikcyjne)).

Zatrzymanie: `docker compose down` (z usunięciem danych: `docker compose down -v`).
Budowa i testy bez kontenerów: `dotnet build -v q --nologo`, `dotnet test --nologo`. Testy integracyjne potrzebują PostgreSQL (zmienna `MOJEKPIR_TEST_PG`, opis w [QUICKSTART](docs/QUICKSTART.md#budowa-i-testy-bez-kontenerów)).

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
