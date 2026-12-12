## Opis

<!-- Co i dlaczego. Etap z docs/PLAN.md (np. 01a). -->

## Checklista DoD (PLAN §3.5)

- [ ] `dotnet build -c Release` bez ostrzeżeń; wszystkie testy zielone (w tym `Architecture.Tests` i `Security.Tests`)
- [ ] Każdy nowy endpoint ma testy authz (brak tokena / zła rola / obcy tenant), walidacji i happy path
- [ ] Każda zmiana stanu księgowego ma wpis w audycie i test (od 02c)
- [ ] Migracja: skrypt idempotentny w `db/scripts/`; `Down()` działa albo nieodwracalność opisana w `docs/OPERATIONS.md`
- [ ] Zaktualizowane: `docs/PROGRESS.md`, snapshot OpenAPI, ADR-y, `docs/THREAT-MODEL.md`, `docs/GLOSSARY.md`, `docs/PERMISSIONS.md`, `docs/ZRODLA.md` — jeśli dotyczy
- [ ] Zero `TODO|FIXME|HACK` w `src/`; rzeczy odłożone w `docs/BACKLOG.md`
- [ ] Brak martwego kodu i abstrakcji „na zapas”
- [ ] Nowe zależności (NuGet / Action / obraz) mają wiersz w ADR-006 (licencja, wersja, data weryfikacji)
- [ ] Brak sekretów w kodzie, konfiguracji i logach
- [ ] Commity sygnowane (DCO: `git commit -s`); wkład zewnętrzny po CLA (patrz `CONTRIBUTING.md`)
- [ ] Nowe zależności mają licencję permisywną (ADR-006, ADR-048)
