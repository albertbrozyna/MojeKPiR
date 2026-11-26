# Backlog

Rzeczy odłożone z uzasadnieniem, otwarte pytania o przepisy i do właściciela, dług techniczny. Każdy wpis: data, etap, w którym powstał, i etap, przed którym musi być rozstrzygnięty (jeśli dotyczy).

## Pytania do właściciela

Źródło: PLAN §10 oraz ustalenia etapu 00a.

| ID | Pytanie | Rekomendacja planu | Rozstrzygnąć przed | Status |
|---|---|---|---|---|
| Q-01 | Wysyłka JPK do MF (bramka e-Dokumenty) w zakresie v1 czy tylko generacja + archiwizacja + ręczne oznaczenie wysłania (V-28)? | poza v1 | 07c | Otwarte |
| Q-02 | **QuestPDF** — czy licencja Community (przychód < 1 mln USD, licencja v3.0 od 6.07.2026, ADR-006) jest akceptowalna dla modelu dystrybucji? Czy projekt będzie open source (OSI) i czy będzie dystrybuowany innym firmom? | zależy od modelu dystrybucji | 05d (ADR-028) | Otwarte |
| Q-03 | **PDFsharp/MigraDoc od 6.5.0 jest AGPL-3.0 / komercyjna** (zweryfikowane 2026-11-26). Alternatywa z planu (MIT) nie jest już aktualna. Opcje: QuestPDF (Q-02), zamrożony PDFsharp 6.2.4 (ostatnia MIT, bez przyszłych poprawek), inne rozwiązanie (np. HTML→PDF w osobnym kontenerze) — wymaga analizy w 05d. | do decyzji | 05d (ADR-028) | Otwarte (nowe, 00a) |
| Q-04 | „MT938” w SPEC 8.12 — czy chodziło o MT940? Które banki (CSV/Elixir-O) obsłużyć w pierwszej kolejności? | MT940 | 11b | Otwarte |
| Q-05 | Role własne tenanta w v1 czy tylko 4 role systemowe? | role własne w v1 | 02b | Otwarte |
| Q-06 | Zakres historyczny reguł podatkowych — od którego roku system ma liczyć? | bieżący i poprzedni rok | 03a | Otwarte |
| Q-07 | Zakres ulg PIT/ZUS w v1 i obsługa zbiegu tytułów ZUS | zbieg → BACKLOG | 09a | Otwarte |
| Q-08 | Różnice kursowe w rozrachunkach walutowych — v1 czy BACKLOG? | — | 11a | Otwarte |
| Q-09 | Usunięcie firmy — natychmiast po pobraniu backupu czy po okresie retencji? | — | 13b | Otwarte |
| Q-10 | KSeF — czy jest token/certyfikat do środowiska testowego MF do testów `External`? | — | 06b | Otwarte |
| Q-11 | Chmura — czy Azure (subskrypcja, budżet, region w UE) jest potwierdzonym celem Terraform? | Azure | 15a | Otwarte |
| Q-12 | Import z innych programów — z jakich programów (profile mapowań)? | — | 13c | Otwarte |
| Q-13 | Pojazdy prywatne w firmie (kilometrówka) w v1? | — | 10b | Otwarte |
| Q-14 | Frontend — czy Angular Material jest akceptowalny wizualnie (alternatywa PrimeNG); SPA serwowana przez API (jeden origin, rekomendacja) czy z osobnego kontenera? (Stos Angular + TypeScript w `web/` potwierdzony przez właściciela.) | Material, jeden origin | F0 (ADR-041) | Częściowo rozstrzygnięte |
| Q-15 | Zgoda na edycję `CLAUDE.md` — dopisanie komend szablonu slice'a (02e) i komend `web/` (F0). | — | 02e | Otwarte |
| Q-16 | Akceptacja ADR-001…ADR-009 (DoD etapu 00a). | — | 00b | Otwarte |

## Pytania o przepisy

| ID | Pytanie | Źródło do sprawdzenia | Etap | Status |
|---|---|---|---|---|
| — | Brak (etap 00a nie dotyczył przepisów podatkowych; rejestr V-xx w `docs/ZRODLA.md`). | — | — | — |

## Niezweryfikowane licencje i zależności (z etapu 00a)

| ID | Temat | Powód | Rozstrzygnąć przed |
|---|---|---|---|
| L-01 | Dokładne warunki edycji Community MediatR/AutoMapper (próg przychodu; źródła wtórne podają 5 mln USD) | Strona licencji Lucky Penny serwowana jako PDF, nieodczytana. Biblioteki i tak odrzucone (ADR-003, ADR-006). | — (informacyjnie) |
| L-02 | Licencje Wolverine, FluentResults, Ardalis.Result | Nieweryfikowane — odrzucone z powodów architektonicznych. Weryfikacja tylko, jeśli wrócą jako kandydaci. | — |
| L-03 | Zgodność najnowszych wersji pakietów (np. Npgsql/EFCore.NamingConventions 11.x, Microsoft.Extensions.* 11.x) z .NET 10 | Licencje zweryfikowane, ale wersje mogą celować w nowszy .NET; wybór wersji kompatybilnych z .NET 10 i ponowne potwierdzenie licencji wybranych wersji. | 00b — **częściowo rozstrzygnięte 2026-11-26:** pakiety z 00b sprawdzone (grupy zależności `net10.0` w nuspec). Na nuget.org jest już linia .NET 11 (`Microsoft.AspNetCore.*` 11.0.0 tylko `net11.0`; `Serilog.AspNetCore` 11.0.0 ciągnie `Microsoft.Extensions.*` 11.0.0). Wybrano: `Microsoft.AspNetCore.OpenApi`/`Mvc.Testing`/`dotnet-ef` 10.0.15 (= runtime 10.0.15), `Serilog.AspNetCore` 10.0.0; pozostałe najnowsze stabilne mają grupę `net10.0` lub netstandard bez zależności 11.x (OpenTelemetry 1.21.0 → `Microsoft.Extensions.*` 10.0.0; `TimeProvider.Testing` 11.0.1 bez zależności dla `net10.0`). Npgsql/EF/EFCore.NamingConventions — do sprawdzenia w 01c tą samą metodą. |
| L-04 | Licencje zależności npm frontendu (Angular, Angular Material, NSwag, Playwright, axe-core) | Poza zakresem 00a; V-29. | F0 |
| L-05 | Pozostałe pakiety z rodzin `Serilog.*` i `OpenTelemetry.*` (sinki, instrumentacje) | Zweryfikowano pakiety bazowe; każdy dodatkowy pakiet weryfikowany przy dodaniu (ADR-006 pkt 3). | 00b — **rozstrzygnięte 2026-11-26:** pakiety użyte w 00b (Serilog.Formatting.Compact, Serilog.Sinks.OpenTelemetry, OpenTelemetry.Instrumentation.*, OpenTelemetry.Exporter.OpenTelemetryProtocol) — Apache-2.0, wpisy w ADR-006. Kolejne pakiety tych rodzin — weryfikacja przy dodaniu. |

## Odłożone funkcje

| Funkcja | Uzasadnienie | Etap docelowy |
|---|---|---|
| Tryb SQLite single-user | Koszt migracji i brak RLS (ADR-009) | 26 (opcjonalny, ADR-040) |
| WebAuthn | Rekomendowany później (ADR-020) | po 02d |

## Dług techniczny

| Pozycja | Powód | Plan spłaty |
|---|---|---|
| — | — | — |
