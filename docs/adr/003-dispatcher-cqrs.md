# ADR-003: Mediator / dispatcher CQRS

- **Status:** Zaakceptowany (2026-11-26). Właściciel potwierdził wykluczenie MediatR.
- **Data:** 2026-11-26
- **Etap:** 00a
- **Decydujący:** właściciel projektu

## Kontekst

SPEC §10 wymaga CQRS z pipeline behaviors (SPEC §9.4) i ostrzega przed zmianą licencji MediatR. Moduły są ładowane z konfiguracji (ADR-002), a test rozszerzalności (SPEC §9.9) dodaje handlery w osobnym assembly, nieznanym w czasie kompilacji hosta.

## Decyzja

**Własny lekki dispatcher** w `MojeKpir.Application/Abstractions/Messaging` (szacunkowo ok. 200 linii):
- `ICommand`, `ICommand<TResult>`, `IQuery<TResult>`, `IRequestHandler<TRequest, TResult>`, `IPipelineBehavior<TRequest, TResult>`, `IDispatcher`;
- handlery i behaviors rejestrowane skanowaniem assembly przez **Scrutor** (MIT — ADR-006);
- kolejność behaviors przez atrybut `[PipelineOrder(n)]` (szczegóły: ADR-011, etap 01b);
- cache skompilowanych delegatów per typ żądania (bez refleksji na gorącej ścieżce);
- handlery zwracają `Result`/`Result<T>` (ADR-004).

## Alternatywy

| Alternatywa | Licencja (zweryfikowana 2026-11-26) | Powód odrzucenia |
|---|---|---|
| MediatR ≥ 13.0.0 | RPL-1.5 albo licencja komercyjna Lucky Penny Software (ADR-006) | Ryzyko licencyjne/kosztowe; wersje ≤ 12.x (Apache-2.0) bez wsparcia i poprawek bezpieczeństwa. |
| Mediator (martinothamar) 3.x | MIT | Source generator wymaga znajomości assembly w czasie kompilacji — kłóci się z modułami ładowanymi z konfiguracji i testem §9.9. Rezerwowo. |
| Wolverine | niezweryfikowana (odrzucony z powodów architektonicznych) | Ciężki, narzuca własny model hostingu, outboxu i konwencji. |

## Konsekwencje

- **Pozytywne:** zero ryzyka licencyjnego, pełna kontrola kolejności behaviors, działa z modułami-wtyczkami.
- **Negatywne:** własny kod do utrzymania i przetestowania (testy dispatchera i kolejności behaviors w 01b).
- **Egzekwowanie:** `BannedApiAnalyzers` / test architektury zabraniający referencji do `MediatR` i `Mediator.*`.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| MediatR LICENSE.md | https://github.com/LuckyPennySoftware/MediatR/blob/main/LICENSE.md | 2026-11-26 | RPL-1.5 / komercyjna |
| NuGet MediatR (nuspec 12.5.0, 13.0.0, 15.0.0) | https://www.nuget.org/packages/MediatR | 2026-11-26 | 12.5.0: Apache-2.0; od 13.0.0: plik licencji Lucky Penny |
| Mediator LICENSE | https://github.com/martinothamar/Mediator/blob/main/LICENSE | 2026-11-26 | MIT |
| Scrutor (NuGet 7.0.0) | https://www.nuget.org/packages/Scrutor | 2026-11-26 | MIT |
