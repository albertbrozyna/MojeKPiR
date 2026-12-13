# MojeKPiR — zasady pracy

Projekt: backend .NET 10, Clean Architecture (Domain/Application/Infrastructure/Api), DDD,
CQRS, multi-tenant (TenantId + EF filters + PostgreSQL RLS), PostgreSQL. Pełna specyfikacja: docs/SPEC.md.
Plan etapów: docs/PLAN.md. Status: docs/PROGRESS.md. Decyzje: docs/adr/.
Na start każdej sesji: przeczytaj docs/NEXT-STEPS.md (przekazanie pracy, następny krok).

## Zasada nadrzędna: maksymalna modyfikowalność (właściciel, 2026-12-13)
Program ma mieć jak najszersze możliwości modyfikacji i dostosowania przez użytkownika i integratora — **każda kategoria jest rozszerzalna**, a nowa funkcja domyślnie projektowana tak, by jej elementy były danymi/rejestrem, nie sztywnym kodem:
- **Typy dokumentów** definiowalne (rejestr + definicje w danych: pola, numeracja, szablony, zachowania), nie tylko wbudowane.
- **Raporty** definiowalne przez użytkownika (kolumny, filtry, grupowania, sumy, wydruk; elementy takie jak kody kreskowe/QR) obok raportów wbudowanych i z pluginów.
- **Interfejs:** użytkownik układa formularze i widoki po swojemu — przenosi pola (lewo/prawo/góra/dół/środek, kolejność, szerokość, sekcje/zakładki), ukrywa je, zmienia etykiety, zapisuje układy (osobiste i firmowe, wersjonowane, z przywracaniem domyślnego). Układ to dane (metadane UI, ADR-044) egzekwowane po stronie serwera, a edytor układu działa na każdym formularzu i liście generowanym z metadanych; nowy ekran bez edytora układu nie jest „done”.
- Pola własne, akcje/przyciski, szablony wydruków i e-mail, słowniki, numeracja, uprawnienia/role, powiadomienia, importy/eksporty, formaty i parsery — wszystko konfigurowalne danymi lub pluginem. Przy projektowaniu etapu pytaj: „co tu użytkownik zechce zmienić?” i wystaw to.
- Konfiguracja nigdy nie omija authz, RLS ani audytu (ustawienia i układy są wersjonowane i audytowane).

## Scenariusz biura rachunkowego (właściciel, 2026-12-13)
Projekt ma obsługiwać nie tylko jedną firmę, ale też **małe biuro rachunkowe (1–3 osoby)** prowadzące wiele jednoosobowych działalności klientów: biuro (organizacja nad firmami) z użytkownikami-operatorami, **grupami użytkowników** i rolami; operator może dodawać użytkowników i grupy w ramach swoich uprawnień; dostęp do firm-klientów nadawany grupom/osobom (macierz biuro→klient→rola), za zgodą właściciela firmy klienta i odwoływalny; **klient firmy** (osoba zewnętrzna) ma ograniczony wgląd (np. tylko odczyt faktur, dokumentów, raportów, ewentualnie wystawianie szkiców) przez zaproszenie; widok zbiorczy biura (terminy, zadania, statusy klientów) i przełączanie między klientami; każde działanie „w imieniu klienta” audytowane z rozróżnieniem biuro/operator; pełna izolacja danych między klientami biura i między biurami (RLS, testy izolacji). Nowe moduły muszą działać w tym modelu (uprawnienia per zasób, kontekst firmy, brak założenia „jeden użytkownik = jedna firma”).

## Wielojęzyczność (właściciel, 2026-12-13)
Od początku zakładamy **wiele języków interfejsu i treści** (domyślnie polski, dalej np. angielski, możliwość dodawania kolejnych bez zmian w kodzie rdzenia): zero twardo wpisanych tekstów w UI i komunikatach — teksty idą przez katalogi tłumaczeń (frontend: i18n Angular/ICU, backend: kody błędów i komunikaty walidacji tłumaczone po stronie serwera wg `Accept-Language`/ustawienia użytkownika), formaty dat/liczb/walut wg ustawień regionalnych (kwoty nadal jako decimal string + waluta), pakiety językowe jako dane/pluginy (nowy język = nowy plik/pakiet), tłumaczenia etykiet pól własnych, akcji, typów dokumentów, szablonów e-mail/PDF i raportów (wartości wielojęzyczne w danych: słownik `język → tekst` z fallbackiem), język użytkownika i język firmy/dokumentu niezależnie (np. faktura po angielsku). Nowe etykiety, błędy i szablony od razu projektuj z kluczami tłumaczeń; ostatecznych treści prawnych nie tłumacz bez weryfikacji.

## Twarde reguły
- Zależności warstw: Domain<-Application<-Infrastructure/Api. Testy architektury muszą przechodzić.
- Money = decimal + waluta; zero double/float. Czas przez TimeProvider; daty jako DateOnly.
- Księgowość append-only: korekty storno, zamknięte okresy niemodyfikowalne.
- Reguły podatkowe to dane z datą obowiązywania, nie kod. Źródło + data weryfikacji w ADR/komentarzu.
- Każdy endpoint: testy authz (brak tokena / zła rola / obcy tenant) + walidacji + happy path.
- Nowy endpoint/handler/raport/typ dokumentu = nowe pliki, bez edycji istniejących (OCP).
- Sekretów nigdy w repo ani w logach. Dane wrażliwe szyfrowane (envelope encryption).
- Nie zgaduj przepisów: weryfikuj w źródłach, niejasności do docs/BACKLOG.md.

## Cel produktu i rozszerzalność (wymagania właściciela, 2026-12-11)
- **Cel:** rozwijać program, aż w pełni pokryje podstawową działalność jednoosobową (JDG): faktury, KSeF, KPiR/ryczałt, VAT/JPK, ZUS, PIT, środki trwałe, rozrachunki, raporty, kalendarz. Gotowość do publikacji jako **open source** dla innych użytkowników (licencja, README, CONTRIBUTING, SECURITY, demo, instalacja jednym poleceniem, brak danych/sekretów właściciela).
- **Pola własne (cechy):** każda encja wskazana jako rozszerzalna (kontrahent, dokument, towar/usługa, środek trwały, wpis…) musi dać się rozszerzyć o dowolne pola definiowane w danych (per tenant, bez migracji i bez zmiany kodu): typy min. tekst, liczba, bool, data, kwota+waluta, wybór (słownik), referencja do innej encji. Z walidacją, uprawnieniami, audytem, szyfrowaniem (opcja), wyszukiwaniem/filtrem, ujęciem w metadanych UI, eksporcie i API. Nowy typ pola = nowy plik (rejestr typów), nie edycja istniejących.
- **Akcje i przyciski:** akcje (przyciski, menu, akcje masowe, skróty) pochodzą z rejestru (`_actions`/metadane UI), konfigurowalne: widoczność wg uprawnień/stanu, kolejność, etykiety, grupy, ukrywanie; własne akcje definiowane w pluginach lub konfiguracją (np. wywołanie webhooka/komendy).
- **Pluginy (osobne DLL):** rozszerzenie bez rekompilacji rdzenia — osobna biblioteka z `IModule` ładowana z katalogu `plugins/` (izolowany `AssemblyLoadContext`, manifest z wersją kontraktu, jawna lista dozwolonych pluginów, podpis/hash opcjonalnie). Punkty rozszerzeń: komendy/zapytania/endpointy, uprawnienia, pola własne, akcje UI, typy dokumentów, raporty, parsery wyciągów, szablony e-mail/PDF, joby, zdarzenia (outbox), reguły walidacji. Stabilny, wersjonowany kontrakt `MojeKpir.Extensions.Abstractions` (osobny pakiet bez zależności od rdzenia). Plugin nie omija tenant-izolacji, RLS, authz ani audytu — egzekwowane testami. Przykładowy plugin + dokumentacja `docs/EXTENDING.md`.
- **Subagenci:** niezależne części pracy (np. backend vs frontend, osobne moduły, przegląd, testy) deleguj subagentom równolegle, w głównym kontekście zostaw wnioski. Pracuj bez zatrzymywania się aż do wyczerpania limitu (tryb „do spodu” włączony na stałe); kluczowe decyzje zadawaj właścicielowi na czacie (odpowie głosowo), resztę rozstrzygaj rozsądnymi domyślnymi i zapisuj w ADR/BACKLOG.

## Git
- Conventional Commits, małe commity per logiczna zmiana, branch per etap (etap-NN-nazwa).
- NIE dodawaj Co-Authored-By ani stopek/wzmianek o Claude w commitach i opisach PR.
  Autorem jest wyłącznie użytkownik skonfigurowany w git config.
- **Integracja do `main` (zgoda właściciela 2026-12-12):** zakończone etapy merguję do `main` (fast-forward/merge po zielonych testach), a branche etapów oraz robocze worktree subagentów usuwam od razu po merge (lokalnie i zdalnie: `git worktree remove`, `git branch -d`, `git push origin --delete`). Subagenci pracują na `etap-NN-nazwa` w osobnych worktree i nie pushują; merge i sprzątanie robi sesja główna. Na koniec sesji `git branch -a` ma zawierać tylko `main`, branch bieżącej sesji i `dependabot/*`.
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
