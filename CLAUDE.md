# MojeKPiR — zasady pracy

Projekt: backend .NET 10, Clean Architecture (Domain/Application/Infrastructure/Api), DDD,
CQRS, multi-tenant (TenantId + EF filters + PostgreSQL RLS), PostgreSQL. Pełna specyfikacja: docs/SPEC.md.
Plan etapów: docs/PLAN.md. Status: docs/PROGRESS.md. Decyzje: docs/adr/.
Na start każdej sesji: przeczytaj docs/NEXT-STEPS.md (przekazanie pracy, następny krok).

## Twarde reguły
- Zależności warstw: Domain<-Application<-Infrastructure/Api. Testy architektury muszą przechodzić.
- Money = decimal + waluta; zero double/float. Czas przez TimeProvider; daty jako DateOnly.
- Księgowość append-only: korekty storno, zamknięte okresy niemodyfikowalne.
- Reguły podatkowe to dane z datą obowiązywania, nie kod. Źródło + data weryfikacji w ADR/komentarzu.
- Każdy endpoint: testy authz (brak tokena / zła rola / obcy tenant) + walidacji + happy path.
- Nowy endpoint/handler/raport/typ dokumentu = nowe pliki, bez edycji istniejących (OCP).
- Sekretów nigdy w repo ani w logach. Dane wrażliwe szyfrowane (envelope encryption).
- Nie zgaduj przepisów: weryfikuj w źródłach, niejasności do docs/BACKLOG.md.

## Git
- Conventional Commits, małe commity per logiczna zmiana, branch per etap (etap-NN-nazwa).
- NIE dodawaj Co-Authored-By ani stopek/wzmianek o Claude w commitach i opisach PR.
  Autorem jest wyłącznie użytkownik skonfigurowany w git config.
- Porządek w repo: po zmergowaniu PR-a usuń branch etapu (zdalny i lokalny) — nie zostawiaj
  martwych branchy. Branchy Dependabota (`dependabot/...`) zostają, dopóki ich PR jest otwarty.

## Oszczędność tokenów
- Najpierw Grep/Glob, potem Read z offset/limit. Nie czytaj całych dużych plików i nie czytaj ponownie tego, co już znasz.
- Ograniczaj wyjście komend: `dotnet build -v q --nologo`, `dotnet test --nologo --filter ... | tail -n 40`, bez zrzucania pełnych logów.
- Do przeszukiwania wielu plików używaj subagenta Explore, w głównym kontekście zostaw tylko wnioski.
- Używaj Edit zamiast Write dla istniejących plików. Powtarzalny boilerplate generuj skryptem/szablonem (dotnet new, mały generator), nie ręcznie.
- Nie powtarzaj planu ani podsumowań w kółko. Odpowiedzi krótkie: co zrobione, co dalej, ewentualne decyzje do mnie.
- Stan pracy zapisuj w docs/PROGRESS.md, nie polegaj na historii rozmowy. Jeden etap = jedna sesja — chyba że właściciel jawnie napisze, że mam działać „do spodu” (patrz niżej).
- **Tryb „do spodu”:** gdy właściciel wprost pisze, że mam działać do końca/bez zatrzymywania się, kontynuuję kolejne etapy z docs/PLAN.md bez pytania o zgodę po każdym: koduję, testuję, commituję, otwieram PR i merguję (CI zielone), aktualizuję docs/PROGRESS.md i NEXT-STEPS.md, po czym biorę następny etap. Zatrzymuję się tylko przy twardej blokadzie (brak źródeł przepisów, brak dostępu, pytania z BACKLOG wymagające decyzji właściciela) i wtedy biorę następny etap bez blokady.

## Komendy
- Narzędzia: dotnet tool restore
- Build: dotnet build -v q --nologo (DoD: dotnet build -c Release -v q --nologo, 0 ostrzeżeń)
- Testy: dotnet test --nologo
- Testy jednej klasy: dotnet test --nologo --filter "FullyQualifiedName~NazwaKlasy"
- Testy architektury: dotnet test tests/MojeKpir.Architecture.Tests --nologo
- Skrypt migracji (od 01c): dotnet ef migrations script --idempotent -o db/scripts/NNNN_Nazwa.sql
- Lokalnie: docker compose up -d / docker compose down -v
- Szablon slice'a/modułu: `scripts/new-slice.sh slice <Akcja> --Module M --Permission zasob.akcja --Route "trasa/{id:guid}"` (lub `module`); opis w docs/ARCHITECTURE.md
- Frontend `web/` (Node 22, `cd web`): `npm ci`, `npm run lint`, `npm test` (`test:cov` z pokryciem), `npm run build`, `npm run api:generate` (klient z `docs/api/openapi-v1.json`), `npx playwright test` (e2e + axe; `E2E_BASE_URL` dla stacku z compose)
