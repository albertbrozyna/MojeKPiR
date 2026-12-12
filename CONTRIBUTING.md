# Współtworzenie MojeKPiR

Dziękujemy za zainteresowanie. Projekt jest udostępniany na licencji [PolyForm Small Business 1.0.0](LICENSE) (source-available — [ADR-048](docs/adr/048-licencja-projektu.md)). Uczestnictwo reguluje [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md). Podatności zgłaszaj prywatnie ([`SECURITY.md`](SECURITY.md)).

## Zanim zaczniesz

1. Przeczytaj [`CLAUDE.md`](CLAUDE.md) (twarde reguły architektury), [`docs/SPEC.md`](docs/SPEC.md) i odpowiedni etap w [`docs/PLAN.md`](docs/PLAN.md). Stan prac: [`docs/PROGRESS.md`](docs/PROGRESS.md).
2. Dla większej zmiany otwórz najpierw issue (opis, motywacja). Decyzje architektoniczne zapisujemy jako ADR w `docs/adr/`.
3. **Przepisy podatkowe nie są zgadywane:** reguły to dane z datą obowiązywania, źródłem i datą weryfikacji (`docs/ZRODLA.md`); niejasności trafiają do `docs/BACKLOG.md`.

## Środowisko

- .NET SDK z `global.json`; PostgreSQL (lokalnie `docker compose up -d`, testy używają zmiennej `MOJEKPIR_TEST_PG`, np. `Host=localhost;Username=postgres;Password=postgres`, albo Testcontainers w CI).
- Frontend `web/`: Node 22.

## Komendy

```bash
dotnet tool restore
dotnet build -c Release -v q --nologo        # DoD: 0 ostrzeżeń
dotnet test --nologo                          # całość; jedna klasa: --filter "FullyQualifiedName~NazwaKlasy"
dotnet test tests/MojeKpir.Architecture.Tests --nologo

cd web && npm ci && npm run lint && npm test && npm run build
```

Nowy endpoint/handler: `scripts/new-slice.sh slice <Akcja> --Module M --Permission zasob.akcja --Route "trasa/{id:guid}"` (opis w `docs/ARCHITECTURE.md`). Skrypt migracji (`dotnet ef migrations script --idempotent -o db/scripts/NNNN_Nazwa.sql`) dołączaj do zmian schematu. Snapshoty (OpenAPI, `docs/PERMISSIONS.md`) odświeżasz `UPDATE_SNAPSHOTS=1 dotnet test`.

## Konwencje

- Warstwy: Domain ← Application ← Infrastructure/Api; testy architektury muszą przechodzić.
- Pieniądze: `decimal` + waluta (nigdy `double`/`float`); czas przez `TimeProvider`; daty jako `DateOnly`.
- Księgowość append-only (storno zamiast edycji); zamknięte okresy niemodyfikowalne.
- Każdy endpoint: testy authz (brak tokena / zła rola / obcy tenant), walidacji i happy path; scenariusz izolacji tenantów dla tras z identyfikatorem.
- Nowe typy (endpoint, handler, raport, typ dokumentu, typ akcji, typ pola) to **nowe pliki**, bez edycji istniejących (OCP).
- Sekretów nigdy w repozytorium ani w logach; dane wrażliwe szyfrowane (ADR-018).
- Nowa zależność (NuGet, npm, Action, obraz) wymaga wiersza w ADR-006 i licencji **permisywnej** (MIT, Apache-2.0, BSD, …) — GPL/AGPL są wykluczone, bo kolidują z licencją projektu.
- Zero `TODO|FIXME|HACK` w `src/` (odłożone rzeczy trafiają do `docs/BACKLOG.md`).

## Git

- [Conventional Commits](https://www.conventionalcommits.org/), małe commity per logiczna zmiana, branch `etap-NN-nazwa` lub `feat/…`, `fix/…`.
- **Sygnuj commity (DCO):** `git commit -s` dodaje linię `Signed-off-by: Imię Nazwisko <e-mail>` i oznacza zgodę na [Developer Certificate of Origin 1.1](https://developercertificate.org) (oświadczasz, że masz prawo wnieść kod na warunkach licencji projektu).
- Pull requesty z kodem od osób trzecich mogą zostać przyjęte dopiero po podpisaniu **CLA** (zgoda na relicencjonowanie — projekt jest licencjonowany dwutorowo: PolyForm dla małych firm, licencja komercyjna dla dużych; szczegóły w ADR-048). Procedura CLA zostanie ogłoszona przed pierwszym przyjęciem takiego PR.
- PR wypełnia checklistę z `.github/pull_request_template.md`; CI musi być zielone.

## Zgłaszanie błędów i pomysłów

Użyj szablonów issue. Nie dołączaj prawdziwych danych osobowych, NIP-ów klientów ani danych podatkowych — używaj danych syntetycznych.
