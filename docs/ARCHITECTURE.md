# Architektura

Decyzje: `docs/adr/`. Wymagania: `docs/SPEC.md` §3–§6, §9. Stan: projekt docelowy z etapu 00a (kod jeszcze nie istnieje).

## 1. C4 — poziom 1: kontekst systemu

```mermaid
flowchart TB
    przed["Przedsiębiorca<br/>[osoba]<br/>prowadzi własną księgowość"]
    ksieg["Księgowa<br/>[osoba]<br/>obsługuje firmy klientów (opcjonalnie)"]
    integ["System zewnętrzny klienta<br/>[system]<br/>integracja przez API (klucz API)"]

    mkp["MojeKPiR<br/>[system]<br/>faktury, KSeF, KPiR, VAT/JPK, PIT, ZUS, ŚT, rozrachunki"]

    ksef["KSeF (MF)<br/>[system zewnętrzny]<br/>e-faktury, UPO"]
    wl["Biała Lista VAT (KAS)<br/>[system zewnętrzny]"]
    vies["VIES (KE)<br/>[system zewnętrzny]"]
    nbp["API NBP<br/>[system zewnętrzny]<br/>kursy walut"]
    smtp["Serwer SMTP<br/>[system zewnętrzny]"]
    storage["Storage plików<br/>[system zewnętrzny]<br/>FS / S3 / MinIO / Blob"]

    przed -->|"HTTPS (przeglądarka)"| mkp
    ksieg -->|"HTTPS (przeglądarka)"| mkp
    integ -->|"HTTPS, JSON"| mkp
    mkp -->|"wysyłka/pobieranie faktur"| ksef
    mkp -->|"weryfikacja rachunków"| wl
    mkp -->|"weryfikacja VAT UE"| vies
    mkp -->|"kursy"| nbp
    mkp -->|"e-mail"| smtp
    mkp -->|"załączniki (szyfrowane)"| storage
```

## 2. C4 — poziom 2: kontenery (instalacja `docker compose`)

```mermaid
flowchart TB
    user["Użytkownik<br/>[przeglądarka]"]

    subgraph mkp["MojeKPiR"]
        spa["SPA (Angular + TypeScript)<br/>[web/, serwowana przez API]"]
        api["API<br/>[ASP.NET Core, .NET 10]<br/>Minimal API, BFF, joby (Quartz, outbox)"]
        migr["Migrator<br/>[EF Core migration bundle]<br/>uruchamiany przed API"]
        db[("PostgreSQL<br/>[baza danych]<br/>RLS per tenant")]
        minio[("MinIO<br/>[storage S3]")]
        mailpit["Mailpit<br/>[SMTP dev]"]
        ollama["Ollama<br/>[LLM, opcjonalnie]"]
    end

    ext["KSeF / Biała Lista / VIES / NBP<br/>[systemy zewnętrzne]"]

    user -->|"HTTPS"| spa
    spa -->|"HTTPS, cookie sesji, ten sam origin"| api
    api -->|"SQL (rola bez BYPASSRLS)"| db
    migr -->|"DDL (rola właściciela)"| db
    api -->|"S3 API"| minio
    api -->|"SMTP"| mailpit
    api -.->|"HTTP (opcjonalnie)"| ollama
    api -->|"HTTPS"| ext
```

W chmurze (etap 15) te same kontenery: Azure Container Apps (API, migrator jako job), PostgreSQL Flexible Server, Blob Storage, Key Vault (KEK), dostawca e-mail — wybierane konfiguracją, bez zmian w kodzie (SPEC §6).

## 3. Warstwy i reguły zależności

```mermaid
flowchart LR
    Api["MojeKpir.Api<br/>endpointy, auth, middleware,<br/>composition root"]
    Infra["MojeKpir.Infrastructure<br/>EF Core, adaptery portów,<br/>KSeF, storage, e-mail, joby"]
    App["MojeKpir.Application<br/>komendy/zapytania (CQRS),<br/>porty, behaviors"]
    Dom["MojeKpir.Domain<br/>agregaty, VO, zdarzenia<br/>(tylko BCL)"]
    Api --> App
    Api --> Infra
    Infra --> App
    App --> Dom
    Infra --> Dom
```

- `Domain` → nic poza BCL. `Application` → `Domain`. `Infrastructure` → `Application` + `Domain`. `Api` → `Application` i `Infrastructure` (tylko composition root).
- Brak typów EF Core, ASP.NET, JSON w `Domain`/`Application`.
- Egzekwowanie: `MojeKpir.Architecture.Tests` (NetArchTest + testy refleksyjne) i BannedApiAnalyzers — build pada przy naruszeniu (ADR-005).
- Frontend `web/` zależy wyłącznie od kontraktu HTTP (OpenAPI) — backend-driven UI (ADR-044).

## 4. Moduły (ADR-002)

Foldery per moduł w każdej warstwie; komunikacja przez zdarzenia (outbox, ADR-008) lub kontrakty `I{Modul}Queries`.

| Moduł | Odpowiedzialność | Etapy |
|---|---|---|
| Tozsamosc | konta, logowanie, sesje, MFA, klucze API | 02a–02f |
| Tenancy / Uprawnienia | firmy, członkostwa, role, uprawnienia | 02b |
| Audyt | audit log z łańcuchem hashy | 02c |
| Reguly | reguły podatkowe jako dane z datą obowiązywania | 03a |
| Firma | profil, ustawienia podatkowe w czasie | 03b |
| Kontrahenci | kontrahenci, Biała Lista, VIES | 04a–04b |
| Dokumenty / Faktury | faktury, korekty, dowody, numeracja, załączniki, PDF | 05a–05d |
| Ksef | integracja z KSeF | 06a–06c |
| Kpir | księga, bufor, okresy, spis z natury, JPK_PKPIR | 07a–07c |
| Vat | ewidencje, rozliczenia, JPK_V7, VAT-UE | 08a–08b |
| Zus / Pit | składki, zaliczki, symulator form | 09a–09c |
| SrodkiTrwale / Pojazdy | ŚT, WNiP, pojazdy, JPK_ST | 10a–10c |
| Rozrachunki / Platnosci | rozrachunki, wyciągi, paczki przelewów | 11a–11c |
| Raporty / Kalendarz | raporty, terminy, powiadomienia | 12a–12b |
| Ryczalt | ewidencja przychodów, JPK_EWP | 16a–16b |

Zależności między modułami: deklarowane w `ModuleDependencyRules` (od 00b/01b), egzekwowane testem.

## 5. Mechanizmy rozszerzalności (SPEC §9)

`IEndpoint` (auto-rejestracja), skanowanie handlerów/walidatorów (Scrutor, ADR-003), `IActionProvider<T>` / `IFieldMetadataProvider` (backend-driven UI), pipeline behaviors z `[PipelineOrder]` (ADR-011), `IModule` (ADR-002), Strategy + Registry, feature flags, wersjonowanie API i kontraktów zdarzeń (ADR-008), test rozszerzalności w osobnym assembly.
