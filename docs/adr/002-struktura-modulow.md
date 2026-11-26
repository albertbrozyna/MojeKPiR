# ADR-002: Struktura modułów (modularny monolit)

- **Status:** Zaakceptowany (2026-11-26)
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu

## Kontekst

SPEC §3 wymaga czterech warstw Clean Architecture z grupowaniem kodu per moduł biznesowy oraz komunikacji modułów przez zdarzenia i publiczne interfejsy; SPEC §9.5 wymaga modułów jako wtyczek rejestrowanych konfiguracją. Instalacja domowa (`docker compose`) musi pozostać prosta.

## Decyzja

1. **Cztery projekty** `src/MojeKpir.{Domain,Application,Infrastructure,Api}`; wewnątrz **foldery per moduł** (`Kontrahenci/`, `Dokumenty/`, `Kpir/`, `Vat/`, `Ksef/`…) oraz `SharedKernel/` (Domain) i `Abstractions/` (Application).
2. Moduł nie sięga do encji innego modułu. Komunikacja: zdarzenia (outbox, ADR-008) lub kontrakty zapytań `I{Modul}Queries` w `Application/{Modul}/Contracts/`. Dozwolone zależności między modułami deklarowane w `ModuleDependencyRules` i egzekwowane testem architektury.
3. **`IModule` per warstwa** (rejestracja usług, uprawnień, jobów, konfiguracji EF, endpointów), wykrywany skanowaniem assembly z listy `Modules:Assemblies` w konfiguracji.
4. **Moduły opcjonalne** (np. AI, ewentualnie ryczałt) jako osobne projekty `MojeKpir.Modules.{X}.{Warstwa}` z tymi samymi regułami zależności.
5. **Jeden `AppDbContext`** składany z `IEntityTypeConfiguration` modułów (jedna transakcja, prosty outbox), **jedna schema `public`**, prefiks tabel per moduł (`kpir_wpisy`, `faktury_pozycje`).
6. Slice pionowy: `{Akcja}{Zasob}Command/Query` + handler + walidator + testy w `Application/{Modul}/{Funkcja}/`, endpoint (`IEndpoint`) w `Api/{Modul}/`.
7. Frontend (Angular + TypeScript) żyje w `web/` w tym samym repozytorium i komunikuje się wyłącznie przez API; jego stos opisze ADR-041 (etap F0).

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Projekt per moduł od początku | Ok. 4×N projektów, wolny build, nadmiar ceremonii na starcie; ścieżka migracji pozostaje otwarta (pkt 4). |
| DbContext per moduł | Transakcje między kontekstami lub osobne outboxy; komplikuje RLS i Unit of Work. |
| Schema per moduł | Komplikuje uprawnienia ról bazy i RLS; prefiks tabel daje tę samą czytelność. |

## Konsekwencje

- **Pozytywne:** prosty build i wdrożenie, jedna transakcja, gotowość do wydzielenia modułu (granice egzekwowane testami).
- **Negatywne:** granice modułów pilnowane testem, nie kompilatorem; jeden DbContext rośnie z liczbą modułów.
- **Egzekwowanie:** `Architecture.Tests` (zależności warstw i modułów), test rozszerzalności SPEC §9.9 (moduł w osobnym assembly).

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| SPEC §3, §9 | `docs/SPEC.md` | 2026-11-26 | — |
| PLAN §3.1, §8.1 | `docs/PLAN.md` | 2026-11-26 | — |
