# ADR-059: Kursy walut NBP (port, adapter, cache) i katalog towarów i usług

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 30 (branch `etap-30-nbp-katalog`)

## Kontekst

Etap 05b/11a potrzebuje kursów NBP, a faktury i dokumenty — wspólnej bazy towarów i usług. Reguły podatkowe (który dzień kursu stosować w VAT/PIT: V-12, V-30) nie są zweryfikowane, więc część kursowa dostarcza wyłącznie surowy fakt „ostatni opublikowany kurs przed dniem”.

## Decyzja — kursy walut

- Port `IExchangeRateProvider` (Application) z czystą funkcją domenową `SeriaKursow.OstatniPrzedDniem` (ścisłe „przed dniem”, bez interpretacji prawnej). Źródło za `IExchangeRateSource`, magazyn za `IExchangeRateStore`.
- Adapter `NbpExchangeRateSource` nad publicznym NBP Web API (`api.nbp.pl`, bez klucza; tabele A i B). `BaseUrl` wyłącznie z konfiguracji (`KursyWalut:BaseUrl`) — brak SSRF z danych użytkownika. Testy bez sieci (fałszywy `HttpMessageHandler`).
- Odporność bez nowych zależności: timeout na próbę, ponowienia z wykładniczym opóźnieniem (5xx/408/429/sieć), wyłącznik (circuit breaker). Niedostępność źródła = `422 kursy.zrodlo_niedostepne` (w `ErrorType` nie ma 503 — BACKLOG O-30-3).
- Cache: tabele `kursy_walut` i `kursy_walut_pokrycie` — **dane referencyjne globalne, bez `tenant_id` i bez RLS** (jak `reguly_wartosci`: kursy NBP są publiczne i identyczne dla wszystkich; RLS nie chroni niczego). Rola aplikacji ma tylko SELECT/INSERT (brak UPDATE/DELETE), zapis `ON CONFLICT DO NOTHING`, CHECK-i na wartościach. Tabela pokrycia zapobiega błędnemu „ostatni kurs” z częściowo zapełnionego cache; okno kończące się dziś lub w przyszłości nie jest uznawane za pokryte.
- Job Quartz `kursy-walut-prefetch` (cron w konfiguracji) dociąga waluty z `PrefetchWalutyA/B`.
- Endpoint `GET /api/v1/kursy-walut` (`kursy-walut.odczyt`, `[AllowApiKey]`); odpowiedź niesie `uwaga` o V-12/V-30.

## Decyzja — Katalog

- Moduł `Katalog`, agregat `PozycjaKatalogu` (tenant, kod/SKU znormalizowany do wielkich liter, unikalny w tenancie także dla zarchiwizowanych; rodzaj towar/usługa; jednostka z rozszerzalnego rejestru `IJednostkaMiaryZrodlo`; cena netto `decimal` + waluta; opcjonalny klucz stawki VAT; PKWiU/CN opcjonalnie; archiwizacja bez usuwania).
- Stawka VAT to **klucz walidowany względem reguły `vat.stawki`** na dzień bieżący — bez wpisanych w kod stawek. Reguła niezweryfikowana (V-07) w produkcji daje 422 `regula.niezweryfikowana`; niezmieniona wartość nie jest rewalidowana przy edycji. Seed demo nie ustawia stawki.
- PKWiU/CN: tylko kształt (regex); istnienie w klasyfikacji niesprawdzane (BACKLOG O-30-2).
- Adopcje: pola własne (`pozycja-katalogu`, wzór Kontrahent), załączniki (pdf/jpeg/png/tekst), akcje z rejestru, nawigacja, metadane formularza/listy, raport `katalog.lista`, kontrybutor backupu (tabela `pozycje_katalogu`), kontrybutor demo, narzędzia MCP, SPA (`/katalog`).
- `[AllowApiKey]` dla odczytów i zapisów katalogu — spójnie z Kontrahentami (ADR-058); wymaga potwierdzenia właściciela (BACKLOG O-30-4).

## Konsekwencje

Nowe tabele `pozycje_katalogu` (RLS), `kursy_walut`, `kursy_walut_pokrycie` (globalne); migracja `KatalogIKursyWalut`. Wybór dnia kursu dla VAT/PIT, różnic kursowych i przeliczeń dokumentów pozostaje zablokowany do weryfikacji V-12/V-30.
