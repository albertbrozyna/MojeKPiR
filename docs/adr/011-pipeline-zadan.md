# ADR-011: Pipeline żądań (CQRS)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-26
- **Etap:** 01b

## Kontekst

Własny dispatcher (ADR-003) wywołuje handlery zawsze przez behaviors.

## Decyzja

- `IDispatcher.Send` jedyną drogą do handlera; dokładnie jeden handler na żądanie (sprawdzane przy starcie i w wywołaniu).
- Kolejność behaviors przez `[PipelineOrder]` (mniejsza = bardziej zewnętrzny): Logging 100, Validation 300, domyślnie 500, UnitOfWork 600 (tylko `IBaseCommand`).
- Logowanie: nazwa typu, czas, kod błędu; nigdy treść żądania.
- Walidacja FluentValidation; błędy jako `Error.Validation` z `Details` (pole → komunikaty).
- Transakcja: commit po sukcesie, rollback po porażce lub wyjątku; zapytania bez transakcji.
- Wrapper per typ żądania cache'owany (refleksja tylko przy pierwszym użyciu).

## Konsekwencje

Autoryzacja (02b) i inne behaviors dochodzą jako nowe klasy z własnym `PipelineOrder`.
