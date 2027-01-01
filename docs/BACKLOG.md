# Backlog

Rzeczy odłożone z uzasadnieniem, otwarte pytania o przepisy i do właściciela, dług techniczny. Każdy wpis: data, etap, w którym powstał, i etap, przed którym musi być rozstrzygnięty (jeśli dotyczy).

## Pytania do właściciela

Źródło: PLAN §10 oraz ustalenia etapu 00a.

| ID | Pytanie | Rekomendacja planu | Rozstrzygnąć przed | Status |
|---|---|---|---|---|
| Q-01 | Wysyłka JPK do MF (bramka e-Dokumenty) w zakresie v1 czy tylko generacja + archiwizacja + ręczne oznaczenie wysłania (V-28)? | poza v1 | 07c | Rozstrzygnięte 2026-11-26: wysyłka JPK do MF w v1 (JPK_PKPIR, JPK_V7, JPK_ST, później JPK_EWP) przez port `IJpkGateway` (fake + bramka MF, UPO, statusy) — nowy etap 07d, weryfikacja V-28. |
| Q-02 | **QuestPDF** — czy licencja Community (przychód < 1 mln USD, licencja v3.0 od 6.07.2026, ADR-006) jest akceptowalna dla modelu dystrybucji? Czy projekt będzie open source (OSI) i czy będzie dystrybuowany innym firmom? | zależy od modelu dystrybucji | 05d (ADR-028) | Rozstrzygnięte 2026-11-26: QuestPDF Community akceptowane na razie, wyłącznie za portem `IPdfRenderer` (adapter w Infrastructure, test architektury: zero typów QuestPDF poza adapterem). |
| Q-03 | **PDFsharp/MigraDoc od 6.5.0 jest AGPL-3.0 / komercyjna** (zweryfikowane 2026-11-26). Alternatywa z planu (MIT) nie jest już aktualna. Opcje: QuestPDF (Q-02), zamrożony PDFsharp 6.2.4 (ostatnia MIT, bez przyszłych poprawek), inne rozwiązanie (np. HTML→PDF w osobnym kontenerze) — wymaga analizy w 05d. | do decyzji | 05d (ADR-028) | Rozstrzygnięte 2026-11-26: PDFsharp/MigraDoc odrzucony; biblioteką jest QuestPDF za portem (Q-02), podmiana = nowy adapter. |
| Q-04 | „MT938” w SPEC 8.12 — czy chodziło o MT940? Które banki (CSV/Elixir-O) obsłużyć w pierwszej kolejności? | MT940 | 11b | Przyjęta rekomendacja 2026-11-26 (brak odpowiedzi): MT940 + konfigurowalne profile CSV; lista banków ustalana w 11b po V-19. |
| Q-05 | Role własne tenanta w v1 czy tylko 4 role systemowe? | role własne w v1 | 02b | Rozstrzygnięte 2026-11-26: uprawnienie per zasób + akcja (np. `faktury.zatwierdz`), łączone w role; role własne tenanta w v1, role systemowe (Owner/Accountant/Viewer/Auditor) jako szablony/seed; katalog rejestrowany przez moduły (`IModule`). |
| Q-06 | Zakres historyczny reguł podatkowych — od którego roku system ma liczyć? | bieżący i poprzedni rok | 03a | Przyjęta rekomendacja 2026-11-26: bieżący i poprzedni rok podatkowy; kolejne lata dodawalne jako dane reguł. |
| Q-07 | Zakres ulg PIT/ZUS w v1 i obsługa zbiegu tytułów ZUS | zbieg → BACKLOG | 09a | Przyjęto rekomendację dla ZUS (ADR-081, O-09a-3); ulgi PIT otwarte do 09b |
| Q-08 | Różnice kursowe w rozrachunkach walutowych — v1 czy BACKLOG? | — | 11a | Rozstrzygnięte 2026-11-26: różnice kursowe w v1 (11a) z automatycznie pobieranymi kursami NBP (adapter i cache z 05b; dzień kursu wg przepisów — V-12/V-30). |
| Q-09 | Usunięcie firmy — natychmiast po pobraniu backupu czy po okresie retencji? | — | 13b | Zaimplementowane za konfiguracją (ADR-051): `Backup:Usuwanie:Tryb` = `PoOkresieRetencji` (domyślnie) lub `PoPotwierdzeniuKopii`; `RetencjaLat` puste (V-16) — do potwierdzenia przez właściciela |
| Q-10 | KSeF — czy jest token/certyfikat do środowiska testowego MF do testów `External`? | — | 06b | Rozstrzygnięte 2026-11-26: brak tokenu — w 06b adapter fake/offline `IKsefGateway`; prawdziwa integracja ze środowiskiem testowym warunkowo, po otrzymaniu tokenu. |
| Q-11 | Chmura — czy Azure (subskrypcja, budżet, region w UE) jest potwierdzonym celem Terraform? | Azure | 15a | Rozstrzygnięte 2026-11-26: priorytet — działanie lokalne (docker compose); Terraform dla Azure przygotowany w etapie 15 bez wdrażania. |
| Q-12 | Import z innych programów — z jakich programów (profile mapowań)? | — | 13c | Rozstrzygnięte 2026-11-26: import z innych programów odłożony (sekcja „Odłożone funkcje”); import stanu otwarcia zostaje w v1 (etap 07a). |
| Q-13 | Pojazdy prywatne w firmie (kilometrówka) w v1? | — | 10b | Rozstrzygnięte 2026-11-26: pojazdy prywatne używane w firmie (ewidencja przebiegu/kilometrówka) w v1, etap 10b (zasady do weryfikacji V-10). |
| Q-14 | Frontend — czy Angular Material jest akceptowalny wizualnie (alternatywa PrimeNG); SPA serwowana przez API (jeden origin, rekomendacja) czy z osobnego kontenera? (Stos Angular + TypeScript w `web/` potwierdzony przez właściciela.) | Material, jeden origin | F0 (ADR-041) | Rozstrzygnięte 2026-11-26: Angular + TypeScript w `web/`, Angular Material, SPA serwowana przez API (jeden origin). |
| Q-15 | Zgoda na edycję `CLAUDE.md` — dopisanie komend szablonu slice'a (02e) i komend `web/` (F0). | — | 02e | Rozstrzygnięte 2026-11-26: zgoda; ustalone komendy dopisane do sekcji „Komendy” w `CLAUDE.md`, komendy `web/` dopisze F0. |
| Q-16 | Akceptacja ADR-001…ADR-009 (DoD etapu 00a). | — | 00b | Rozstrzygnięte 2026-11-26: plan i ADR-001…ADR-009 zaakceptowane; MediatR wykluczony. |

## Pytania o przepisy

| ID | Pytanie | Źródło do sprawdzenia | Etap | Status |
|---|---|---|---|---|
| P-01 | Pojazd prywatny używany w działalności (Q-13): czy po zmianach od 2019 r. dla JDG obowiązuje nadal „kilometrówka” (stawka za km z rozporządzenia), czy wyłącznie limit procentowy wydatków (np. 20%/75%) z ewidencją przebiegu tylko dla pełnego VAT? Zakres funkcji w 10b zależy od odpowiedzi. | ustawa o PIT art. 23 ust. 1 pkt 46/46a, rozporządzenie w sprawie stawek za 1 km, ustawa o VAT art. 86a, objaśnienia MF (V-10) | 10b | Rozstrzygnięte 2026-12-23 (ADR-091): stawki za km nie ma; własny samochód poza majątkiem firmy — 20% wydatków (art. 23 ust. 1 pkt 46), samochód firmowy lub leasingowany — 75%, a 100% przy wyłącznym używaniu. |
| P-02 | Różnice kursowe (Q-08): dzień kursu i metoda ustalania (art. 24c/24d ustawy o PIT), kurs NBP z dnia poprzedzającego dzień przychodu/kosztu i dzień zapłaty, ujęcie w KPiR (kolumna). | ustawa o PIT art. 11a, 24c (V-12, V-30) | 11a | Otwarte |
| P-03 | Wysyłka JPK (Q-01): aktualne API bramki MF (e-Dokumenty/REST), sposób autoryzacji (podpis kwalifikowany/zaufany, dane autoryzujące), szyfrowanie, UPO, środowisko testowe; czy JPK_PKPIR/JPK_ST/JPK_EWP są przesyłane cyklicznie czy na żądanie. | MF „e-Dokumenty”, specyfikacja interfejsów bramki JPK (V-28, V-02, V-04) | 07d | Otwarte |
| P-04 | JPK_PKPIR(3): jak wypełniać obowiązkowe pola tekstowe K_3A, K_5A, K_5B (minLength 1), gdy objaśnienia wzoru KPiR każą zostawić kol. 4/6/7 puste (podany identyfikator, dowód wewnętrzny, raport fiskalny, zestawienie sprzedaży)? Propozycja: „Nie dotyczy”. Do czasu odpowiedzi — reguła wypełniania jako dane. | broszura JPK_PKPIR(3), objaśnienia 1 i 5 wzoru KPiR (Dz.U. 2025 poz. 1299); zapytanie do KAS | 07c | Otwarte |
| P-05 | e-KPiR za 2026: na jaki moment ocenia się, że podatnik „przesyła JPK_V7M” (art. 66 ust. 1 pkt 1 Polskiego Ładu), gdy w 2026 zmienił V7K ↔ V7M? | art. 66 ust. 1 ustawy z 29.10.2021 (Dz.U. 2021 poz. 2105, zm. Dz.U. 2023 poz. 1059); objaśnienia MF | 07c, 12b | Otwarte |
| P-06 | §13 rozporządzenia KPiR 2025 („podatnicy, o których mowa w art. 84 ustawy o VAT” — przychód z VAT pomniejszany na koniec miesiąca): zakres podmiotowy | ustawa o VAT art. 84 (V-07) | 07b-1 (ewidencje przyjmują kwoty netto; tryb brutto z pomniejszeniem czeka na P-06 — O-07b1-2) | Otwarte |
| D-07a-1 | Korekta treści zapisu KPiR jako nowa wersja z historią (§6 ust. 2 pkt 1 rozporządzenia) obok storna — rekomendacja: tak dla pól opisowych, kwoty tylko wpisem korygującym/stornem (ADR-031) | `docs/ANALIZA-KPIR-2026.md` §9 | 07a-1 | Przyjęto domyślnie rekomendację (ADR-031, 07a-1a) — do potwierdzenia przez właściciela |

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
| Profile mapowań konkretnych programów (dawny etap 13c) | Decyzja właściciela 2026-11-26 (Q-12): poza v1. Ogólny mechanizm wymiany danych istnieje (13c-core, ADR-061) — profile to dane użytkownika. Import stanu otwarcia pozostaje (07a). | po v1 (nowy etap po decyzji właściciela) |

## Decyzje do właściciela (00c)

| Id | Pytanie | Stan |
|---|---|---|
| Q-17 | Lokalny storage S3 w compose: SeaweedFS (Apache-2.0) zamiast MinIO (serwer AGPL-3.0, ADR-006). Plan/SPEC mówią o MinIO. Akceptujesz zamianę? Kod aplikacji nie zależy od wyboru (S3 API, 05d). | Otwarte — przyjęto SeaweedFS do czasu decyzji |
| Q-18 | Obraz i `docker compose up` nie były uruchamiane w środowisku nocnym (brak daemona Dockera). Do weryfikacji lokalnie/w CI: `docker build`, `compose up`, `/health/live`, Trivy. | Do weryfikacji |

## Dług techniczny

| Pozycja | Powód | Plan spłaty |
|---|---|---|
| — | — | — |

## Decyzje do właściciela (00c)

- **D-00c-1 SeaweedFS zamiast MinIO** w docker-compose (obrazy `minio/*` nie są już publikowane, MinIO AGPL). Plan i SPEC mówią o MinIO. Zaakceptować i poprawić PLAN/SPEC albo wrócić do MinIO. Dopisać do ADR-006 (SeaweedFS Apache-2.0, aws-cli Apache-2.0 w `storage-init`).
- **V-00c-2** Zweryfikować lokalnie `chrislusf/seaweedfs:4.55` (entrypoint, `/healthz`, polityka S3 ograniczona do bucketu) i zielone CI na GitHubie.
- **D-01a-1** FsCheck: dodać do testów property-based (nowa zależność, licencja Apache-2.0/BSD do ADR-006) czy zostać przy pętlach z ziarnem? Obecnie pętle.
- **V-01a-2** Uruchomić Stryker dla Domain i dobrać progi (ADR-005).

## Decyzje do właściciela (01c)

- **D-01c-1**: czy outbox/inbox/qrtz_* mają podlegać RLS, czy zostają tabelami systemowymi bez RLS (ADR-015, 02b).
- **V-01c-2**: zweryfikować w CI (Docker): `docker build --target migrator`, `docker compose up -d` pełny przepływ (migrator → api), oraz że `efbundle` faktycznie łączy się jako `mojekpir_owner` (lokalnie zweryfikowano manualnie, bez compose).

## Decyzje do właściciela (02a)

- **V-02a-1 (V-22)**: potwierdzić w OWASP Password Storage Cheat Sheet aktualną liczbę iteracji PBKDF2-HMAC-SHA512 (przyjęto 210 000) oraz numerację ASVS; strona nie była osiągalna z środowiska wykonawczego.
- **V-02a-2 (V-23)**: zweryfikować warunki użycia HIBP Pwned Passwords (atrybucja) przed włączeniem `Identity:BreachCheck:Enabled` w produkcji.
- **D-02a-1**: job sprzątający wygasłe/odwołane sesje i refresh tokeny (`IRecurringJob`) — retencja do ustalenia (np. 30 dni po wygaśnięciu); do 02c (razem z audytem).
- **D-02a-2**: tokeny e-mail (potwierdzenie/reset) są w ładunku outboxa — rozważyć szyfrowanie kolumny `payload` lub czyszczenie ładunku po przetworzeniu (02c).
- **D-02a-3**: cache statusu sesji (5 s) daje do 5 s opóźnienia odwołania na innych instancjach; przy potrzebie natychmiastowości — `Identity:SessionStatusCacheSeconds=0`.
- **V-02a-3**: pełny przepływ potwierdzenia e-maila przez Mailpit (SMTP z TLS poza Development) sprawdzić w środowisku z Dockerem; testy używają kolektora wiadomości.

## Decyzje i odstępstwa (02b)

- **D-02b-1 (do akceptacji ADR-015/016/017)**: tabele systemowe bez RLS (outbox/inbox/qrtz/identity), `czlonkostwa` z odczytem po `app.current_user`.
- **O-02b-1**: nie zrealizowano z planu 02b: `If-Match` na `PUT /role/{id}` i `/uprawnienia` (xmin istnieje, brak obsługi ETag w API), `GET /me/zaproszenia` (lista po e-mailu wymagałaby polityki RLS po e-mailu — zaproszenia akceptuje się linkiem z tokenem), admin jobów (`ListaNieudanychJobow`/`PonowJob`), rate limiting per tenant (partycja `tid`), filtr feature flag per tenant (`tenant_feature_overrides`), `MojeFirmy` bez nazw ról, `HybridCache` (zamiast: cache w pamięci procesu), `IgnoreFilter` ma test architektury, ale nie ma jeszcze konsumenta.
- **O-02b-2**: retencja `idempotency_records` zrobiona w 14a-3 (`Idempotencja:RetencjaDni`, 7). Zostaje usuwanie wygasłych zaproszeń — razem z D-02a-1.
- **O-02b-3**: unieważnianie cache uprawnień działa w procesie; między instancjami do TTL (`Tenancy:PermissionCacheSeconds`, 30 s).

## Decyzje i odstępstwa (02c)

- **D-02c-1 (ADR-018/019 do akceptacji)**; **V-02c-1**: wolumen `api-keys` w compose — uprawnienia zapisu dla użytkownika non-root kontenera (niezweryfikowane bez Dockera, Q-18).
- **O-02c-1**: poza zakresem 02c: `GET /admin/audyt` (wpisy instancji), zerowanie DEK w cache przy wygaśnięciu, re-wrap DEK po rotacji KEK (narzędzie), job `ReszyfrowanieJob` w Quartz (jest `ReencryptionRunner`; brak konsumenta do 02d), `[NieAudytowane]` bez użycia, maskowanie nagłówków `Authorization`/`Cookie` w logach HTTP (domyślny `UseSerilogRequestLogging` nie loguje nagłówków), step-up dla rotacji DEK (02d).
- **O-02c-2**: tokeny e-mail w outboxie (D-02a-2) nadal jawne w `payload` — do rozważenia szyfrowanie `IFieldEncryptor` (cel `outbox`).

## Decyzje i odstępstwa (02d)

- **D-02d-1 (ADR-020 do akceptacji)**; WebAuthn/passkeys (po 02d, ADR-020); własna implementacja TOTP zamiast Otp.NET (zob. ADR-020).
- **O-02d-1**: nie zrealizowano z planu: token `scope=mfa_setup` (zastąpiony wymuszeniem per żądanie), Idempotency-Key dla `POST /klucze-api`, rate limit weryfikacji kodów per użytkownik (jest per IP + lockout w domenie), `amr` po włączeniu MFA wymaga ponownego logowania, odświeżenie nie przenosi `tid`, tabela `mfa_kody_odzyskiwania` (kody jako `text[]`), `[RequiresStepUp]` dla przyszłych operacji (07b, 13b, 06b) dopisują ich etapy.
- **O-02d-2**: ostatnie użycie klucza API aktualizowane co najwyżej raz na 5 min.

## Decyzje i odstępstwa (02f)

- **D-02f-1 (ADR-042/044 do akceptacji)**; CSP i Trusted Types do potwierdzenia z Angular (F0/F13).
- **O-02f-1**: nie zrealizowano: `MapStaticAssets()` (zamiast: `UseStaticFiles` z nagłówkami cache), etap `node` w Dockerfile (od F0), flagi funkcji tenanta w kontekście (puste), lista sesji w kanale cookie nie rozróżnia „bieżącej” przez uchwyt (identyfikacja po `sid`), CSRF nie obejmuje anonimowego `/bff/login` (login-CSRF o niskim ryzyku), osobne `Idle`/`Absolute` w UI (komunikat o wygaśnięciu sesji).

## Decyzje i odstępstwa (03a)

- **V-03a-1 (V-07 — stawki od 2024 i limit zwolnienia zweryfikowane 2026-12-18, ADR-073; UE i stawki 2011–2023 otwarte)**: zweryfikować w ISAP: stawki VAT (art. 41 ustawy o VAT) i zwolnienia, `vat.limit_zwolnienia_podmiotowego` (wartość i zmiany od 2026 r.), listę państw członkowskich UE (TUE art. 49 / strona UE). Po weryfikacji zmienić `status`/`zweryfikowanoDnia` w plikach danych. Do tego czasu `Reguly:WymagajWeryfikacji=true` (domyślnie) blokuje użycie tych wartości w obliczeniach.
- **D-03a-1 (ADR-021 do akceptacji)**; **V-03a-2**: seed reguł w obrazie migratora (Docker) i w CI — podpięte w Compose (usługa `rules`) i w `scripts/e2e-local.sh` 2026-12-23; samego Compose nie sprawdzono (brak Dockera, O-05d-1), brak kroku w CI (Q-18).
- **O-03a-1**: nie zrealizowano z planu: `HybridCache` (cache w pamięci procesu), typy `Money`/`Procent`/`TerminDefinicja` jako wartości kluczy (struktury istnieją: `ProgPodatkowy`, `TerminDefinicja`; serializacja wartości przez `System.Text.Json`), JSON Schema walidowane biblioteką (walidacja ręczna `RuleFileParser` + plik `schema.json` jako dokumentacja kontraktu).

## Odstępstwa i uwagi F0 (2026-11-27)

- **O-F0-1:** snapshot OpenAPI ma ścieżki `/api/v{version}/…` bez parametru wersji; klient poprawiany post-processingiem (ADR-043). Docelowo naprawić w generatorze dokumentu OpenAPI (osobny slice backendu).
- **O-F0-2:** CI `web.yml` używa Node z obrazu runnera (brak przypiętego SHA `actions/setup-node` — nie da się zweryfikować SHA z tego środowiska); job `e2e` na `docker compose up --wait` **niezweryfikowany** (Q-18). Docker `web-build` i `COPY wwwroot` — także niezweryfikowane.
- **O-F0-3:** `npm audit` zgłasza tylko `moderate` (minimatch w zależnościach typescript-eslint, dev); próg `high` przechodzi.
- **O-F0-4:** ikony Material (font) odłożone do F1a (CSP bez zewnętrznych źródeł, wymaga self-hostingu).

## Odstępstwa i uwagi F1a (2026-11-27)

- **O-03b-1:** 03b zrealizowane (03b-1 + 03b-2): profil, osie czasu, rachunki firmy (szyfrowane IBAN + indeks ślepy, domyślny per waluta, wyłączenie deferred), ulgi (rejestr `IRodzajUlgi`; zakres ulg do potwierdzenia — Q-07), stan początkowy (roboczy → zatwierdzony → korekta z powodem). **Pozostało:** wersjonowanie `firmy_wersje` (ADR-023), `If-Match`, `IActionProvider<FirmaDto>`, konsument `TenantUtworzony`, słownik PKD, ostrzeżenie „zmiana formy od 1 stycznia” (źródła V-08/V-14), testy FsCheck osi czasu, skrypt `db/scripts/*` (katalog nie istnieje), reguła NIP po zatwierdzeniu pierwszego dokumentu (05a). Kwoty w API to teksty `"123.45"` (DecimalStringConverter); stan początkowy zawsze w PLN.
- **O-04a-1:** 04a zrealizowane częściowo (04a-1): domena (rodzaje, warianty identyfikatora, rachunki zaszyfrowane), CRUD, archiwizacja, wyszukiwanie (ILIKE + trigram; kursor = podpisane przesunięcie), historia z audytu, `_actions`, `IKontrahenciQueries`. **04a-2 zrobione:** mechanizmy metadanych UI (`IFieldMetadataProvider`, `IListMetadataProvider`, `FormMetadataCatalog`, endpointy `metadane-formularza`/`metadane-listy`, test spójności z walidatorem dla pól prostych; walidacja klienta to tylko UX). **Pozostało:** `If-Match`, `kontrahenci_wersje` (historia jest z audytu), wyszukiwanie niewrażliwe na diakrytyki (`unaccent`), wyszukiwanie po mieście, `UstawOznaczenia` jako osobna komenda (teraz część PUT), rejestr typów identyfikatorów jako klasy (teraz enum), pozycja menu (po stronie frontendu F3).
- **O-F2-1:** F2 zrealizowane w zakresie potrzebnym kontrahentom: `DynamicForm` (typy text/enum/boolean/textarea/date, nip/money/decimal jako tekst; `visibleWhen`/`requiredWhen`, sekcje, błędy serwera na pola), `ActionBar` (`_actions`, Idempotency-Key, potwierdzenie dla DELETE), `DynamicList` (kolumny/filtry/sortowanie z metadanych, kursor, preferencje filtrów w `localStorage`), mapowanie ProblemDetails (409/412/428 → komunikat o konflikcie), nawigacja „Kontrahenci”, ekrany `/kontrahenci`. **Pozostało:** kontrolka lookup (autocomplete) i IBAN, kolekcje wierszy, `If-Match`/ETag i widok różnic przy konflikcie, rachunki kontrahenta w UI (dodawanie/usuwanie), e2e Playwright na kontrahentach (stack z compose), test „brak twardych reguł” (statyczny), `ColumnMetadata.SortKey` (nowe pole kontraktu).
- **O-05a-1:** (05a-2 zrobione częściowo 2026-12-18 — ADR-073, luki O-05a2-*) 05a-1 zrobione: serie numeracji (domena, wzorce, liczniki atomowe, `INumeracjaService`, 5 endpointów, uprawnienia `numeracja.*`). **Pozostało (05a-2):** agregat `Faktura`, pozycje i wyliczenia VAT (strategia zaokrągleń — V-25 niezweryfikowane; stawki z reguł 03a niezweryfikowane V-07), rejestr typów dokumentów (`IDocumentTypeDefinition`), zatwierdzanie z numerem, płatności, `IPostingRule` (kontrakt), test rozszerzalności `TEST-NOTA`. Nie implementować wyliczeń VAT bez źródeł (CLAUDE.md: nie zgaduj przepisów) — najpierw V-25/V-07 lokalnie.
- **O-F3-1:** F3 (część): strona `/firma` — profil przez silnik F2 (metadane `/firma/metadane-formularza`), ustawienia podatkowe (historia + dopisanie zmiany; wartości ze słownika serwera), rachunki (lista/dodanie/usunięcie); nawigacja „Firma”. **F3-2:** strona `/ustawienia/numeracja` (lista, tworzenie, dezaktywacja, podgląd numeru; nawigacja „Numeracja dokumentów”). **F3-3 zrobione:** sekcje ulg (lista, dodanie, zakończenie — backend nie ma usuwania ulgi) i stanu początkowego (podgląd, zapis roboczy, zatwierdzenie, korekta z powodem; kwoty jako tekst, PLN) na `/firma`, serwis `FirmaService` + testy Vitest. **Słownik rodzajów ulg zrobiony:** `GET firma/ulgi/rodzaje` + select w UI. **Wybór roku stanu zrobiony** (przycisk „Wczytaj rok”). **Pozostało:** kody PKD i adres działalności (brak kontrolki listy — zachowywane z profilu przy zapisie); ustawienie rachunku domyślnego i VAT w UI; testy komponentu strony firmy i e2e; `kasowy-vat` jako przełącznik.
- **O-F1a-1:** snapshot OpenAPI nie opisuje schematów odpowiedzi (`/bff/*`, `/me/kontekst`) — modele odpowiedzi w `web/src/app/core/auth/models.ts` pisane ręcznie wg DTO backendu. Docelowo dodać `Produces<T>` w endpointach i regenerować klienta.
- **O-F1a-2:** zakres F1a zrealizowany częściowo (F1a-1): shell (menu z `/me/nawigacja` przez kontekst, przełącznik firmy, wylogowanie), logowanie z MFA (kod/recovery), guardy sesji, dialog step-up z ponowieniem żądania (403 `auth.step_up_wymagany`), CSRF z odświeżaniem po zmianie tożsamości. **F1a-2 zrobione:** rejestracja, potwierdzenie e-mail, reset hasła, konfiguracja MFA z QR (`qrcode`), tworzenie firmy. **F1a-3 zrobione:** ekran konta (zmiana hasła/e-maila, lista i odwołanie sesji), potwierdzenie zmiany e-maila (`/konto/potwierdz-email`). **Pozostało:** e2e na stacku z compose (TOTP; wymaga Dockera, Q-18); nowe ekrany bez e2e (tylko testy jednostkowe serwisu); zmiana nazwy sesji (PATCH) pominięta.
- **O-F1b-1:** F1b zrobione (członkowie, zaproszenia, role z wyborem uprawnień, klucze API z sekretem pokazanym raz, audyt z filtrem i weryfikacją łańcucha, akceptacja zaproszenia `/zaproszenie?token=`). Endpointy administracyjne nie zwracają jeszcze `_actions` (`ResourceResponse` nieużywany), więc przyciski nie są z nich sterowane: menu ukrywa sekcje wg uprawnień, a 403 jest komunikatem. Do F2 (ActionBar). Brak: zmiana ról członka w UI (PATCH `czlonkowie/{id}/role`), edycja nazwy/opisu roli, szczegóły wpisu audytu (`audyt/{id}`), e2e.
- **O-F1a-3:** e2e F1a-1 używa mocków `page.route` (bez backendu); budżet bundla ostrzeżenie podniesione do 750 kB (Material + formularze).

## Pluginy (etap 28a, 2026-12-12)

- **O-28a-1:** (a) Kontrakt `MojeKpir.Extensions.Abstractions` zawiera na razie tylko `IModule`/manifest/wersję; pluginy kompilują się też względem `MojeKpir.Application` i `MojeKpir.Api` (`IEndpoint`, `IRequestHandler`, `IPermissionProvider`, `RequirePermission`), których stabilność nie jest gwarantowana — docelowo przenieść stabilne interfejsy do Abstractions i dodać testy zgodności kontraktu (API diff). (b) Pola własne, rejestr akcji/przycisków, typy pól — osobne etapy; plugin ma je rozszerzać przez nowe pliki rejestrów. (c) Podpis pluginu (poza SHA-256 z manifestu — manifest leży obok DLL, więc hash chroni przed przypadkową podmianą, nie przed atakującym z zapisem do katalogu; docelowo hash/podpis w konfiguracji hosta albo podpis Authenticode/minisign). (d) Brak sandboxu wykonania — plugin to zaufany kod w procesie. (e) Pluginy z własnymi migracjami/tabelami (RLS, `TenantId`) — brak mechanizmu; dopisać wraz z polami własnymi. (f) Wyładowanie/przeładowanie bez restartu niewspierane. (g) Dziennik ładowania idzie przez logger startowy (konsola), nie Serilog. (h) Kopiowanie transitywnych DLL rdzenia do katalogu pluginu jest nieszkodliwe (host ma pierwszeństwo), ale zalecane `Private=false`.
## Etap 28c: akcje i gotowość do publikacji (2026-12-12)

- **O-28c-1 (weryfikacja):** kod C# i testy etapu 28c powstały w środowisku, w którym `dotnet restore` kończy się błędem NU1902/NU1903 (nowe doradztwa bezpieczeństwa: `Microsoft.AspNetCore.Identity.EntityFrameworkCore`/`Microsoft.Extensions.Identity.Core` 10.0.15 — GHSA-47j5-f64q-w7xc, GHSA-fq9x-gv3c-8fxr; `Microsoft.Bcl.Cryptography` 10.0.2 — GHSA-jhxf-6qff-p2jg; `NuGetAudit` jest błędem w `Directory.Build.props`). Kod produkcyjny skompilowano, ale **testy .NET nie były uruchomione**, a snapshot `docs/api/openapi-v1.json` i klient `web/src/app/api/generated` **nie zostały odświeżone** — do wykonania po podbiciu paczek: `UPDATE_SNAPSHOTS=1 dotnet test tests/MojeKpir.Api.IntegrationTests`, `cd web && npm run api:generate`. Podbicie wersji paczek wymaga weryfikacji licencji (ADR-006 pkt 4) i odświeżenia `packages.lock.json`.
- **O-28c-2:** poza zakresem 28c (edytor akcji własnych w SPA zrobiony w 28e — `/ustawienia/akcje`; brak w nim: uruchamiania akcji z listy, podglądu wywołań/statusu dostarczeń, step-up): akcje masowe i menu kontekstowe jako osobne typy w katalogu, deskryptory typów zasobu dla kolejnych zasobów (teraz: kontrahent), akcje na listach, wymóg step-up (`[RequiresStepUp]`) przy tworzeniu/zmianie akcji własnej, limit częstotliwości uruchamiania, edycja dostosowań per rola, wysyłka webhooków z pluginu przez `IWebhookTransport` (dokumentacja w `docs/EXTENDING.md`, gdy powstanie).
- **O-28c-3:** `DostosowaniaActionCustomizer` czyta dostosowania przy każdej odpowiedzi z `_actions` (jedno zapytanie po indeksie) — rozważyć cache per tenant z unieważnianiem po zdarzeniu `DostosowanieAkcjiZmienione`.
- **O-28c-4:** ikony przycisków wymagają fontu ikon (Material Icons/Symbols) — nie jest dołączony do SPA (CSP bez zewnętrznych fontów); dodać self-hosted font (nowa zależność → ADR-006) albo zestaw SVG.
- **V-28c-1:** zalecenia OWASP SSRF/webhook i sposób weryfikacji podpisu po stronie odbiorcy nie były weryfikowane w źródłach pierwotnych (ADR-047) — sprawdzić przed publikacją dokumentacji integratora.
- **Q-OSS-1 (decyzja 2026-12-12: właściciel jako osoba — brakuje imienia i nazwiska oraz roku do wpisania w `NOTICE`; git config w środowisku to „Claude”, więc nie wpisuję samodzielnie):** kto jest posiadaczem praw autorskich do linii `Required Notice:` w `NOTICE` (osoba/firma) i od jakiego roku? Do czasu decyzji w `NOTICE` jest zastępczy tekst. Decyzja o licencji — ADR-048 (zaproponowany; `LICENSE` wprowadzony tymczasowo).
- **Q-OSS-2:** adres kontaktowy do zgłaszania naruszeń `CODE_OF_CONDUCT.md` (w tekście Contributor Covenant 2.1 pole „[INSERT CONTACT METHOD]” zastąpiono odesłaniem do GitHub/SECURITY.md).
- **Q-OSS-3 (decyzja 2026-12-12: CLA zamiast samego DCO — do przygotowania tekst CLA po konsultacji prawnej i narzędzie, np. CLA Assistant):** CLA vs sam DCO (ADR-048 pkt 4): wymagana konsultacja prawna, wybór narzędzia (np. CLA Assistant), ewentualne rozważenie licencji typu BSL/FSL. Sprawdzanie sygnowania DCO w CI.
- **O-OSS-1:** do publikacji zostaje: screenshoty/demo (tryb demo — Etap 23), instalacja jednym poleceniem poza `docker compose` (Etap 27), `docs/EXTENDING.md` + przykładowy plugin, przegląd historii gita pod kątem danych właściciela (patrz raport skanu: metadane autora w historii i login GitHub w URL-ach README/QUICKSTART/szablonach; plik `MojeKPiR-prompt.md` to wewnętrzny prompt — rozważyć usunięcie z wydania publicznego), uzupełnienie nagłówków SPDX (opcjonalnie).

## Luki etapu 28b — pola własne (2026-12-12)

- **O-28b-1:** pola własne tylko dla Kontrahenta. Kolejne encje (dokument, towar/usługa, środek trwały, wpis) = nowy `ICustomFieldsHost` + `HasCustomFields` + migracja kolumny i indeksu GIN (opis w `docs/CUSTOM-FIELDS.md`).
- **O-28b-2:** wartości pól własnych nie trafiają do dokumentów (migawka kontrahenta na fakturze), raportów, eksportów (CSV/JPK/ZIP) ani szablonów PDF/e-mail. Do decyzji, które pola mają być migawkowane.
- **O-28b-3:** ZAMKNIĘTE (etap 28d): SPA ma renderery wszystkich typów pól własnych, filtry/sortowanie i ekran `/ustawienia/pola-wlasne`.
- **O-28d-1:** SPA: wartość domyślna w formularzu definicji tylko dla typów text/longtext/email/url/integer/decimal/date/bool/choice (money, multichoice, reference — tylko przez API); lookup ma wbudowane źródło tylko dla `kontrahent` (`ZRODLA_LOOKUP`, kolejne encje = wpis lub renderer z pluginu); operatory filtrów listy wyprowadzone z typu UI po stronie SPA (metadane filtra nie niosą listy operatorów — rozważyć pole `Operators` w `FilterMetadata`); kolejność tylko przyciskami ↑↓ (bez przeciągania).
- **O-28b-4:** filtrowanie i sortowanie po polach wrażliwych jest niemożliwe z założenia (szyfrogram); sortowanie po `multichoice` i `reference` niewspierane; max 5 filtrów pól własnych na zapytanie i 100 definicji na typ encji.
- **O-28b-5:** usunięcie opcji słownika (choice/multichoice) lub zawężenie min/max nie unieważnia wartości już zapisanych; walidacja działa przy kolejnym zapisie. Do decyzji: narzędzie migracji/raportu niezgodnych wartości.
- **O-28b-6:** uprawnienia nazwane `pola-wlasne.odczyt`/`pola-wlasne.zarzadzanie` zamiast `polaWlasne.*` z briefu — regex katalogu uprawnień (`^[a-z][a-z0-9-]*\.[a-z][a-z0-9-]*$`) nie dopuszcza camelCase. Nazwy pól w API/metadanych pozostają `polaWlasne.<klucz>`.
- **O-28b-7:** brak zmiany typu/klucza/wrażliwości po utworzeniu definicji (świadomie — ADR-046); migracja typu wymaga nowej definicji i przepisania wartości.

## Luki etapu 13a — załączniki (2026-12-12)

- **O-13a-1:** osierocone pliki załączników sprząta zadanie `zalaczniki-sprzatanie` (14a-2, domyślnie tylko raport). Zostaje: fizyczne czyszczenie załączników po wygaśnięciu retencji i okresy przechowywania z przepisów (źródła do weryfikacji, V-xx).
- **O-13a-2:** upload buforuje plik w pamięci (limit 10 MiB domyślnie); szyfrowanie/skan w locie dla dużych plików (paczki KSeF/JPK) i S3/MinIO (`S3FileStorage`, Q-17) — osobne adaptery.
- **O-13a-3:** zrobione — faktury i zakupy (także dowody wewnętrzne) są od 13a-3 właścicielami załączników; PDF i e-mail faktury z 05d.
- **O-13a-4:** UI załączników zrobione w 28e (panel na karcie kontrahenta: lista, upload z postępem i podpowiedziami rozmiaru/typu, drag&drop, pobieranie, nowa wersja, usuń/przywróć, retencja, ostrzeżenie „Nieprzeskanowany”). Zostaje: e2e Playwright na stacku (Docker), paginacja listy (kursor — panel pokazuje pierwszą stronę), podgląd obrazów/PDF, upload wielu plików naraz, `Produces` dla list w OpenAPI (klient NSwag nie zna typów list — SPA używa ręcznego `ZalacznikiService`).
- **O-13a-5:** audyt odczytów (pobrań) treści załączników nie jest zapisywany (audytowane są komendy); do decyzji, czy pobrania mają trafiać do dziennika audytu.
- **O-13a-6:** CSP `sandbox` dla pobrań nie jest ustawiany (globalna polityka nagłówków nadpisuje nagłówek endpointu) — kompensują `attachment`, `nosniff` i `default-src 'none'`; rozważyć osobną politykę nagłówków dla tras `/tresc`.
- **O-13a-7:** ClamAV zweryfikowany wyłącznie na fałszywym demonie (protokół `zINSTREAM`); test z prawdziwym `clamd` (kontener w compose) i plikiem EICAR do wykonania lokalnie/CI z Dockerem. Limit `StreamMaxLength` clamd (domyślnie 25 MB) musi być ≥ `MaksRozmiarBajtow`.
- **O-13a-8:** wykrywanie typu: tekst (UTF-8) obejmuje CSV/HTML/skrypty bez rozróżnienia; brak wykrywania polyglotów (np. PDF z dopiskiem) — mitigacja: attachment + nosniff + brak interpretacji po stronie serwera.
- **O-13a-9 (V-16):** okres retencji załączników nie jest zgadywany: `Zalaczniki:Retencja:Lata` jest puste, więc automatyczna retencja jest wyłączona (działa tylko ręczna `PUT /zalaczniki/{id}/retencja`). Polityka (`PolitykaRetencji`) liczy koniec jako 31 grudnia roku dokumentu + N lat i bierze najdłuższy z dat zgłoszonych przez właściciela. Do ustalenia z doradcą i opisania ze źródłem: podstawa i liczba lat dla ksiąg i dowodów (Ordynacja podatkowa art. 70 i 86, ustawa o rachunkowości art. 74, przepisy o KPiR), oraz czy liczyć od końca roku podatkowego dokumentu, czy od końca roku, w którym minął termin płatności podatku. Gdy wartość będzie znana, powinna trafić do reguł z datą obowiązywania zamiast do konfiguracji.
- **O-13a-10:** załącznik ma jednego właściciela, więc „najdłuższy z powiązanych” działa tylko wtedy, gdy właściciel zgłasza kilka dat (`IWlascicielZalacznika.DatyDokumentowAsync`). Daty zgłasza import wyciągu (koniec okresu) oraz od 13a-3 wystawiona faktura i zatwierdzony zakup (data wystawienia; szkic nie ma retencji). Wycofanie importu wyciągu w trakcie retencji nie usuwa jego pliku (zostaje załącznik bez żywego właściciela).
- **O-13a-11:** tekst do wyszukiwania (`tekst_szukania`) zawiera migawkę nazwy właściciela (np. kontrahenta) z chwili dodania lub zmiany załącznika; zmiana nazwy kontrahenta nie odświeża istniejących załączników. Do rozważenia: odświeżanie po zdarzeniu zmiany właściciela albo zadanie przeliczające. Wyszukiwanie używa słownika `simple` (bez rdzeni polskich słów): słowa jako prefiksy i podciąg po trigramach, bez polskich znaków (`unaccent`); wyniki są obcięte do `Zalaczniki:MaksWynikowWyszukiwania` (1000). Tekst wyekstrahowany z plików (PDF/OCR) wejdzie do indeksu razem z 17a.
- **O-13a-12:** usunięcie załącznika po retencji jest nadal miękkie (wiersze i zaszyfrowana treść zostają); fizyczne kasowanie treści i wersji (rola aplikacji nie ma DELETE na `zalaczniki*`, poza `zalaczniki_tagi`) wymaga osobnej decyzji. Uprawnienie do usunięcia po wygaśnięciu retencji to dodatkowe `zalaczniki.usun-po-retencji` (tylko właściciel firmy).
- **O-13a-13:** ClamAV tylko na fałszywym demonie (zINSTREAM) i bez Dockera: obraz `clamav/clamav:1.4` w profilu `av` (compose, `ZALACZNIKI_SKANER=clamav`) i EICAR na prawdziwym `clamd` do sprawdzenia lokalnie (Q-18, O-13a-7; testy Testcontainers nie powstały — brak Dockera). Port zostaje pod nazwą `IVirusScanner`. Zainfekowany plik jest odrzucany już przy wgraniu; kwarantanna (status `Zainfekowany`, treść nie jest serwowana) dotyczy ponownego skanu `POST /zalaczniki/{id}/skanuj` istniejącej wersji, także o tej samej treści w innych załącznikach. Brak cyklicznego skanowania wszystkich plików po aktualizacji sygnatur.
- **O-13a-14:** ekrany (tagi, wyszukiwanie, wersje, kwarantanna, pliki po upływie retencji) zrobione w 13a-2. Zostaje: job `zalaczniki-retencja` (`Zalaczniki:Retencja:Cron`) powiadamia od 20b osoby z `zalaczniki.usun` (raz w miesiącu); podpowiedzi istniejących tagów przy wpisywaniu; operacje na wielu plikach naraz.
- **O-13a-15:** skrypt migracji `db/scripts/0032_ZalacznikiPelne.sql` to pierwszy plik w tym katalogu (wcześniejsze migracje go nie mają, O-28f-7); zawiera tylko zmianę 0032 (`--idempotent`, od poprzedniej migracji).
- **O-13b-1:** archiwum backupu budowane w pamięci (limity `Backup:Maks*`); dla dużych tenantów potrzebny eksport strumieniowy do pliku tymczasowego.
- **O-13b-2:** brak flagi pozwalającej przywrócić kopię ze zerwanym łańcuchem audytu (świadomie: restore odrzuca); do decyzji, czy potrzebny tryb awaryjny.
- **O-13b-3:** status tenanta `DoUsuniecia` nie blokuje zapisów (zamrożenie firmy do usunięcia); do dodania razem z polityką retencji.
- **O-13b-4:** anonimizacja kontrahenta nie obejmuje treści załączników (mogą zawierać dane osobowe) ani adresów e-mail w payloadach outboxa; do uzupełnienia, gdy powstaną dokumenty.
- **O-13b-5:** `Rodo:RetencjaLat`, `Backup:Usuwanie:RetencjaLat` i źródła `IPodstawaRetencji` (V-16: Ordynacja podatkowa art. 86, RODO) — wartości do ustalenia z doradcą; moduły dokumentów mają zgłosić podstawę.
- **O-13b-6:** brak adaptera S3 dla `IBackupSink`; KDF archiwum PBKDF2 (do rozważenia Argon2id, V-22); kontrola zgodności wersji schematu ogranicza się do numeru migracji.
- **O-13b-7:** usunięte firmy nadal są iterowane przez runnery jobów (tanie, ale do odfiltrowania po statusie `Usuniety`).

- **O-28e-1:** limit rozmiaru i dozwolone typy w SPA są stałymi (zgodnymi z domyślną konfiguracją backendu) — wyłącznie podpowiedź; docelowo wystawić je w metadanych akcji `dodaj-zalacznik` (konfiguracja `Zalaczniki:*` może się różnić w instalacji).
- **O-28e-2:** `scripts/bootstrap.sh` tylko bash (Linux/macOS/WSL); wariant PowerShell do dodania. Niezweryfikowane z działającym Dockerem: `docker compose up` z wolumenem `./plugins` (tylko `docker compose config`). Przy `--force` stare wolumeny Postgresa zachowują poprzednie hasła — wymagane `docker compose down -v`.
- **O-12a-1:** brak `IReadDb`/Dapper i zapytań SQL w plikach `.sql` (ADR-034): pierwszy raport czyta repozytoria EF; port, timeout zapytania, test architektury „SQL tylko w `.sql`” i test RLS bez filtra EF dojdą z pierwszym raportem agregującym. Dopóki ich brak, raport z N+1 może być wolny (limit wierszy chroni tylko odpowiedź).
- **O-12a-2:** ~~eksport raportów do PDF~~ — zrobione w 05d (ADR-028). ClosedXML pozostaje opcją dla bogatszych arkuszy (stylowanie, wykresy).
- **O-12a-3:** zadania asynchroniczne dla dużych raportów (`raporty_zadania`, 202 + `Location`, plik w `IFileStorage` z krótkim linkiem tylko dla autora, `IBackgroundJobs`) oraz rate limit eksportu — nie zrobione; synchroniczny eksport ma limit wierszy (`Raporty:MaksWierszy`, 10 000) i bufor w pamięci.
- ~~**O-12a-4**~~: zrobione w 12a-2 (ADR-102) oprócz uzgodnienia z KSeF, które powstaje w 06c-3; podsumowanie PIT daje istniejący raport `pit.zeznanie`. Pierwotny zapis: raporty startowe z PLAN-u (PrzychodyKoszty, WynikFinansowy, Cashflow, Należności/Zobowiązania, ZestawienieVat, PodsumowaniePit, PorownanieRokDoRoku, UzgodnienieKsef, RejestrDokumentow) wymagają modułów źródłowych i przepisów (V-xx); każdy to nowa klasa `IReportDefinition` + testy krzyżowe sum z modułem źródłowym i snapshot (Verify).
- **O-12a-5:** częściowo zrobione w 12a-2 (parametry, sortowanie, filtr, test e2e). Zostaje: paginacja dużych wyników w przeglądarce i typy odpowiedzi w kliencie NSwag. Pierwotny zapis: SPA: brak zapamiętywania ostatnich parametrów, sortowania/filtrowania wyniku po stronie klienta, paginacji dużych wyników i testu e2e (Playwright + axe) ekranu `/raporty`; klient NSwag nie zna typów odpowiedzi (używany ręczny `RaportyService`).
- **O-12a-6:** wiersze wyniku to `object?` (serializacja po typie wykonania); typowany kontrakt kolumn pozostaje konwencją (typ kolumny steruje formatem). Pola własne typu `money`/`choice`/`date` raport podaje jako tekst — rozważyć typowane kolumny dat i kwot z walutą.
## Luki etapu 17c — serwer MCP (2026-12-12)

- **O-17c-1 (decyzja 2026-12-12: rozszerzyć allowlistę o wybrane zapisy — realizacja etap 17c-2):** klucze API mają w API allowlistę `[AllowApiKey]` tylko dla odczytu (kontrahenci, firma, członkowie, role, uprawnienia, zaproszenia). Agent z kluczem nie zapisuje nic i nie widzi pól własnych, akcji, załączników, audytu, reguł ani numeracji. Opcje: (a) rozszerzyć allowlistę o wybrane żądania (osobna decyzja bezpieczeństwa, ADR-020), (b) wymagać tokenu użytkownika dla agenta, (c) osobny typ klucza „agent” z jawnym zakresem. Do czasu decyzji pełny zakres wymaga tokenu użytkownika.
- ~~**O-17c-1**~~ **Zamknięte (2026-12-12, ADR-058):** allowlista `[AllowApiKey]` rozszerzona o wybrane zapisy (pola własne, kontrahenci, dostosowania akcji, załączniki, raporty, wyciągi, kalendarz, powiadomienia, numeracja-odczyt); poza nią klucze, role/członkowie, backup, RODO, webhooki, akcje własne.
- **O-17c-2:** token dostępu jest krótkotrwały, a role Owner/Accountant wymagają sesji z MFA — brak menedżera sesji w MCP (odświeżanie przez refresh token z rotacją i trwałym zapisem, wybór firmy `switch-tenant`). Dziś użytkownik dostarcza nowy token po `401` (HTTP: nagłówek klienta).
- **O-17c-3:** kontrakt OpenAPI nie opisuje filtrów po polach własnych (`polaWlasne.<klucz>.<op>`) ani schematów odpowiedzi (większość `200 OK`); narzędzia nie mają schematu wyjścia ani filtrów po cechach. Uzupełnić atrybuty `Produces`/parametry w API i odświeżyć migawkę.
- **O-17c-4:** `Mcp:ToolAssemblies` ładuje DLL w procesie MCP bez izolacji `AssemblyLoadContext`, manifestu i allowlisty hash (jak pluginy, ADR-045/O-28a-1); dopisać loader z izolacją i podpisem.
- **O-17c-5:** rate limit i audyt wywołań narzędzi są per proces MCP (log), a zmiany po stronie API audytuje API jako użytkownika poświadczenia — brak rozróżnienia „zrobione przez agenta” w dzienniku audytu — dla kluczy API rozwiązane (ADR-058: `actorType=ApiKey` + id klucza); przy tokenie użytkownika nadal brak (nagłówek `User-Agent` nie jest zapisywany).
- **O-17c-6:** redakcja sekretów po nazwie pola jest heurystyką; sekret zwracany jednorazowo przez API (np. tworzenie akcji własnej) nie dociera do agenta (świadomie). Przegląd nazw pól przy każdym nowym module z sekretami.
- **V-17c-1:** wytyczne bezpieczeństwa MCP (autoryzacja, prompt injection) nie były weryfikowane na stronach źródłowych w tej sesji — zweryfikować przy akceptacji ADR-052; zweryfikować też zgodność z aktualną wersją specyfikacji protokołu (klienci HTTP: OAuth).
- **O-17c-7:** narzędzia nie mają jeszcze nieinteraktywnego trybu `elicitation` (potwierdzenie `confirm` przez klienta MCP zamiast parametru); do rozważenia, gdy klienci to szeroko wspierają.
- **O-23-1 (częściowo zamknięte 2026-12-24):** firma demo ma dane firmy, faktury, koszty, zapłaty, pojazd i ustawienia ZUS z ostatnich sześciu miesięcy. Brakuje: środków trwałych, wyciągów bankowych, wpłat ZUS i podatków, faktur w walucie i korekt. NIP-y demo zaczynają się od 000, więc plik KSeF z firmy demo celowo nie przechodzi walidacji.
- **O-23-2:** reset demo co N godzin i baner „DEMO” w odpowiedziach API/SPA, blokada integracji zewnętrznych w instancji demo — nie zrobione (wymaga wyboru: reset bazy vs. usunięcie firmy demo, które jest sprzeczne z append-only audytem).
- **O-23-3:** wgranie demo jest „wszystko albo czyść bazę” (znacznik po sukcesie); częściowe wgranie wymaga `docker compose down -v`. Do rozważenia: wznawianie dostawców idempotentnych. `seed-demo` w Development wymaga `Security:RequireMfaForPrivilegedRoles=false` (właściciel demo nie ma MFA).
- **O-14a-1:** zrobione w 14a-2: `docs/SECURITY-ASVS.md` (cały poziom 1, część poziomu 2). Zostaje: pozostałe wymagania poziomu 2 (lista w dokumencie) i mapowanie OWASP API Top 10.
- **O-14a-2:** `dast.yml` (OWASP ZAP API scan na compose z danymi demo) — wymaga Dockera i generatora demo (14b); nie uruchamiane w tej sesji.
- ~~**O-14a-3**~~ zrobione w 14a-2 (`KatalogBazyTests`, porównanie nagłówków w `TenantIsolationTests`). Czasów odpowiedzi nie mierzono → O-14a2-8.
- ~~**O-14a-4**~~ zrobione w 14a-2 (ADR-103, OPERATIONS §4 i §6).
- **O-14a-5:** strumień zdarzeń i opis alertów zrobione w 14a-2. Zostaje: SBOM i raport licencji w CI, przegląd `.trivyignore`.
- ~~**O-14a-6**~~ zrobione w 14a-2 (`ParseryOdpornoscTests`, bez nowych bibliotek).
- **O-14a-7:** CORS jest wyłączony (brak middleware); gdy SPA będzie hostowane na innym origin, dodać whitelistę z konfiguracji + test odrzucenia nieznanego origin (dziś test pilnuje braku nagłówków).
- **O-14a-8:** limit `heavy` jest per użytkownik/IP, nie per tenant; przy wielu użytkownikach jednej firmy rozważyć partycję per `tid`. Limity w pamięci procesu — przy wielu instancjach potrzebny współdzielony magazyn (Redis).
- **O-14a-9:** `Assembly.Location` załadowanego pluginu jest pusty (ładowanie z bajtów) — odnotować w `docs/EXTENDING.md`, gdy plugin ma czytać zasoby obok DLL (użyć `AppContext`/ścieżki z konfiguracji).
- **O-14a2-1 (decyzja):** sprawdzanie haseł w wyciekach (HIBP) jest domyślnie wyłączone i nie ma lokalnej listy najczęstszych haseł. Propozycja: włączyć HIBP domyślnie (na zewnątrz idzie tylko 5 znaków skrótu) albo dołączyć listę 3000 haseł.
- **O-14a2-2:** token zaproszenia jest w ścieżce żądania (`me/zaproszenia/{token}/…`, `me/zaproszenia-biura/{token}/…`). Własne logi i ślady go maskują, ale log serwera proxy nie. Przenieść token do treści żądania (zmiana API i SPA).
- ~~**O-14a2-3**~~ — zrobione w 14a-3: `no-store` dla całego API i `/bff`, `Clear-Site-Data: "cache"` przy wylogowaniu, wpisane teksty filtrów tylko w pamięci karty.
- **O-14a2-4 (decyzja):** terminy usuwania podatności w zależnościach. Propozycja: krytyczne 7 dni, wysokie 30, pozostałe 90.
- **O-14a2-5 (decyzja):** klucze Data Protection leżą w bazie jawnie, więc kopia bazy pozwala podpisać token JWT. Propozycja: opcjonalna ochrona certyfikatem (`ProtectKeysWithCertificate`), certyfikat poza bazą.
- **O-14a2-6:** połączenie aplikacji z bazą w `docker-compose.yml` nie używa TLS (jedna sieć kontenerów); opisać i sprawdzać `SSL Mode=VerifyFull` dla bazy na innym serwerze.
- **O-14a2-7:** klucz indeksu wyszukiwania rachunków pochodzi z pierwszego DEK i nie zmienia się przy rotacji; po wycieku trzeba by przeliczyć indeks.
- **O-14a2-8:** nie porównano czasu odpowiedzi dla zasobu obcego i nieistniejącego.
- **O-14a2-9:** `purge_tenant(uuid)` może wywołać rola aplikacji dla dowolnej firmy (SECURITY DEFINER); ograniczyć do firm ze zleceniem usunięcia sprawdzanym w bazie.
- **O-14a2-10:** wpisy audytu sprzed 14a-2 mogą zawierać szyfrogramy (np. owinięte klucze plików). Są niezmienne, więc zostają; po wycieku KEK traktować je jak dane, które wyciekły.
- **O-14a2-11:** bez testów odporności: czytnik PDF (PdfPig), archiwum kopii zapasowej, odpowiedzi KSeF i usług zewnętrznych.
- **O-14a2-12:** wartość pod starym kluczem w kopiach zapasowych: po odtworzeniu bazy sprzed rotacji KEK potrzebna jest też stara kopia pliku KEK. Program tego nie sprawdza przy starcie.
- **O-22-1:** dziennik dostaw webhooków (`webhooki_dostawy`, razem z pełnym ładunkiem) i wiadomości outboxa rosną bez retencji — job sprzątający (np. dostarczone > 30 dni, martwe > 90 dni) i anonimizacja ładunku po dostarczeniu; okres retencji do decyzji właściciela.
- **O-22-2:** brak walidacji konfiguracji `Webhooki:MaksProb` ≤ `Outbox:MaxAttempts` (przy odwrotnej relacji dead-letter wykona outbox, a dostawa zostanie `Ponawianie`) — dodać `IValidateOptions` przy starcie.
- **O-22-3:** tylko jeden wspólny sekret na subskrypcję i brak okna nakładania się przy rotacji (stary sekret przestaje działać natychmiast) — do rozważenia podpis wieloma sekretami w okresie przejściowym (`v1=a,v1=b`).
- **O-22-4:** brak kolejności dostaw i limitu przepustowości per subskrypcja (tylko limit otwartych dostaw per tenant); brak wyłączania subskrypcji po serii porażek (circuit breaker) i powiadomienia właściciela o dead-letter.
- **O-22-5:** `occurredAt` w kopercie to czas fan-outu (zdarzenia domenowe nie niosą czasu, ADR-008); katalog zdarzeń obejmuje tylko kontrakty z `TenantId` — zdarzenia przyszłych modułów (faktury, KSeF) pojawią się automatycznie, ale warto zdecydować, które są „publiczne” (lista wyłączeń `ReguliWebhookow.WylaczonePrefiksy`).
- **O-22-6:** trasa `/api/v1/webhooki` zamiast `/webhooki-wychodzace` z PLAN (ADR-055) — do akceptacji razem z ADR; ekran webhooków nie ma jeszcze stronicowania dziennika (kursor `przed` jest w API).

- **V-12b-1:** ~~święta i terminy VAT/JPK_V7/ZUS/PIT~~ — zrobione w 12b-2 (ADR-083). VAT-UE zrobione w 08c (ADR-087).
- **O-12b-1:** adresaci przypomnień to wszyscy aktywni członkowie firmy (bez filtra po `kalendarz.odczyt`); brak eskalacji (po N dniach bez wykonania → inny adresat/kanał).
- **O-12b-2:** brak kanału webhook i SMS jako `INotificationChannel` (webhooki zdarzeń: ADR-055) oraz konsumentów zdarzeń alarmowych z innych modułów (`LimitZwolnieniaVat*`, dead-letter KSeF/JPK, `FakturaOffline`) — dostawcy w etapach tych modułów przez `INotificationService`.
- **O-12b-3:** `.ics` to jednorazowy plik, bez adresu do subskrypcji (wymagałby osobnego tokenu); cron Quartz w czasie serwera — rozważyć strefę cron joba.
- **O-12b-4:** powiadomienia nie mają retencji czasowej (tylko limit przeczytanych na użytkownika w jobie zestawień), szablony e-mail są tylko po polsku bez i18n, a zmiana terminu po wysłaniu przypomnienia zostawia stare powiadomienia; ekran skrzynki bez stronicowania (kursor `przed` jest w API).
- **O-12b-5:** progi przypomnień o terminach firmy (7 i 1 dzień) są w konfiguracji serwera, nie w ustawieniach firmy ani źródła.
- ~~**O-12b-6:** wpłata VAT nie jest rozpoznawana~~ — zrobione w 08d (ADR-116).
- **O-12b-7:** widok kalendarza jest własnym ekranem, nie listą z metadanych — brak edytora układu; nazwy źródła „Własne” i tytuł przypomnienia tylko po polsku.
- **O-09c-1:** symulator nie sprawdza prawa do ryczałtu (wyłączenia z art. 8, usługi dla byłego pracodawcy, limit przychodu z poprzedniego roku) — tylko ostrzega; nie podpowiada stawki z PKD.
- **O-09c-2:** pominięta stawka 2% (art. 6 ust. 1d). Stawki dla podmiotów powiązanych od 2027 r.: zrobione w 16c (ADR-107).
- **O-09c-3:** wynik nie podaje wersji użytych reguł; strat i odliczeń nie podpowiada z zapisów firmy, a limit odliczenia straty i to, które odliczenia przysługują przy danej formie, sprawdza użytkownik.
- **O-09c-4:** ekran wyników i lista scenariuszy nie mają edytora układu (układ ma tylko formularz założeń).
- **O-09c-5:** wspólne rozliczenie z małżonkiem, inne dochody i danina solidarnościowa są poza symulacją.
- **O-API-1:** do poprawki z 2026-12-23 (ADR-084) zapis pól „decimal” z ekranu (np. stopa wypadkowa ZUS, procenty kategorii kosztów, stawki amortyzacji) wysyłał liczby JSON, które API odrzuca (400) — sprawdzić te ekrany w e2e.
## Luki etapu 11b-core — import wyciągów (2026-12-12)

- **O-11b-1:** (zrobione w 11b-2) usunięcie rachunku firmy, który ma importy, nie jest blokowane (brak FK w bazie ani strażnika w module firmy) — dodać zapytanie o istnienie importów i odmowę usunięcia.
- **O-11b-2:** równoległe, nakładające się importy tego samego rachunku mogą trafić na naruszenie unikalnego indeksu hashy — mapować na 409 z ponowieniem albo blokada doradcza per rachunek.
- **O-11b-3:** indeks wystąpienia w hashu transakcji jest niedoskonały, gdy granica okresu rozdziela identyczne transakcje tego samego dnia (możliwy fałszywy duplikat lub dubel).
- **O-11b-4:** plik źródłowy nie jest archiwizowany jako załącznik dla camt.053 (XML) i plików nie-UTF-8, gdy `Zalaczniki:DozwoloneTypy` ich nie dopuszcza — dodać typy per właściciel (`wyciag`) w konfiguracji załączników.
- **O-11b-5:** puste wyciągi (bez transakcji) są odrzucane; brak `Idempotency-Key` (deduplikacja po SHA-256); import tylko pojedynczego rachunku i waluty na plik (camt z wieloma `Stmt` — tylko pierwszy/zgodny).
- **O-11b-6:** (parowanie zrobione w 11b-2; paczki i pola własne zostają) parowanie (`IMatchingRule`, `Dopasowanie`, powiązanie płatności ZUS/podatków, akceptacja i ręczne dopasowanie) = 11b-2; Elixir-O i paczki przelewów = 11c. Pola własne (host) dla transakcji i importów nie zostały podpięte.
- **O-11b-7:** V-19 — warianty MT940 (pole 86) i camt.053 poszczególnych banków niezweryfikowane na realnych wyciągach; profile CSV głównych banków jako dane (Q-04) do dodania po dostarczeniu próbek.
- **O-11b-8:** trasy profili to `/api/v1/wyciagi/profile-csv` (nie `/profile-csv` z PLAN), a filtry dat to `dataOd`/`dataDo` — odchylenia do akceptacji z ADR-056.
- **O-38-1:** zmiany ról wewnątrz biura (samo-wyniesienie, ostatni właściciel, eskalacja zaproszeń) chronione tylko w aplikacji; rozważyć trigger porównujący OLD/NEW na `biuro_czlonkowie`.
- **O-38-2:** właściciel firmy będący operatorem tego samego biura nie może podpisać zgody klienta (guard konfliktu interesów) — doprecyzować UX/drugi właściciel.
- **O-38-3:** operator w wielu biurach: id biura w audycie dostępu pochodnego brane z powiązania; wymagana pełna weryfikacja przy wielu biurach równolegle.
- **O-38-4:** wydajność dostępu pochodnego (kilka zapytań na żądanie, bez cache) i dodatkowe zapytanie `app.current_biura` przy otwarciu połączenia — zmierzyć przy większych biurach; ewentualny krótki cache z unieważnieniem zdarzeniem.
- **O-38-5:** e2e Playwright dla ekranów biura i limity per biuro (liczba klientów/operatorów) nie wdrożone; limit tylko 5 biur na konto.
- **O-38-6:** portal klienta (etap 18) powinien wykorzystać rolę `Klient`; zaproszenia klienta zewnętrznego korzystają z istniejącego przepływu zaproszeń firmy (e-mail bez dedykowanego szablonu).

- **O-29-1:** kompensacja agenta nie wykrywa dryfu (zmiana zasobu przez kogoś innego po kroku agenta); kompensatory tylko dla kontrahentów (POST/PUT/przywróć/rachunki) — kolejne moduły = nowe klasy `IAgentCompensator`; kroki bez kompensatora raportowane jako „nie cofnięto”.
- **O-29-2:** wykonanie planu jest synchroniczne w żądaniu (z limitem czasu); SSE/strumieniowanie i wykonanie w tle (job) dla długich planów; automatyczne cofanie bardzo starych sesji `OczekujePotwierdzenia` (dziś wymagają decyzji człowieka).
- **O-29-3:** brak testów kontraktowych adapterów Ollama/Anthropic na realnych modelach (testy używają `ILlmClient` sztucznego); ocena jakości planów różnych modeli i dobór domyślnego; scenariusz izolacji agenta w Security.Tests (fabryka z `Agent:Enabled=true`) zamiast wyjątków z odwołaniem do AgentTests.
- **O-29-4:** uprawnienie `agent.uzywaj` nie jest w `docs/PERMISSIONS.md` rdzenia (moduł jest osobnym assembly); wzorzec jak dla pluginów.
- **O-30-1 (V-12/V-30, blokujące 05b/11a):** który dzień kursu NBP stosować w VAT i PIT (art. 31a ustawy o VAT, art. 11a/24c ustawy o PIT) oraz różnice kursowe — niezweryfikowane; `GET /api/v1/kursy-walut` zwraca wyłącznie surowy „ostatni kurs przed dniem”. Po weryfikacji dostarczyć jako dane z datą obowiązywania.
- **O-30-2:** istnienie kodów PKWiU/CN nie jest weryfikowane (tylko kształt); stawka VAT pozycji katalogu zależy od weryfikacji reguły `vat.stawki` (V-07) — do tego czasu w produkcji 422 `regula.niezweryfikowana`.
- **O-30-3:** niedostępność źródła NBP to 422 `kursy.zrodlo_niedostepne` (brak 503 w `ErrorType`); rozważyć dodanie typu błędu. Konfiguracja `KursyWalut:*` (BaseUrl, timeouty, retry, wyłącznik, prefetch) wymaga przeglądu wartości domyślnych.
- **O-30-4:** `[AllowApiKey]` dla katalogu i kursów (odczyt i zapis) przyjęte spójnie z ADR-058 — do potwierdzenia właściciela.
- **O-30-5:** ~~katalog nie jest jeszcze powiązany z fakturami~~ — zrobione w 05e (ADR-100). Zostaje: brak cen wielowalutowych/cenników, zdjęcia tylko jako załączniki.
- **O-35-1:** układ osobisty wymaga `uklady.preferencje`, więc role Viewer/Auditor nie mogą personalizować widoku — do decyzji właściciela, czy nadać im to uprawnienie.
- **O-35-2:** `polozenie` etykiety (góra/lewo/prawo/dół) jest zapisywane i walidowane, ale `mat-form-field` renderuje etykietę zawsze nad polem; efekt wizualny po wprowadzeniu własnego komponentu pola.
- **O-35-3:** edytor podpięty do kontrahentów (formularz, lista) i firmy; listy wyciągów i formularz parametrów raportów nie mają jeszcze endpointów metadanych, a katalog nie jest w tej bazie — dodać `IUkladZasob` wraz z ich metadanymi (nowe pliki, bez zmian rdzenia).
- **O-35-4:** układy nie są buforowane po stronie klienta (jedno zapytanie metadanych na ekran); cache i unieważnianie po zapisie do rozważenia przy większej liczbie zasobów.
- **O-35-5:** brak testu e2e Playwright dla edytora (przeciąganie myszą); logika i klawiatura pokryte Vitest, a przeciąganie CDK — ręcznie.
## Luki etapu 17a — OCR (2026-12-12)

- **O-17a-1:** skan w PDF (bez warstwy tekstowej) nie jest rasteryzowany — dodać `IPdfRasterizer` (licencja permisywna, np. PDFium przez wrapper) i podać obrazy silnikowi `tesseract`; do tego czasu użytkownik wgrywa PNG/JPEG.
- **O-17a-2:** brak `ILlmClient` — ekstraktor LLM (`IDocumentExtractor`) po powstaniu portu; wyjście tylko JSON walidowany schematem, treść dokumentu jako dane niezaufane.
- **O-17a-3:** ekstraktor regułowy obsługuje typowe faktury PL w jednej walucie bez pozycji; brak pozycji faktury, korekt, faktur zagranicznych (numery VAT UE), rozbicia stawek VAT.
- **O-17a-4:** akceptacja zapisuje szkic JSON, ale nie tworzy dokumentu (czeka na 05c) ani rachunku kontrahenta z IBAN.
- **O-17a-5:** retencja czyści wynik zadania, lecz nie usuwa wiersza (rola aplikacji nie ma DELETE); fizyczne czyszczenie razem z O-13a-1.
- **O-17a-6:** brak pozycji w nawigacji SPA i rozpoznawania możliwości (`/ocr/mozliwosci`) przed pokazaniem przycisku „Odczytaj dane”; przy wyłączonym module użytkownik widzi komunikat błędu.

### Wymiana danych (13c-core, ADR-061)
- **O-13c-1:** encje wymiany są dla kontrahentów, środków trwałych (10a-4) oraz towarów i usług (13c-2). Dokumenty sprzedaży i zakupu oraz wpisy KPiR dochodzą jako nowe klasy `IExchangeEntity` (dokumenty wymagają osobnej decyzji o mapowaniu pozycji).
- **O-13c-2:** brak wbudowanych profili mapowań konkretnych programów — wymagałyby zweryfikowanych opisów formatów (Q-12); użytkownik zapisuje własne profile.
- **O-13c-3:** import jest bezstanowy (plik przesyłany przy każdym kroku); przy dużych plikach rozważyć sesję importu z załącznikiem (wspólne z `IImportTarget` z 07a).
- **O-13c-4:** import wykonuje się synchronicznie w żądaniu (limit `MaksWierszy`); duże importy asynchroniczne — do rozważenia.
- **O-13c-5:** XLSX: brak obsługi zapisu stylów/formuł i wielu arkuszy w eksporcie (jeden arkusz); odczyt tylko wartości zbuforowanych.
- **O-13c-6:** adres kontrahenta z pliku musi być kompletny (reguła domeny); dla niepełnych adresów rozważyć import do notatek lub osobną regułę.
## Luki etapu 39a — tłumaczenia backendu (2026-12-13)

- **O-39a-1:** 67 kodów błędów z interpolowanym/dynamicznym tekstem nie ma jeszcze wpisów w katalogu pl (`docs/i18n/niezmigrowane.txt`); migrować moduł po module (`.WithArgs`), potem en dla pozostałych modułów (raport: `scripts/i18n-report.sh`, 126 kluczy bez en).
- **O-39a-2:** etap 39b (frontend): przełącznik języka czytający `/api/v1/tlumaczenia/jezyki`, wysyłanie `Accept-Language`, zapis preferencji (`PUT .../ustawienia/uzytkownik`), katalogi SPA, edytor nadpisań i wartości wielojęzycznych (`LocalizedText`) w formularzach pól własnych/akcji.
- **O-39a-3:** nazwy ról (`RolaDto`) nie są jeszcze tłumaczone (klucze `role.*` istnieją); język firmy ma własną tabelę (`tlumaczenia_jezyk_firmy`) zamiast kolumny w `Firma`.
- **O-39a-4:** język e-maila = język żądania, które go wywołało (zdarzenie niesie `Jezyk`); brak języka odbiorcy z jego konta dla jobów/powiadomień kalendarza, PDF-y/raporty bez tłumaczenia.
- **O-39a-5:** nadpisania `validation.*` nie obejmują domyślnych komunikatów FluentValidation; dynamiczne komunikaty wartości pól własnych nieprzetłumaczone.
- **O-39a-6:** reguły liczby mnogiej CLDR tylko dla wymienionych w ADR-064 języków (inne dostają `other`); weryfikacja z danymi CLDR (V-39a-1).
- O-39a-7: kody błędów agent.*, katalog.*, ocr.*, wymiana.*, uklady.* (132) dopisane do docs/i18n/niezmigrowane.txt po scaleniu równoległych etapów — do migracji do katalogów pl/en.

## Luki etapu 31 — e2e i dopracowanie ekranów (2026-12-13)

- **O-31-1:** job `e2e` w CI (compose + Mailpit) niezweryfikowany — brak Dockera przy pisaniu; lokalny odpowiednik: `scripts/e2e-local.sh` (docs/E2E.md).
- **O-31-2:** API raportów nie wystawia typów kolumn pól własnych (`pole.*`) — SPA formatuje je heurystycznie (kwota+waluta, data ISO); docelowo typ w metadanych kolumny.
- **O-31-3:** pola daty w formularzach to tekst ISO (RRRR-MM-DD), brak polskiego pickera/maski; treść powiadomień z kalendarza zawiera datę ISO (tekst z serwera).
- **O-31-4:** `AdresDto.Kraj` jest wymagany, a formularz kontrahenta ma osobne pole `kraj` — SPA kopiuje wartość; rozważyć kraj opcjonalny z domyślnym PL po stronie serwera.
- **O-31-5:** brak e2e dla przepływów z MFA (TOTP/WebAuthn), zaproszeń do firmy i biura rachunkowego oraz przełączania języka (etap 39b).
- **O-39b-1:** po 39b-część: migracja tekstów SPA z `i18n` Angulara na klucze katalogu (`tlumacz`), edytor nadpisań firmy, wartości wielojęzyczne (`LocalizedText`) w formularzach pól własnych/akcji, e2e przełączania języka, język firmy/dokumentu niezależny od użytkownika w UI.

## Luki etapu 07a-0 — wzór KPiR jako dane (2026-12-15)

- **O-07a0-1** Wzór „2019” (rok 2025) nie ma mapowania na JPK_PKPIR — za lata do 2025 nie przewidujemy wysyłki e-KPiR (obowiązek od 2026/2027); jeśli urząd zażąda JPK_PKPIR za 2025, trzeba ustalić, czy stosuje się strukturę (3) z mapowaniem 17→19 kolumn.
- **O-07a0-2** Załącznik rolniczy (wzór dla podatników prowadzących działy specjalne produkcji rolnej) nie jest modelowany; pola `Rolnik_PIT` w JPK pomijane zgodnie z broszurą KAS.
- **O-07a0-3** Etykiety angielskie pól wzoru i słowników są robocze (`needsTranslation`) — do weryfikacji przez tłumacza, nie mają mocy prawnej.
- **O-07a0-4** Słowniki obowiązują od 2026-01-01; dla 2025 (rozporządzenie 2019) nie zostały wprowadzone — `/kpir/slowniki` za 2025 zwraca 404. Uzupełnić, jeśli będzie potrzebna obsługa ksiąg za 2025 w systemie.
- **O-07a0-5** Wzór i słowniki są danymi globalnymi (bez nadpisań per firma) — pola własne/kolumny dodatkowe zapisu (np. „kolumna wolna” z opisem) do zaprojektowania w 07a-1 jako konfiguracja firmy.

## Luki etapu 07a-1a — rdzeń księgi KPiR (2026-12-15)

- **O-07a1-1** ~~Etap **07a-1b**: ekran księgi w SPA~~ **ZROBIONE (2026-12-16, etap 07a-1b)**: ekran księgi w SPA — lista i formularz zapisu z metadanych (`IUkladZasob` + `<mkp-dostosuj-widok>`), bufor z księgowaniem zaznaczonych, korekta treści z historią wersji, storno, okresy, pozycja w nawigacji. Backend gotowy (`/api/v1/kpir/*`).
- **O-07a1-2** Bilans otwarcia / import zapisów z innego programu (przeniesione z 07a) — przez wymianę danych (13c, `IExchangeEntity`).
- **O-07a1-3** Otwarcie księgi (§ 19 rozporządzenia wg `docs/ANALIZA-KPIR-2026.md` §8) i kontrola daty zapisu względem daty założenia księgi — wymaga ustawienia „księga od” w osi ustawień firmy; zakres obowiązków z § 19 do potwierdzenia w tekście rozporządzenia przed implementacją.
- **O-07a1-4** Walidacja formatu numeru KSeF w polu dowodu (kol. 3 wzoru 2026) — do zrobienia z etapem KSeF (05a).
- **O-07a1-5** Retencja RODO danych osobowych kontrahentów w zapisach KPiR (kol. kontrahenta) — okres przechowywania ksiąg vs. prawo do usunięcia; do ujęcia w polityce retencji (ADR-051).
- **O-07a1-6** Polityka kluczy API: czy księgowanie (`kpir.ksieguj`) przez klucz API ma wymagać osobnej zgody właściciela (obecnie dozwolone jak bufor; korekty i okresy wyłączone).
- **O-07a1-7** Etykiety akcji zapisu (`edytuj`, `usun`, `zaksieguj`, `koryguj-tresci`, `storno`) i komunikat opisu storna („Storno zapisu Lp …”) bez kluczy tłumaczeń — przenieść do katalogu `kpir.*` (język dokumentu vs. język użytkownika). **Częściowo zrobione (07a-1b):** etykiety akcji i powód blokady to klucze `kpir.akcja.*` tłumaczone przez `TlumaczenieEtykietAkcji` (dotyczy każdego dostawcy akcji, który poda klucz); zostaje opis storna w domenie (`WpisKpir.Storno` — struktura zamiast zdania) oraz `ActionDescriptor` katalogu akcji.
- **O-07a1-8** Sumy i filtry po kwotach liczone z `jsonb` w pamięci — przy dużych księgach rozważyć indeksy funkcyjne lub materializację sum miesięcznych.
- **O-07a1-9** Kolumny dodatkowe/pola własne zapisu (O-07a0-5) — nadal otwarte; model `jsonb` je umożliwia, brakuje konfiguracji per firma.

## Luki etapu 07a-1b — ekran księgi KPiR w SPA (2026-12-16)

- **O-07a1-10** Metadane listy są pobierane raz dla wzoru obowiązującego dziś; po zmianie filtra „Rok” na rok z innym wzorem (np. 2025 vs. 2026) kolumny pozostają z bieżącego wzoru — lista powinna przeładować metadane z `naDzien` = 31 grudnia wybranego roku (wymaga zdarzenia zmiany filtra w `mkp-dynamic-list`). Układ kolumn (`kpir.lista`) jest jeden dla wszystkich wersji wzoru — zachowanie kluczy kolumn nieobecnych w starszym wzorze do zweryfikowania.
- **O-07a1-11** Lista nie ma sortowania ani eksportu (kolejność księgi: Lp, potem bufor); brak wydruku księgi (wzór graficzny) i JPK_PKPIR — etapy 07b/07c.
- **O-07a1-12** `KpirListMetadataProvider` korzysta ze scoped `KpirWzorKontekst` (ładowanego przez handler/zasób układu); plugin dokładający kolumny/pola musi wołać dostawcę po załadowaniu wzoru — brak przykładowego pluginu i testu rozszerzalności metadanych KPiR.
- **O-07a1-13** Formularz zapisu: pole „Kod kraju identyfikatora” jest zwykłym polem tekstowym (2 litery), bez listy krajów i bez wstępnego wypełnienia kontrahentem z katalogu (wybór kontrahenta → uzupełnienie kol. 4–5 — z etapem 07b); wielopolowa kolumna B+R bez specjalnego widżetu. Reguła „kolumna pusta gdy podano identyfikator” (`PustyGdyIdentyfikator`) jest egzekwowana tylko przez serwer (brak operatora „pusty” w warunkach `FieldCondition`).
- **O-07a1-14** Brak testów e2e (Playwright + axe) ekranów księgi na stacku — Docker niedostępny w sesji 07a-1b; ręczny przegląd a11y edytora układu dla `kpir.*` także niewykonany. Etykiety nawigacji (`Księga KPiR`, grupa `Księgowość`) są tekstem, nie kluczem `ui.nawigacja.*` (jak w pozostałych modułach).

## Luki etapu 07b-2 — spis z natury, dochód roczny, zamknięcie roku (2026-12-16)

- **P-07** (do właściciela/doradcy): rozporządzenie (§ 22 ust. 6) wymaga wpisania wartości spisu do księgi, ale nie wskazuje kolumny. Przyjęto kolumnę wolną wzoru (kol. 17 od 2026; kol. 15 do 2025) jako zapis zbiorczy poza sumami kol. 9–16 — potwierdzić zwyczajową praktykę i ewentualnie zmienić pole docelowe w danych.
- **P-08** (do doradcy): czy spis „miesięczny” lub „zarządzony przez naczelnika US” (§ 20 ust. 3) ma wpływać na dochód roczny (obecnie: remanent roczny to wyłącznie spisy „koniec roku”/„początek roku”/„rozpoczęcie działalności”/„likwidacja”; objaśnienie 23 mówi o stosowaniu sposobu z obj. 22 także dla takich spisów).
- **O-07b2-1** Brak ekranu SPA dla spisu z natury, dochodu rocznego i zamknięcia roku (formularz spisu z metadanych + `IUkladZasob` + edytor układu — wymóg „done” dla UI; wydruk księgi ma tylko wynik raportu). API i raporty gotowe. _Adnotacja: ekran SPA zrobiony w 07a-1c (prosty ekran, bez metadanych — luki w O-07a1c-*)._
- **O-07b2-2** Wydruk księgi i spisu: brak PDF graficznego wg wzoru (orientacja pozioma, nagłówki grup kolumn, podpisy); jest wynik tabelaryczny raportu + CSV/XLSX. „Suma strony” liczona po stałej liczbie wierszy (`wierszeNaStronie`), nie po geometrii wydruku.
- **O-07b2-3** Pomniejszenia z § 22 ust. 5 (art. 22p i nieuregulowane koszty z art. 22 ust. 4a/4b) podaje użytkownik — automat z rozrachunków (etap 11a) i wykrywanie 22p po wejściu 11a.
- **O-07b2-4** Zamknięcie roku nie zapisuje migawki wyniku (dochód, remanenty, kto/kiedy) w osobnej tabeli `kpir_lata`; wynik wylicza się na żądanie, a audyt zapisuje samo zamknięcie. Brak „otwarcia roku” jako jednej operacji (odblokowanie miesięcy po kolei).
- **O-07b2-5** Brak kontroli zamknięcia miesiąca z listą kontroli (`IKontrolaZamknieciaOkresu` z PLAN 07b: dokumenty niezaksięgowane, ciągłość Lp, KSeF) — zależy od faktur/KSeF (05a-2, 06c); metody ujęcia kosztów i uznawalność kosztów (PLAN 07b) nie należą do 07b-2.
- **O-07b2-6** Import pozycji spisu z CSV (`PozycjeSpisuZNaturyImportTarget` jako `IImportTarget`), wyjątki § 21 ust. 2 pkt 1–3 (księgarnie, kantor, rolnictwo) i wycena wartości dewizowych (§ 22 ust. 2) poza zakresem; korekta zatwierdzonego i wpisanego spisu = otwarcie dopiero po storno zapisu (brak wiązania „nowy spis z odwołaniem”).
- **O-07b2-7** Spis „początek roku” i „koniec roku” poprzedniego roku nie są sprawdzane pod kątem daty (1.01 / 31.12) — przyczyna jest etykietą, a o roku decyduje data spisu; ostrzeżenie o niezgodności daty z przyczyną do dodania.
- **O-07b2-8** Wynagrodzenia w naturze ujęte w innych kolumnach (obj. 22 pkt 2b) podawane są parametrem zapytania/zamknięcia, bez trwałego zapisu per rok.

## Luki etapu 07c — JPK_PKPIR (3) (2026-12-16)

- **P-04 (wdrożenie robocze)** Pola `K_3A`, `K_5A`, `K_5B` bez wartości w księdze są uzupełniane „Nie dotyczy” z reguły `kpir.jpk_pkpir` (brak odpowiedzi KAS), z ostrzeżeniem przy każdym pliku. Do potwierdzenia przez KAS/doradcę; zmiana wartości = nowy rekord reguły, bez kodu.
- **P-09** (do doradcy): które spisy z natury ujmować w `PKPIRSpis` („spisy sporządzone w ciągu roku podatkowego”) — przyjęto wszystkie zatwierdzone z datą w okresie poza „początek roku”/„koniec roku” (reguła `przyczynySpisowWCiaguRoku`); spis „rozpoczęcie działalności” i „likwidacja” jest więc także w P_1/P_2 i w `PKPIRSpis`.
- **P-10** (do doradcy): `PKPIRInfo` (P_1–P_4) dla pliku „na żądanie” z okresu niepełnego — przyjęto wyliczenie z zapisów okresu (remanent początkowy tylko od 1.01, końcowy tylko do 31.12) z ostrzeżeniem; okres musi mieścić się w jednym roku kalendarzowym; cel 0 nie wymaga zamkniętych miesięcy (ostrzeżenie).
- **P-11** (do KAS): JPK_PKPIR za okres bez zapisów — schemat wymaga `LiczbaWierszy` > 0, więc generator zwraca błąd `kpir.jpk_pusta_ksiega`; brak oficjalnej instrukcji dla pustej księgi.
- **O-07c-1** Dane podatnika do nagłówka (imię, nazwisko, data urodzenia, kod urzędu skarbowego, metoda kasowa PIT) nie są w profilu firmy — podaje je wywołujący przy każdym generowaniu; docelowo pola profilu firmy (z historią) i obsługa spółek (`OsobaNiefizyczna`, wspólnicy). **ZROBIONE (07c-2, ADR-071)** dla osoby fizycznej: dane w profilu firmy (szyfrowane, kod urzędu z historią); spółki — O-07c2-1.
- **O-07c-2** Brak ekranu SPA: generowanie (wybór roku/okresu, dane podatnika), lista plików, podgląd ostrzeżeń i błędów XSD, pobranie, zatwierdzenie, oznaczenie wysłania (formularz z metadanych + `IUkladZasob` + edytor układu); brak akcji/przycisków w `_actions` dla `PlikJpk`. _Adnotacja: ekran SPA zrobiony w 07a-1c (prosty ekran, bez metadanych — luki w O-07a1c-*)._
- **O-07c-3** Treść pliku w kolumnie `text` tabeli `pliki_jpk`; przy dużych księgach rozważyć `IFileStorage` (szyfrowanie DEK, ADR-045) z zachowaniem skrótu i niemutowalności.
- **O-07c-4** Ostrzeżenia zapisane w pliku są migawką tekstu w języku generującego, a nie kodami z argumentami (nie przetłumaczą się przy zmianie języka).
- **O-07c-5** Brak walidacji biznesowej wartości KSeF/NIP kontrahenta względem rejestrów i kontroli ciągłości Lp przed generacją (wystarczy zgodność z XSD); `K_9A`/`K_14A`/`Rolnik_PIT` zawsze puste.
- **O-07c-6** Brak wysyłki do MF, UPO i statusów (etap 07d); `PlikJpkWyslany` nie ma konsumenta poza blokadą księgi; powiadomienie/termin 30.04 w kalendarzu (12b) — dodać po weryfikacji V-15.
- **O-07c-7** Korekta (cel 2) generuje plik z aktualnej księgi, ale nie wiąże go z korygowanym plikiem ani nie wymusza odblokowania/ponownego zamknięcia miesięcy po zmianie księgi.

## Luki etapu 07a-1c — ekrany SPA spisu, roku i JPK_PKPIR (2026-12-17)

- **O-07a1c-1** Ekrany `/kpir/spisy`, `/kpir/spisy/:id`, `/kpir/rok`, `/kpir/jpk` są ręcznie zbudowane (klient `SpisyService`/`JpkService` jak `KpirService`), bo backend nie wystawia dla spisu, pliku JPK ani generowania metadanych UI (`metadane-formularza/-listy`) ani zasobów `IUkladZasob`; wymóg „edytor układu na każdym ekranie” niespełniony do czasu dodania metadanych (spis: nagłówek + pozycje jako pole zagnieżdżone; plik JPK: lista; generowanie: formularz) i `<mkp-dostosuj-widok>`. Brak też `_actions` dla spisu/`PlikJpk` (przyciski zakodowane w komponentach). _Adnotacja 07a-1e (SPA): **zamknięte** dla spisów i JPK — `/kpir/spisy` i lista plików JPK przez `mkp-dynamic-list` (zasoby `kpir.spisy.lista`, `kpir.jpk.lista`; `DynamicList` przyjmuje też odpowiedź-tablicę bez paginacji), formularz spisu przez `mkp-dynamic-form` (nagłówek `kpir.spis.formularz` + powtarzalne pozycje `kpir.spis.pozycja` w trybie `tylkoPola`/`zbierz()`; błędy serwera `pozycje[i].pole` trafiają do właściwej pozycji), generowanie JPK przez `mkp-dynamic-form` (`kpir.jpk.generowanie`), każdy z `<mkp-dostosuj-widok>`; przyciski spisu i pliku JPK z `GET …/{id}/akcje` (nowy ekran `/kpir/jpk/:id`; akcje wymagające danych — daty zatwierdzenia spisu, data wysłania JPK, pobranie pliku — obsługuje ekran, pozostałe/własne `_actions` renderuje `mkp-action-bar`). **Zostało:** `/kpir/rok` (dochód roczny, zamknięcie roku) nadal ręczny — brak metadanych i `IUkladZasob` w backendzie; kolumny `status`/`celZlozenia` list pokazują surowe wartości (metadane kolumn nie mają opcji/etykiet wartości — dodać opcje do `ColumnMetadata` lub filtr enum z opcjami); szczegóły pliku JPK to statyczna lista `dl` z etykietami i18n (brak metadanych formularza/widoku `PlikJpk`); akcja `edytuj` spisu steruje tylko przyciskiem zapisu (PUT wysyła formularz, nie `href` akcji)._ _Adnotacja 07a-1f: **ZROBIONE** `/kpir/rok` — metadane `GET kpir/rok/metadane-zamkniecia` (zasób `kpir.rok.zamkniecie`: rok, wynagrodzenia w naturze, „bez spisu”; edytowalność „bez spisu” = `kpir.okresy`, SPA pokazuje „Zamknij rok” tylko wtedy) i `GET kpir/rok/metadane-dochodu` (zasób `kpir.rok.dochod`, formularz tylko do odczytu `DochodRocznyKpirDto`, remanenty jako `remanent*.wartosc`); ekran przez `mkp-dynamic-form` + `<mkp-dostosuj-widok>`. **ZROBIONE** surowe wartości enum — `ColumnMetadata.Options` (tłumaczone jak opcje pól), opcje kolumn `status` KPiR/spisów/JPK i `celZlozenia`; `mkp-dynamic-list` wyświetla etykietę opcji kolumny (fallback: opcje filtra). Pozostałe punkty (szczegóły pliku JPK, `edytuj` spisu) — bez zmian; nowe luki w O-07a1f-*._
- **O-07a1c-2** Brak endpointu słownika przyczyn spisu (§ 20) — SPA ma listę kodów w `PRZYCZYNY_SPISU` z etykietami w katalogu SPA; przyczyny są danymi reguł, więc nowy wpis wymaga dziś zmiany w SPA. Dodać `GET kpir/spisy/przyczyny` (analogicznie do `metody-wyceny`). _Adnotacja 07a-1e: **zamknięte** — `PRZYCZYNY_SPISU` i etykiety przyczyn usunięte z SPA; przyczyny i metody wyceny pochodzą z opcji metadanych formularza spisu (słowniki reguł na dzień spisu, etykiety tłumaczone przez serwer); `SpisyService.przyczyny()` opakowuje `GET kpir/spisy/przyczyny` dla innych ekranów._
- **O-07a1c-3** Klient API nie jest generowany: `docs/api/openapi-v1.json` nie zawiera tras `kpir/spisy*`, `kpir/jpk*`, `kpir/dochod`, `kpir/lata/*` — po odświeżeniu specyfikacji zastąpić ręczne serwisy klientem generowanym. _Adnotacja 07a-1e: `npm run api:generate` działa — klient `src/app/api/generated/api-client.ts` odświeżony i obejmuje trasy spisów, JPK, metadanych i `/akcje`. **Zostało:** ekrany dalej używają ręcznych serwisów (`SpisyService`/`JpkService`), bo żaden ekran SPA nie korzysta jeszcze z klienta generowanego (NSwag generuje `Observable<void>` dla części tras bez typów odpowiedzi w snapshocie), a ekrany metadanych i tak wołają `HttpClient` po URL-ach z metadanych — przejście na klienta generowanego to osobna decyzja dla całego SPA._
- **O-07a1c-4** Ostrzeżenia JPK pokazywane są jako zapisany tekst (O-07c-4), a błędy XSD z walidacji bez tłumaczenia (komunikaty parsera XSD po angielsku); dane podatnika trzeba wpisywać przy każdym generowaniu (O-07c-1) — SPA nie zapamiętuje ich nawet lokalnie. *(07c-2: dane podatnika z profilu firmy — część o wpisywaniu danych rozwiązana.)*
- **O-07a1c-5** Brak testów e2e (Playwright + axe) i ręcznego przeglądu a11y nowych ekranów; formularz pozycji spisu to powtarzalne pola `fieldset` (bez tabeli edycyjnej/importu CSV — O-07b2-6); brak podglądu/wydruku spisu i księgi w SPA (raporty 12a).
- **O-07a1c-6** Ekrany nie są podpięte do menu głównego (menu pochodzi z backendu `IMenuProvider`): dostęp przez przyciski w widoku księgi; dodać pozycje menu „Spisy z natury”/„JPK_PKPIR” w backendzie (`KpirMetadata.cs`). _Adnotacja 07a-1e: menu z backendu ma pozycje `/kpir/spisy`, `/kpir/rok`, `/kpir/jpk` (07a-1d); SPA ma trasy dla wszystkich trzech oraz nową `/kpir/jpk/:id` (ekran pliku, wejście z listy). Część SPA zamknięta._
- **O-07a1f-1** `/kpir/rok`: wynik dochodu to formularz tylko do odczytu — źródła remanentów (`spisId`, przyczyna, data spisu z `ZrodloRemanentu`) i wskaźnik kosztów ubocznych z `GET kpir/wskaznik-kosztow-ubocznych` (z `doMiesiaca`) nie są pokazywane; lista okresów po zamknięciu roku to prosta lista `ul` (bez metadanych listy/układu). Etykiety pól „Brak spisu…” są flagami boolean (ostrzeżenia tekstowe nadal z `ostrzezeniaDochodu` w SPA).
- **O-07a1f-2** Opcje kolumn enum są statyczne w dostawcach metadanych (`KpirMetadata`, `SpisZNaturyMetadata`, `JpkPkpirMetadata`): nowy status w domenie wymaga dopisania opcji i kluczy tłumaczeń; rozważyć wspólny helper `EnumOptions<T>(prefiksKlucza)` i test spójności opcji z wartościami enumów. Kolumna `rodzaj` listy JPK nadal surowa (kod systemowy).
- **O-07a1f-3** Edytor układu formularza `kpir.rok.zamkniecie` pozwala ukryć opcjonalne „wynagrodzenia w naturze” i „bez spisu” — ukrycie „bez spisu” ukrywa możliwość zamknięcia bez spisu (zamknięcie wtedy zawsze `bezSpisu=false`); rozważyć oznaczenie pola jako nieukrywalnego.

## Luki etapu 28f — słowniki własne (2026-12-17, ADR-068)

- **O-28f-1:** walidacja opcji pola `slownik` przy tworzeniu definicji sprawdza tylko format kodu (walidacja opcji typów jest synchroniczna); nieistniejący słownik wychodzi dopiero przy zapisie wartości. Do rozważenia asynchroniczna walidacja opcji w kontrakcie `IFieldType`.
- **O-28f-2:** endpoint pozycji wymaga `slowniki.odczyt` — rola Klient (ograniczony wgląd) i inne role bez tego uprawnienia nie zobaczą opcji pola `slownik` w formularzu. Do decyzji: osobne uprawnienie „lista wyboru” albo dostęp pochodny z uprawnienia encji.
- **O-28f-3:** wygenerowany klient NSwag w SPA nie jest odświeżony o trasy `/slowniki*` (ręczny `SlownikiApi`); odświeżyć `npm run api:generate` przy najbliższej regeneracji.
- **O-28f-4:** brak `[AllowApiKey]` i narzędzi MCP dla słowników (tylko człowiek) — do decyzji, czy odczyt pozycji udostępnić kluczom API/agentowi.
- **O-28f-5:** edytor pozycji w SPA to ręczna tabela (nie z metadanych), więc nie ma edytora układu; tłumaczenia nazwy/etykiet edytowane listą `język → tekst` bez podpowiedzi języków firmy.
- **O-28f-6:** brak adopcji słowników przez inne moduły (np. kategorie kosztów w KPiR, statusy kontrahentów) i brak przykładowego słownika wbudowanego w przykładowym pluginie; kod słownika `nowy` koliduje z trasą SPA `/ustawienia/slowniki/nowy`.
- **O-28f-7:** brak skryptu SQL migracji w `db/scripts` (katalog nie istnieje w repo; migracje EF stosuje migrator).

## Luki etapu 28g — dodatki z UI (2026-12-17, ADR-069)

- **O-28g-1:** własne komponenty web dodatku (Web Components / module federation z `plugins/{id}/wwwroot`) — wymaga CSP z nonce/hashami, SRI w manifeście, Shadow DOM, kontraktu z powłoką SPA i przeglądu bezpieczeństwa; v1 ma tylko listę i formularz z deklaracji.
- **O-28g-2:** ekrany dodatków v1 bez filtrów listy, akcji `_actions` (pasek akcji, akcje masowe), pól lookup/referencji, pól własnych na danych dodatku i sekcji/zakładek domyślnych z deklaracji (układ użytkownika działa); rozszerzyć `AddonScreen` (kontrakt 1.x, zgodnie wstecz).
- **O-28g-3:** magazyn danych dodatków: paginacja offsetowa (kursor = przesunięcie), brak indeksów i wyszukiwania po polach dokumentu (np. indeks GIN / wyrażeniowy deklarowany przez dodatek), brak limitu liczby rekordów na firmę; rozdział kolekcji po id dodatku nie jest granicą bezpieczeństwa (plugin = zaufany kod).
- **O-28g-4:** brak pozycji menu „Ustawienia → Dodatki” — kontekst UI nie zwraca flagi administratora instancji, a menu filtruje wyłącznie uprawnieniami firmy; dodać flagę `isInstanceAdmin` do `/me/kontekst` (ADR-044) i pozycję menu.
- **O-28g-5:** instalacja/aktualizacja dodatku przez UI (upload) świadomie poza zakresem (RCE po przejęciu konta administratora) — ewentualnie w przyszłości: pakiety podpisane kluczem zaufanego wydawcy + akceptacja na serwerze (dwa czynniki).
- **O-28g-6:** powód pominięcia pluginu i odrzucenia ekranu są tekstami polskimi z `PluginLoader`/`DodatkiRejestr` (widzi je tylko administrator) — przenieść na kody błędów z katalogu tłumaczeń.
- **O-28g-7:** wyjście budowania pluginu zawiera przechodnie DLL rdzenia (`MojeKpir.Domain`, `Infrastructure`, `Agent`, `Mcp`) — nieszkodliwe (ładowane z hosta), ale zbędne w paczce; dopracować referencje (`DisableTransitiveProjectReferences` / `Private=false` dla przechodnich).
- **O-28g-8:** deklaracja ekranów tylko w C#; rozważyć `ui.json` w katalogu pluginu jako drugie źródło rejestru (dodatki „bez kodu” dla prostych słowników/rejestrów).

## Luki etapu 07b-1 — ewidencje towarzyszące KPiR (2026-12-17, ADR-070)

- **P-12** (do weryfikacji źródła): metoda kasowa przed 2026 — reguła `kpir.metoda_kasowa` ma dane od 1.01.2026 (limit 2 000 000 zł, Dz.U. 2025 poz. 1858). Dla lat wcześniejszych limit 1 000 000 zł (brzmienie sprzed nowelizacji; wprowadzone Dz.U. 2024 poz. 1593 — data wejścia w życie i treść do weryfikacji w źródle). Bez rekordu: deklaracja metody kasowej na 2025 r. zwraca brak reguły, a faktury kasowe z 2025 r. nie mają wyliczonej daty przychodu (`terminPrzychodu = null`). **ZROBIONE (07c-2):** reguła `kpir.metoda_kasowa` 2025-01-01–2025-12-31 (limit 1 000 000 zł) z Dz.U. 2024 poz. 1593 (art. 14c wchodzi w życie 1.01.2025 — art. 7; zastosowanie do faktur wystawionych po 31.12.2024 — art. 5 ust. 1), źródło `docs/zrodla/pit/2026-12-17_zmiana-pit-metoda-kasowa-DU-2024-1593.pdf`, zweryfikowano 2026-12-17. Przed 2025 r. art. 14c nie istniał — brak reguły jest poprawny.
- ~~**P-13**~~ **ROZSTRZYGNIĘTE (decyzja właściciela 2026-12-17, etap 07c-2):** numeracja ciągła od początku roku (ADR-070). Pierwotnie (do doradcy): numeracja „liczby porządkowej wpisu” zestawienia sprzedaży (§ 17 ust. 1) — przyjęto Lp w obrębie ewidencji miesiąca (wg daty); czy wymagana jest numeracja ciągła od początku roku (zestawienie zakładane na 1 stycznia — § 19)?
- **P-14** (do doradcy): korekty raportów fiskalnych prowadzone w „odrębnych ewidencjach” (§ 12 ust. 4 pkt 1, np. ewidencja zwrotów i reklamacji z art. 111 ustawy o VAT) — przyjęto jeden rodzaj pozycji „korekta raportu fiskalnego” z danymi dowodu wewnętrznego (§ 12 ust. 5); czy dla odrębnych ewidencji potrzebny osobny rodzaj pozycji (nowy rekord danych)?
- **O-07b1-1** Rodzaje pozycji i metoda kasowa mają dane tylko od 2026 r. (rozporządzenie Dz.U. 2025 poz. 1299); dla 2020–2025 (Dz.U. 2019 poz. 2544, § 19–20 — inna konstrukcja „zestawienia sprzedaży” jako dziennego zestawienia faktur) brak rekordu — ewidencji za 2025 r. nie da się założyć.
- **O-07b1-2** § 13 (kwoty brutto z pomniejszeniem o VAT na koniec miesiąca) nieobsłużony — zależy od P-06; po rozstrzygnięciu: flaga rodzaju/ewidencji „brutto” i pozycja pomniejszenia o VAT należny.
- **O-07b1-3** § 12 ust. 3 (faktury do sprzedaży zaewidencjonowanej na kasie nie są wpisywane do księgi). Ewidencja faktur kasowych: od 11j przepisywanie z rozrachunków; przychód i koszt w dniu zapłaty: od 11k (ADR-122).
- **O-07b1-4** Brak kontroli terminów zapisów (§ 18 — raz dziennie; § 11 ust. 2–3 — do 20. dnia) jako ostrzeżeń i zadań kalendarza (12b); reguła `kpir.terminy_zapisow` istnieje.
- **O-07b1-5** Znacznik metody kasowej nie zasila jeszcze `Kasowy_PIT` w JPK_PKPIR (pole nadal podawane przy generowaniu — O-07c-1) ani dat w kol. 2 księgi; warunki z art. 14c ust. 4–6 (transakcje z przedsiębiorcami, podmioty powiązane, raje podatkowe, środki trwałe) nie są sprawdzane per faktura. **CZĘŚCIOWO ZROBIONE (07c-2):** `Kasowy_PIT` w JPK_PKPIR z ewidencji metody kasowej; daty kol. 2 i warunki ust. 4–6 — nadal otwarte.
- **O-07c2-1** Dane podatnika tylko dla osoby fizycznej (`OsobaFizyczna`); spółki cywilne/`OsobaNiefizyczna` i wspólnicy — nieobsługiwane.
- **O-07c2-2** Kod urzędu skarbowego w profilu jest polem tekstowym (4 cyfry); słownik US z XSD (`KodyUrzedowSkarbowych_v8-0E.xsd`) jako lookup w SPA i walidacja przy zapisie — do zrobienia (dziś niepoprawny kod wykrywa walidacja XSD przy generowaniu).
- **O-07c2-3** Właściwość urzędu w nagłówku JPK przyjęta jako kod obowiązujący w ostatnim dniu okresu pliku — do potwierdzenia z doradcą (zmiana miejsca zamieszkania w trakcie roku).
- **O-07b1-6** Brak wydruku zestawienia sprzedaży / ewidencji faktur kasowych jako raportu (`IReport`) i importu pozycji z CSV (`IImportTarget`) — do dodania jako nowe pliki.
- **O-07b1-7** Wpisana ewidencja jest niezmienialna, dopóki istnieje którykolwiek jej zapis w księdze; po zaksięgowaniu zapisów korekta wymaga storna (brak automatycznego storna „z ewidencji”).

## Luki etapu 10a — środki trwałe i WNiP (2026-12-17, ADR-072)

- **P-20** (do doradcy): wykaz stawek (zał. nr 1 do ustawy o PIT) posługuje się symbolami KŚT bez wskazania wersji klasyfikacji; przyjęto KŚT 2016 (Dz.U. 2016 poz. 1864) i dopasowanie prefiksem symbolu. Czy dla pozycji, których symbole zmieniły się między KŚT 2010 a 2016, potrzebne jest mapowanie?
- **P-21** (do doradcy): ulepszenie środka amortyzowanego degresywnie w trakcie roku — przyjęto zwiększenie podstawy (wartość netto) od miesiąca następnego po zwiększeniu w bieżącym roku; czy poprawne jest raczej uwzględnienie dopiero od następnego roku podatkowego?
- **P-22** (do doradcy): stawki indywidualne (art. 22j) — przyjęto oświadczenie „używany lub ulepszony” bez weryfikacji okresów wcześniejszego używania (art. 22j ust. 2–3) i bez wariantu z ust. 1 pkt 4 (40 lat minus lata używania).
- **P-23** (do weryfikacji źródła): reguły amortyzacji mają dane od 1.01.2026; brzmienie przepisów i limity de minimis dla lat 2020–2025 do wprowadzenia (kursy NBP i treść art. 22k z poprzednich lat).
- **O-10a-1** Zrobione w 10a-4: środek sprzed 2026 r. przyjmuje się ze stanem otwarcia (ADR-114). Bez niego nadal nie, bo brak reguł sprzed 2026 r. (P-23).
- **O-10a-2** Zrobione w 10a-4: import i eksport kart w wymianie danych (ADR-114). Automat odpisów i raporty ewidencji oraz planu (PDF, XLSX, CSV) zrobione w 10a-3.
- **O-10a-3** Niezamortyzowana wartość przy sprzedaży i likwidacji jest od 10a-2 kosztem w KPiR (ADR-111). Zostaje: powiązanie z fakturą zakupu i sprzedaży (05c) oraz automatyczna numeracja inwentarzowa. Strata w samochodzie droższym niż limit, darowizna i wkład niepieniężny wymagają ręcznego zapisu.
- **O-10a-4** Ulepszenie środka zamortyzowanego jednorazowo jest odrzucane (`st.zwiekszenie_jednorazowa`) — brak obsługi amortyzacji ulepszenia osobno.
- **O-10a-5** Nieobsłużone: art. 22f ust. 4 (częściowe używanie), art. 22h ust. 1 pkt 3 (środki sezonowe), art. 22i ust. 2 (warunki podwyższenia per współczynnik — sprawdzany tylko maks. 2,0), art. 22k ust. 2 (współczynnik 3,0 nie w regule), art. 22k ust. 9 i ust. 15 pkt 2 (łączna wartość zestawów), art. 22k ust. 14 (wpłaty na poczet), de minimis powyżej limitu (reszta liniowo), art. 22j ust. 4, 6, 7, art. 22m ust. 2, art. 22i ust. 9 (zmiana stawki od 2027).
- **O-10a-6** Test własności sum planu jest losowany w pętli (brak FsCheck w repo).
- **O-10a-7** Limit de minimis liczony z odpisów jednorazowych firmy w roku — bez pomocy de minimis spoza systemu (oświadczenie podatnika).

## Luki etapu 05a-2 — faktura sprzedaży VAT (2026-12-18, ADR-073)

- **V-07 / V-25 — zweryfikowane 2026-12-18 w zakresie ADR-073** (t.j. ustawy o VAT Dz.U. 2026 poz. 1263 + nowelizacje 1270, 1446, 1509, 1556): art. 106e ust. 1 pkt 1–15, 18a, 19, ust. 4–11; art. 106i ust. 1 i 7; stawki 23/8/5/0/zw (art. 41, 146ef); podstawy zwolnień (art. 43 ust. 1, 113 ust. 1 i 9); limit art. 113 ust. 1 (240 000 zł od 2026). **Otwarte z V-07:** proporcja limitu dla rozpoczynających (art. 113 ust. 9 — monitor w 08a), art. 113a (SME), odwrotne obciążenie, kasowy VAT, zał. nr 15 (MPP), stawki historyczne 2011–2023 (rekord `Niezweryfikowana`), limit 200 000 zł sprzed 2026. **Otwarte z V-25:** faktury korygujące (106j), zaliczkowe (106f), duplikaty, procedury marży (ust. 2–3), faktura uproszczona (ust. 5 pkt 3), wyjątki terminów (106i ust. 2–9), elementy FA(3)/KSeF.
- **V-05a2-1** Reguły `vat.zasady_faktury`, `vat.podstawy_zwolnien`, `vat.limit_zwolnienia_podmiotowego` mają dane od 2026-01-01 (brzmienie sprawdzone w t.j. 2026). Faktury z datą sprzedaży sprzed 2026 → `regula.brak_wartosci` — dodać rekordy historyczne po weryfikacji brzmienia na tamte daty.
- **P-15** (monitoring przepisu): art. 146ef ust. 1–2 — stawki 23%/8% obowiązują do końca roku wskazanego obwieszczeniem MF w M.P. (na 2026-12-18 brak obwieszczenia). Kto i jak monitoruje M.P. (zadanie kalendarza/OPERATIONS.md)? Do tego czasu `vat.stawki` od 2024-01-01 bez daty końca.
- **P-16** (do właściciela): nazwa statusu „Wystawiona” (zadanie) vs „Zatwierdzona” (PLAN 05a) — przyjęto „Wystawiona”; czy w 05b dochodzą statusy Zaksięgowana/Rozliczona/Anulowana jako osobne osie (księgowanie, płatność), czy jeden status?
- **O-05a2-1** Rejestr typów dokumentów — kontrakt minimalny (Kod, NazwaKlucz, Kierunek, Agregat, CzyKsef, CzyKsiegowany). Brakuje z PLAN 05a: `SeriaDomyslna`, `IDocumentValidator` (kontrola okresu zamkniętego KPiR), `IPostingRule` (kontrakt), pola/akcje per typ, test rozszerzalności `TEST-NOTA` w module przykładowym, typy definiowalne danymi (zasada modyfikowalności).
- **O-05a2-2** ~~Auto-księgowanie faktury do KPiR~~ **ZROBIONE (07a-2, ADR-074)**: konsument `FakturaWystawiona` → zapis roboczy w buforze; luki O-07a2-*.
- **O-05a2-3** Płatności: forma, rachunek firmy (migawka IBAN), `StatusPlatnosci`, `OznaczFaktureJakoZaplacona`, zdarzenie `DokumentZaplacony` — nie zrobione; jest tylko `terminPlatnosci`.
- **O-05a2-4** Art. 113a (zwolnienie SME w innym państwie UE) i numer identyfikacyjny z ust. 2 pkt 2 na fakturze (art. 106e ust. 1 pkt 25, 27) — nieobsługiwane.
- **O-05a2-5** Faktura uproszczona (art. 106e ust. 5 pkt 3 — do 450 zł/100 euro) — nieobsługiwana (dane nabywcy zawsze wymagane przy wystawieniu); rabaty/opusty (pkt 10) — brak osobnego pola (cena po rabacie), GTU/CN, uwagi o procedurach (samofakturowanie, OO, metoda kasowa — pkt 16–18) — 05b/05c.
- **O-05a2-6** Ostrzeżenia terminów (art. 106i) i progu MPP są informacyjne (kody tłumaczeń w `ostrzezenia`), bez blokady; wyjątki z art. 106i ust. 2–9 niemodelowane.
- **O-05a2-7** Lista faktur: wyszukiwanie tylko po numerze i uwagach (nabywca jest migawką JSONB — brak filtra po nazwie nabywcy poza `kontrahentId`); raport/wydruk PDF faktury (05d), eksport, import.
- **O-05a2-8** SPA: formularz pozycji to tabela pól z metadanych `polaPozycji` (układ pozycji zapisywany w zasobie `faktura.pozycja`); wyszukiwanie pozycji z katalogu (etap 33) — do zrobienia.

### Luki etapu 07a-2 (auto-księgowanie faktury sprzedaży do KPiR, ADR-074)

- **D-07a2-1** (do właściciela): faktura przy **metodzie kasowej** (art. 14c) jest pomijana (status `Pominiety`), przychód ma powstać przy uregulowaniu należności (ewidencja faktur kasowych 07b-1 / płatności O-05a2-3). Alternatywa: zapis roboczy bez kwoty albo ostrzeżenie w kalendarzu — wybrano pomijanie z śladem w rejestrze.
- **D-07a2-2** (do właściciela): **okres zamknięty** — odrzucenie z rejestrem i ręcznym ponowieniem (zamiast przesunięcia zapisu do kolejnego okresu, który zmieniałby datę zdarzenia). Czy zamknięcie okresu ma ostrzegać o odrzuconych auto-księgowaniach?
- **O-07a2-1** (faktury zakupu z kategoriami → kolumny: zrobione w 05c-1, ADR-078; korekty sprzedaży: 05b-1) Brak reguł dla: not, raportów fiskalnych, opisu dostawy z późniejszym dopięciem faktury (obj. 9 wzoru, ANALIZA §8); mapowanie pozycji/kategorii → kolumna kosztowa. Nowa reguła = nowa klasa `IPostingRule` + wpis danych `kpir.reguly_ksiegowania`.
- **O-07a2-2** `Faktura` nie ma numeru KSeF (06a) — `DokumentDoKsiegowania.NumerKsef` jest zawsze `null`; reguła obsługuje już pole `numer_ksef` wzoru 2026. Do potwierdzenia (obj. wzoru, P-04): czy przy fakturze z KSeF podawać wyłącznie numer KSeF (przyjęto), czy także numer dowodu (K_3A wymagany w JPK).
- ~~**O-07a2-3** Metoda kasowa pomijała wszystkie dokumenty roku i nie zapisywała przychodu przy zapłacie~~ — zrobione w 11k (ADR-122).
- ~~**O-11k-1** Dokumenty w walucie przy metodzie kasowej~~ — zrobione w 11m (ADR-122). Zostaje: zaliczka zapłacona po kursie faktycznym innym niż NBP nie daje różnicy kursowej.
- **O-11k-2** Przychód po 2 latach bez zapłaty zrobiony w 11l. Zostaje: przychód na dzień likwidacji działalności (art. 14c ust. 2 pkt 2) — program nie zna daty likwidacji; korekta faktury wystawiona po upływie 2 lat zmienia przychód z dnia ich upływu, a nie bieżący.
- **O-11k-3** Korekta zmieniająca samo netto (bez zmiany kwoty do zapłaty) po pełnej zapłacie nie zmienia zapisów z dnia zapłaty.
- **O-11k-4** Koszty, które przy metodzie kasowej dotyczą środków trwałych (art. 22 ust. 4a wyłącza odpisy amortyzacyjne), i zakupy bez rozrachunku trzeba sprawdzić ręcznie.
- **O-07a2-4** Data przychodu: tylko art. 14 ust. 1c (najwcześniejsza z daty sprzedaży i wystawienia). Nieobsłużone: usługi rozliczane okresowo i ciągłe (ust. 1e–1h), ust. 1i (dzień otrzymania zapłaty), zaliczki (ust. 1j), korekty „na bieżąco” (ust. 1m–1p) — do zweryfikowania w ustawie przed implementacją (nie zgadujemy). Data sprzedaży na fakturze jest przyjmowana jako dzień wydania/wykonania.
- **O-07a2-5** Opis zdarzenia tłumaczony jest w języku kontekstu konsumenta (domyślny), nie w języku firmy; zapisany raz jako treść zapisu (można skorygować).
- **O-07a2-6** (częściowo zrealizowane: ekran SPA `kpir/autoksiegowanie` — lista, filtr statusu, „Ponów” dla Odrzucony; ręczny serwis, bez schematu w OpenAPI). Nadal brak: metadanych UI/układu (`IUkladZasob`, edytor układu), akcji z rejestru, pozycji menu (menu pochodzi z backendu `/me/kontekst` — dopisać pozycję po stronie serwera; do czasu tego jest link na ekranie księgi), ukrywania „Ponów” wg uprawnień `kpir.edycja` (kontekst SPA nie niesie uprawnień — egzekwuje serwer, 403 pokazywany jako błąd), katalogu tłumaczeń en dla SPA (teksty jako i18n/`$localize` jak reszta) oraz narzędzia MCP;  Brak powiadomienia użytkownika o odrzuceniu (jest zdarzenie `kpir.autoposting_rejected` — do podpięcia w 12b/22).
- **O-07a2-7** Zapisy utworzone automatycznie nie mają osobnego znacznika w audycie użytkownika (wykonuje system w kontekście tenanta); śledzenie przez `DokumentZrodlowyId`/rejestr i zdarzenia. Faktura wystawiona jest niezmienna — korekta po zaksięgowaniu zapisu to storno (05b automatyzuje).
- **O-07a2-8** Skrypt migracji `db/scripts/NNNN_KpirAutoksiegowanie.sql` nie został wygenerowany: katalog `db/scripts` nie istnieje w repo (nie powstał dla wcześniejszych migracji); migracje stosuje `efbundle`.

## Etap 05b-1 (2026-12-23, ADR-075)

- ~~V-12, V-30, V-25~~ — **zweryfikowane 2026-12-23** w t.j. ustaw o VAT (art. 31a, 106f, 106j, 29a) i PIT (art. 11a, 14 ust. 1m, 24c); O-30-1 odblokowane.
- **P-24** (do doradcy): przyczyna „pomyłka” w rozumieniu art. 106j ust. 1 pkt 5 ustawy o VAT jest traktowana jako „błąd rachunkowy lub inna oczywista omyłka” z art. 14 ust. 1m ustawy o PIT (korekta wstecz). Zakresy pojęć mogą się różnić — czy potrzebny jest osobny wybór charakteru dla PIT?
- **P-25** (do doradcy): art. 14 ust. 1n ustawy o PIT — gdy korekta przewyższa przychody okresu, nadwyżka zwiększa koszty. Program zapisuje ujemny przychód w okresie i nie przenosi nadwyżki do kosztów.
- **O-05b1-1** Korekta zbiorcza dla odbiorcy za okres (art. 106j ust. 3) — nieobsługiwana.
- **O-05b1-2** Okres ujęcia korekty w VAT (art. 29a ust. 13–17) i data potwierdzenia odbioru — w 08a.
- **O-05b1-3** Brak domyślnej serii numeracji `FVK` przy zakładaniu firmy — użytkownik dodaje ją sam (`numeracja.brak_serii`).
- **O-TEST-1** VSTest (`dotnet test`) **cicho pomija** test, którego komunikat błędu zawiera znak NUL (wykryte na `TlumaczeniaTests`: 383 zamiast 384 testów, zielono). Do rozważenia: w CI uruchamiać natywny runner xUnit v3 albo porównywać liczbę testów.

## Etap 05b-2 (2026-12-23, ADR-076)

- **P-26** (do doradcy): korekta faktury walutowej zachowuje kurs faktury pierwotnej także przy przyczynie następczej (opust, zwrot). Czy przyjąć inny kurs dla korekt in plus z nową przyczyną?
- **O-05b2-1**: brak ustawienia firmy „kurs EBC” (art. 31a ust. 1 ustawy o VAT) i „zasady PIT dla VAT” (ust. 2a, min. 12 miesięcy).
- **O-05b2-2**: kurs ręczny nie ma osobnego uprawnienia — może go podać każdy, kto edytuje faktury (uzasadnienie zostaje na fakturze).

## Etap 05b-3 (2026-12-23, ADR-077)

- **P-27** (do doradcy): zaliczka i sprzedaż w tym samym okresie sprawozdawczym — art. 14 ust. 3 pkt 1 ustawy o PIT mówi o dostawach w następnych okresach. Program nigdy nie księguje zaliczki, przychód wykazuje faktura końcowa w dniu sprzedaży (kwota roczna ta sama).
- **P-28** (do doradcy): zamówienie w walucie — zaliczki mają własne kursy, a faktura końcowa przelicza resztę VAT i cały przychód po swoim kursie. Czy tak przyjąć?
- **O-05b3-1**: zaliczki na 100% wartości — brak akcji „zaksięguj sprzedaż” w dniu wydania/wykonania; dziś tylko ostrzeżenie i wpis ręczny.
- **O-05b3-2**: podział zaliczki na stawki tylko proporcjonalny — brak ręcznego wskazania, której stawki dotyczy zapłata.
- **O-05b3-3**: korekta zaliczki po wystawieniu faktury końcowej nie wskazuje, że końcową też trzeba skorygować.
- **O-05b3-4**: proforma wystawiona nie ma stanu „odrzucona/wygasła” ani terminu ważności.
- ~~**O-05b-1**~~: odwrotne obciążenie, WDT, eksport i usługi poza krajem — zrobione w 05b-4 (ADR-085); zakupy z zagranicy w O-08a-5. **Zrobione w 05b-5 (ADR-086)** poza importem towarów (O-05b5-1).

## Etap 05b-5 (2026-12-23, ADR-086)

- **O-05b5-1**: import towarów — podatek z dokumentu celnego i rozliczenie w deklaracji (art. 33a; pola K_25/K_26, oznaczenie IMP).
- **O-05b5-2**: deklaracje VAT-8 i VAT-9M firmy zwolnionej z VAT — dziś tylko ostrzeżenie; nie jest też liczony limit WNT zwolnionego (art. 10).
- **O-05b5-3**: metoda kasowa a odliczenie podatku od WNT i importu usług — przyjęto dosłowne brzmienie art. 86 ust. 10e (po zapłacie); do potwierdzenia u doradcy.
- **O-05b5-4**: ręczna zmiana dnia ujęcia jednego z dwóch zapisów nie zmienia drugiego.
- **O-05b5-5**: zmiany art. 17 od 2027-01-01 (Dz.U. 2026 poz. 1270, ust. 1k) nie mają osobnej kontroli.
- **O-05b5-6**: kurs EBC i kurs według zasad podatku dochodowego (art. 31a ust. 1 i 2a) — brak wyboru, używany kurs NBP.

## Etap 05b-4 (2026-12-23, ADR-085)

- **O-05b4-1**: dostawa bez dowodów po terminie (art. 41 ust. 7a, art. 42 ust. 12) — brak zapisu ze stawką krajową; rozliczenie tylko ostrzega. Potrzebna decyzja, czy podatek liczyć „w stu”, czy od kwoty faktury (do doradcy).
- ~~**O-05b4-2**: rejestracja firmy do VAT-UE nie jest ustawieniem firmy~~ — zrobione w 05b-6: ustawienie z datą, ostrzeżenia na fakturze, zakupie i w informacji VAT-UE.
- ~~**O-05b4-3**: WDT przez podatnika zwolnionego (art. 13 ust. 6)~~ — zrobione w 05b-6 jako ostrzeżenie; blokada byłaby błędna, bo ust. 7 dopuszcza nowe środki transportu.
- **O-05b4-4**: eksport w trybie zaliczki (6 miesięcy, art. 41 ust. 9a) — termin nie jest pilnowany osobno.
- **O-05b4-5**: pola P_n deklaracji, do których trafia kilka stawek (np. P_11), są sumą kwot zaokrąglonych osobno — możliwa różnica 1 zł względem zaokrąglonej sumy.
- **O-05b4-6**: trójstronne (TT_D), procedura 42/63, OSS i sprzedaż na odległość — poza zakresem; oznaczenia procedur można ustawić ręcznie na zapisie.

## Etap 05c-1 (2026-12-23, ADR-078)

- **P-29**: reprezentacja — domyślnie 0% odliczenia VAT i 0% kosztu. Czy VAT od towarów na reprezentację ma być domyślnie odliczany?
- **P-30**: czy samodzielne zatwierdzenie dokumentu ma zostawać zapisem roboczym (jak teraz), czy księgować od razu?
- **P-31**: miękki duplikat to ta sama kwota brutto w ciągu 7 dni od tego samego dostawcy — czy okno ma być ustawieniem firmy?
- **O-05c-1**: korekty zakupu, dowody wewnętrzne, noty i dowody opłat zrobione w 05c-2 (ADR-080); umowy zlecenia i o dzieło → O-05c2-3.
- **O-05c-2**: WNT, import usług i odwrotne obciążenie po stronie nabywcy — razem z 08a.
- **O-05c-3**: polski VAT na fakturze walutowej trzeba dziś wprowadzić jako dokument w złotych.
- **O-05c-4**: koszty bezpośrednio związane z przychodem następnego roku (art. 22 ust. 5–5b) przy metodzie memoriałowej — brak przesunięcia, data kosztu to zawsze dzień wystawienia.
- **O-05c-5**: reguły zakupu obowiązują od 2026-01-01; dokumenty z 2025 r. nie dadzą się wprowadzić bez rekordów dla wzoru 2019.
- **O-05c-6**: próg paragonu z NIP tylko w złotych (450 zł); wariant 100 euro nieobsłużony.
- **O-05c-7** (zrobione w 10b, ADR-091): limit wartości samochodu dla rat leasingu (art. 23 ust. 1 pkt 47a).
- **O-05c-8**: po zmianie kategorii lub stawki w zapisanym szkicu stare procenty i VAT zostają (serwer ostrzega) — docelowo podpowiadanie w formularzu.
- **O-05c-9**: brak numeru wewnętrznego dokumentu i załącznika ze skanem na ekranie zakupu; szkic z OCR (O-17a-4) nie tworzy jeszcze dokumentu.

## Etap 08a (2026-12-23, ADR-032)

- **P-32**: czy limit zwolnienia w roku rozpoczęcia działalności liczyć dniami (teraz: dni od rozpoczęcia / dni roku), czy miesiącami? Ustawa mówi tylko „w proporcji do okresu” (art. 113 ust. 9).
- **P-33**: czy rola Klient (dostęp do firmy przez biuro) ma widzieć ewidencję i rozliczenia VAT? Teraz nie widzi, tak samo jak KPiR.
- **P-34**: czy po przekroczeniu limitu zablokować wystawianie faktur „zw” z art. 113? Teraz program tylko ostrzega.
- **V-07**: zakres ADR-032 (okres ujęcia, odliczenie, rozliczenie, zwrot, metoda kasowa, limit) zweryfikowany 2026-12-23; otwarte UE, odwrotne obciążenie i stawki sprzed 2024 r.
- **O-08a-1** (częściowo zamknięte w 11a-1): pełna zapłata w jednym miesiącu ustala okres sama; nadal ręcznie: zapłaty w różnych miesiącach (podatek powstaje częściami, art. 21 ust. 1) i upływ 180 dni dla nabywcy niebędącego czynnym podatnikiem (art. 21 ust. 1 pkt 2).
- **O-08a-2**: zrobione w 08e — zakup oznaczony „metoda kasowa” (ręcznie albo z KSeF, `P_16`) czeka z odliczeniem na zapłatę (art. 86 ust. 10 i art. 21 ust. 1 pkt 1, nie ust. 10e) i ma w JPK_V7 kod `MK`. Zostało: zapłata w częściach z różnych miesięcy (jak przy własnej metodzie kasowej, ręcznie) i kod `MK` dla faktur sprzed lutego 2026 r. odliczanych później (ręcznie w oznaczeniach JPK).
- **O-08a-3**: korekta faktury, której zapis kasowy jeszcze czeka na zapłatę, powinna iść razem z nim.
- **O-08a-4** (zamknięte w 08b): oznaczenia JPK (GTU, procedury, typ dokumentu), podział naliczonego na środki trwałe i pozostałe oraz zaokrąglenia pól deklaracji — 08b.
- **O-08a-5**: WNT, import usług i odwrotne obciążenie (należny i naliczony z jednego dokumentu) — z O-05b-1.
- **O-08a-6**: limit zwolnienia obejmuje tylko faktury; sprzedaż bezrachunkowa z zestawienia i wyłączenia z art. 113 ust. 2 (nieruchomości, środki trwałe) nieujęte. Brak powiadomień o progach (12b) i progów per firma.
- **O-08a-7**: korekta zwiększająca wystawiona z tytułu błędu nie sprawdza zmiany statusu VAT między fakturą a korektą.
- **O-08a-8**: zmiana statusu VAT nie usuwa istniejących zapisów z okresu, w którym firma przestała być czynna; rozliczenie pokazuje ostrzeżenie.
- **O-08a-9**: ~~święta w terminie rozliczenia~~ — zrobione w 12b-2 (ADR-083).
- **O-08a-10**: przy zakupie w kategorii „reprezentacja” odliczenie VAT wynosi domyślnie 0 — do sprawdzenia z art. 88 ust. 1 pkt 4 dla wydatków innych niż gastronomia i noclegi.

## Luki etapu 08b (JPK_V7, ADR-079)

- **O-08b-1**: sprzedaż z kasy fiskalnej (raport `RO`) i faktury do paragonu (`FP`) — brak źródła danych; `FP` nie powinien zwiększać sumy podatku należnego, dlatego kod nie jest dostępny. Do zrobienia z kasami fiskalnymi.
- **O-08b-2**: procedura marży (`MR_T`, `MR_UZ`, `SprzedazVAT_Marza`, `ZakupVAT_Marza`) nieobsługiwana.
- **O-08b-3**: korekty podatku naliczonego (pola P_44–P_47: art. 90a–90c, 91, 89b) i ulga na złe długi (art. 89a, `KorektaPodstawyOpodt`, terminy płatności) — brak.
- **O-08b-4**: WDT, WNT, import, usługi poza krajem i odwrotne obciążenie — pola czekają na stawki z O-05b-1. Generator odmawia pliku, gdy stawka nie ma pola w regule. VAT-UE zrobione w 08c (ADR-087).
- **O-08b-5**: kasa rejestrująca (P_49, P_52), zaniechanie poboru (P_50), zaliczenie zwrotu na przyszłe zobowiązania (P_59–P_61) i zwrot w 15 dni (P_540) — brak w rozliczeniu 08a.
- **O-08b-6**: zapisy VAT utworzone przed 08b nie mają daty sprzedaży/wpływu ani znacznika środka trwałego; w pliku trafiają do pozostałych nabyć i bez tych dat.
- **O-08b-7**: zamknięte: numer z 06b, `OFF`/`DI` z 06c-2; do tego czasu dokument bez numeru KSeF dostaje domyślnie `BFK`.
- ~~**O-08b-8**: kod GTU z katalogu (08h), masowe oznaczanie (08i), kody korekty z zapisu pierwotnego (08j)~~ — zrobione. Procedury (np. TP) korekta nadal dostaje ręcznie.
- **O-08b-9**: skala i wysyłka — wysyłka do MF w 07d; dziś ręczne oznaczenie wysłania.

### Etap 08c (informacja VAT-UE, ADR-087)
- **O-08c-1**: schematy VAT-UE (5) i VAT-UEK (5) pochodzą z nieoficjalnego lustra, bo crd.gov.pl zwraca 503. Porównać z oryginałem, pobrać importowane typy i dodać walidację XSD w programie (dziś sprawdzone jednorazowo poza programem, z typami w nowszej wersji).
- **O-08c-2**: transakcje trójstronne (art. 136) i magazyn call-off stock — poza zakresem; pozycje mają zawsze oznaczenie „nie dotyczy transakcji trójstronnych”.
- **O-08c-3**: wysyłka przez e-Deklaracje i zapis UPO — razem z 07d. Dziś użytkownik pobiera plik i sam odhacza termin w kalendarzu.
- **O-08c-4**: usługi zwolnione z VAT albo ze stawką 0% w państwie nabywcy (art. 100 ust. 1 pkt 4) trzeba dziś wystawiać ze stawką „np”, żeby nie weszły do informacji; brak podpowiedzi na fakturze.
- ~~**O-08c-5**: informacja VAT-UE firmy zwolnionej z VAT~~ — zrobione w 08g (ADR-120). Program nie sprawdza, czy nabycie przekroczyło limit z art. 10 ust. 1 pkt 2 (O-05b5-2).
- **O-08c-6**: rejestracja firmy do VAT-UE jest od 05b-6 ustawieniem i daje ostrzeżenie. Informacja podsumowująca nie wymaga numeru kontrahenta potwierdzonego w VIES, tylko pokazuje numery bez potwierdzenia (04b-2).
- **O-08c-7**: zmiany art. 97 i 100 od 2028-07-01 (Dz.U. 2026 poz. 1509) — nowy wpis reguły przed tą datą.
- **O-08d-1**: wpłaty VAT bez odsetek za zwłokę i salda z urzędem; nadpłata (08f) daje uwagę w rozliczeniu, ale jej zwrot albo zaliczenie trzeba prowadzić poza programem. Ryczałt, PIT i ZUS pokazują nadpłatę tylko ujemną kwotą do zapłaty.
- **O-08d-2**: dopasowania wyciągów i paczki zrealizowane przed 08d nie mają zapisanych wpłat VAT (trzeba je wpisać albo ponowić dopasowanie).

## Etap 05c-2 (2026-12-23, ADR-080)

- **O-05c2-1**: art. 22 ust. 7d ustawy o PIT — gdy koszty okresu są niższe niż zmniejszenie, różnica zwiększa przychód. Program wpisuje ujemny koszt; dochód narastająco wychodzi ten sam, ale układ przychód/koszt nie.
- **O-05c2-2**: art. 22 ust. 7e–7f (zobowiązania przedawnione, korekta po likwidacji albo zmianie formy opodatkowania) — brak obsługi, decyzja należy do użytkownika.
- **O-05c2-3**: umowy zlecenia i o dzieło (koszt dopiero po wypłacie, art. 23 ust. 1 pkt 55; ZUS i PIT płatnika) — wymaga modułu płatnika.
- **O-05c2-4**: § 9 rozporządzenia KPiR — opis otrzymanego towaru przed fakturą i różnica po jej otrzymaniu.
- **O-05c2-5**: jeżeli użytkownik przesunie odliczenie z faktury pierwotnej na później niż wprowadzoną już korektę, program nie przesuwa korekty (art. 86 ust. 19a) — potrzebne ostrzeżenie.
- **O-05c2-6**: brak kontroli, czy suma korekt nie przekracza dokumentu pierwotnego, oraz wydruku dowodu wewnętrznego do podpisu (z 05d).

## Etap 09a (2026-12-23, ADR-081)

- **O-09a-1**: stopy Funduszu Pracy i Solidarnościowego na 2027 — dopisać do `zus.fundusze` po ogłoszeniu ustawy budżetowej na 2027. Do tego czasu miesiące 2027 są prognozą i nie da się ich zatwierdzić.
- **O-09a-2**: podstawa zdrowotnej przy ryczałcie na 2027 — przeciętne wynagrodzenie z IV kwartału 2026 (obwieszczenie w styczniu 2027) → `zus.zdrowotna_ryczalt`.
- **O-09a-3**: zbieg tytułów ubezpieczenia (etat i działalność) oraz zwolnienia z art. 82 ust. 8–10 ustawy zdrowotnej — brak obsługi; program zakłada, że działalność jest jedynym tytułem.
- ~~**O-09a-4**: zawieszenie działalności~~ — zrobione w 09d (ADR-121): składki, zaliczki, ryczałt i terminy.
- ~~**O-09d-1**: amortyzacja w czasie zawieszenia (art. 22c pkt 5 ustawy o PIT)~~ — zrobione w 09e (ADR-121).
- **O-09e-1**: potwierdzić, że za miesiąc wznowienia należy się odpis; wyłączenie z przerwy środka używanego mimo zawieszenia; odpis jednorazowy i symulacja zakupu nie znają zawieszenia.
- **O-09d-2**: dobrowolne ubezpieczenia emerytalne i rentowe w czasie zawieszenia (art. 36a ust. 1 ustawy o s.u.s.) i kontrola minimalnych 30 dni zawieszenia.
- **O-09a-5**: „dochody ustalone wcześniej” z art. 81 ust. 2c — przyjęto wzór narastający zgodny z rozliczeniem rocznym (strata = dochód 0). Do potwierdzenia przez księgowego.
- **O-09a-6**: dochód miesięczny z remanentem (art. 44 ust. 2 ustawy o PIT, gdy spis jest robiony co miesiąc) oraz remanent początkowy ze stanu początkowego w rozliczeniu rocznym.
- **O-09a-7**: (zrobione w 16a, ADR-038) próg zdrowotnej ryczałtowca liczy się z ewidencji przychodów, a formę „Ryczałt” wybiera się w danych firmy.
- **O-09a-8**: Dz.U. 2026 poz. 1713 zmienia zwrot nadpłaty zdrowotnej (art. 81 ust. 2m–2s) — większość wchodzi 9–12 miesięcy po ogłoszeniu; sprawdzić przed rozliczeniem za 2027.
- **O-09a-9**: granice ulg do potwierdzenia: miesiące ulgi na start przy rozpoczęciu w trakcie miesiąca, miesiące w minimum rocznym przy podatku liniowym (art. 79a ust. 1 pkt 2 — iloczyn liczby miesięcy w roku składkowym, program bierze miesiące podlegania).
- **O-09a-10**: eksport KEDU (DRA, RCA) i zgłoszenia ZUA/ZZA/ZWUA — wymaga V-38.
- **O-09a-11**: (wpłaty z wyciągu zrobione w 11b-2) powiązanie wpłat z wyciągiem bankowym (11b) i przypomnienia o terminach (12b); rachunek składkowy w danych firmy.
- **O-09a-12**: warunki wakacji składkowych (limit przychodu, liczba ubezpieczonych, wniosek w poprzednim miesiącu, pomoc de minimis) sprawdza użytkownik — program pilnuje tylko pełnego miesiąca i jednego miesiąca w roku.

## Etap 09b — PIT (2026-12-23)
- **O-09b-1**: zakres ulg (Q-07) — IKZE i „inne odliczenia” podaje się kwotą; limity ulg (IKZE, darowizny, dzieci, B+R, IP Box itd.) i warunki sprawdza użytkownik. Do decyzji, które ulgi mają mieć własny rodzaj z limitem.
- **O-09b-2**: prawo do zaliczek kwartalnych (mały podatnik, rozpoczynający działalność — art. 44 ust. 3g–3i) sprawdza użytkownik; zaliczki uproszczone (ust. 6b) i zwolnienie z ust. 7a nieobsłużone.
- **O-09b-3**: składka zdrowotna zaliczona do kosztów przy podatku liniowym ma wspólny limit z odliczeniem (art. 23 ust. 1 pkt 58) — program odlicza zapłaconą zdrowotną od dochodu i nie rozpoznaje jej w kosztach księgi.
- **O-09b-4**: inne dochody (etat, wspólne rozliczenie z małżonkiem, najem, danina solidarnościowa) nie są ujęte — rozliczenie roczne dotyczy tylko działalności.
- **O-09b-5**: remanent robiony co miesiąc (art. 44 ust. 2) w zaliczkach w ciągu roku; wynagrodzenia w naturze w dochodzie rocznym.
- **O-09b-6**: zmiana formy opodatkowania w trakcie roku — nadal otwarte, dla ryczałtu opisane w O-16a-5. Stratę z lat ubiegłych ryczałtowiec odlicza od przychodu (ADR-038).
- **O-09b-7**: (wpłaty z wyciągu zrobione w 11b-2) przypomnienia o terminach (12b), powiązanie wpłat z wyciągiem bankowym (11b), numer mikrorachunku podatkowego przy wpłacie.
- **O-09b-8**: układ PIT-36/PIT-36L z numerami pól formularza (wzory na 2026 nie są jeszcze sprawdzone).

## Luki etapu 05d (wydruki i e-mail, ADR-028)

- **O-05d-1**: natywna biblioteka QuestPDF w obrazie Docker (`noble-chiseled-extra`) nie była uruchomiona — w sesji nie ma Dockera. Sprawdzić pobranie PDF w kontenerze przed wydaniem.
- **O-05d-2**: zasady wydawania faktury poza KSeF (V-26) — 06c. Numer KSeF i kod QR są na wydruku od 06b. Program nadal nie ocenia, czy wysłanie PDF wystarcza jako doręczenie faktury.
- **O-05d-3**: wysyłka „co najmniej raz” — po awarii w złym momencie odbiorca może dostać wiadomość dwa razy. Wysyłka czekająca w chwili tworzenia kopii zapasowej po odtworzeniu zostaje „w kolejce” i nie jest wznawiana.
- **O-05d-4**: raport PDF używa domyślnego języka i koloru programu, nie ustawień firmy.
- **O-05d-5**: wydruk ma jeden wzór na firmę; szablony per kontrahent, seria albo typ dokumentu nie istnieją.
- **O-05d-6**: wysyłka działa na jednej fakturze — brak wysyłki masowej, przypomnień o zapłacie (11c) i kopii do siebie.
- **O-05d-7**: tekst w alfabetach spoza fontu Lato (np. chiński) może wyjść jako puste znaki; obraz logo w formacie SVG nie jest obsługiwany.

### Etap 11a-1 (rozrachunki i płatności, ADR-033)
- **O-11a-1** (część 11a-2, zrobione): różnice kursowe od zapłat w walucie i ich wpis do KPiR (art. 24c ustawy o PIT, ADR-088).
- **O-11a-2** (część 11a-3, zrobione): odsetki, rekompensata, noty, wezwania i ostrzeżenie o limicie gotówki (V-20 zweryfikowane, ADR-089).
- **O-11a-3**: zrobione w 11j (ekran „Faktury kasowe z rozrachunków”) i 11k (przychód w dniu zapłaty). Zostaje ręcznie: faktury walutowe (O-11k-1) i zwroty w ewidencji.
- **O-11a-4**: (zrobione w 11b-2) płatności nie powstają z transakcji wyciągu — parowanie w 11b-2.
- ~~**O-11a-5**: dokument dopisany do ewidencji VAT (metoda kasowa) po zapłacie nie dostawał okresu~~ — zrobione w 11i: okres bierze się z zapłat już zapisanych w rozrachunkach. Zapłaty z różnych miesięcy nadal wymagają decyzji użytkownika.
- **O-11a-6**: raport wiekowania na wybrany dzień zrobiony w 11n. Salda kontrahenta nadal pokazują stan na dziś.
- **O-11a-7**: przy potrąceniu nie powstaje dokument (oświadczenie o potrąceniu, PDF).
- ~~**O-11a-8**: zakup zapłacony od razu (paragon, karta)~~ — zrobione w 11h: pola „Zapłacono dnia” i „Forma zapłaty”, zatwierdzenie dodaje płatność. Uwaga o limicie gotówki pojawia się dopiero na płatności, nie na szkicu zakupu. Zapłatę częściową nadal wpisuje się osobno.
- **O-11a-9** (poza zakresem etapu): gdy baza jest nieosiągalna, API po SIGTERM nie kończy pracy — zamykanie Quartz w trybie klastra czeka na bazę. Przy działającej bazie zamyka się w ok. 1,5 s.
- **O-11a-10** (do potwierdzenia): różnicę liczymy od kwoty bez VAT. Z art. 24c wynika to wprost dla przychodu i kosztu, ale nie znaleziono przepisu ani interpretacji o samym podatku — sprawdzić przed użyciem.
- **O-11a-11** (do potwierdzenia): jakim dowodem udokumentować zapis różnicy w księdze. Lista dowodów wewnętrznych w § 8 ust. 2 rozporządzenia ich nie wymienia; na razie zapis ma numer dokumentu, a wyliczenie daje raport `rozrachunki.roznice_kursowe`.
- **O-11a-12**: brak różnic od własnych środków w walucie (art. 24c ust. 2 pkt 3 i ust. 3 pkt 3) — wymaga ewidencji rachunku walutowego i wybranej metody wyceny (ust. 8).
- **O-11a-13**: zakup środka trwałego w walucie — różnice do dnia przyjęcia do używania zmieniają wartość początkową; dziś takiego rozliczenia nie ma.
- **O-11a-14**: rozrachunek ręczny w walucie (stan otwarcia) nie ma kursu dokumentu, więc jego zapłata nie tworzy różnicy; tak samo zwrot po anulowaniu dokumentu i zaliczki walutowe. Zapłata w innej walucie niż dokument jest niemożliwa.
- **O-11a-15**: (zrobione w 16a dla należności) różnica kursowa zwiększa albo zmniejsza przychód ryczałtowca (art. 6 ust. 1c ustawy o ryczałcie). Różnice od zakupów: O-16a-3.
- **O-11a-16** (do potwierdzenia): odsetki dzielimy przez 365 dni także w roku przestępnym — żaden z przeczytanych przepisów nie mówi o tym wprost.
- **O-11a-17** (do potwierdzenia z księgową): ujęcie zapłaconych odsetek i rekompensaty w KPiR i PIT oraz dowód księgowy. Program nie księguje noty ani jej zapłaty.
- **O-11a-18**: status dłużnika (przedsiębiorca, konsument, podmiot leczniczy) nie jest polem kontrahenta; domyślny rodzaj odsetek wynika z NIP, a firma z numerem VAT UE dostaje domyślnie odsetki ustawowe — trzeba wybrać ręcznie.
- **O-11a-19**: program nie pilnuje terminów ustawowych: 30 dni przy braku terminu lub dłuższym terminie (art. 5 i 6), 60 dni (art. 7 ust. 2–3) ani odsetek umownych; korekta faktury zmienia podstawę odsetek od początku okresu, a nie od dnia korekty.
- **O-11a-20**: limit gotówki — brak automatycznej korekty kosztów (art. 22p), rozpoznawania kilku dokumentów jednej transakcji oraz kontroli pominiętego MPP. Rachunek spoza wykazu: ostrzeżenie od 04b. Limit obowiązuje w danych od 2026-01-01; wcześniejszych dat program nie sprawdza.
- **O-11a-21**: treść wezwań i not jest robocza — przed użyciem powinien ją przeczytać prawnik. Szablony firmowe (własne teksty domyślne zapisane w ustawieniach) można dziś zastąpić tylko nadpisaniem tłumaczeń firmy.
- **O-11a-22**: odsetki program liczy tylko dla złotych; stopy 2027 H2 i zmiany stóp NBP trzeba dopisać do reguł po ogłoszeniu.
- **O-11b2-1**: usunięcie wpłaty ZUS albo PIT na jej własnym ekranie nie zwalnia transakcji bankowej — trzeba jeszcze cofnąć dopasowanie (działa, choć wpłaty już nie ma). Potrzebne zdarzenia o usunięciu w tych modułach.
- ~~**O-11b2-2**: wpłata VAT z wyciągu tylko opisuje transakcję~~ — zrobione w 08d (ADR-116); saldo z urzędem w O-08d-1.
- **O-11b2-3**: wpłata ZUS za miesiąc bez wyliczonych składek wymaga ręcznego podania podziału, więc propozycji nie da się wtedy przyjąć jednym kliknięciem.
- **O-11b2-4**: numer KSeF z tytułu rozpoznajemy tylko dla zakupów; numer sprzedaży jest od 06b w wysyłkach, reguła parowania jeszcze z niego nie korzysta.
- **O-11b2-5**: błąd przy jednej transakcji przerywa automatyczne dopasowanie całego importu (zdarzenie jest ponawiane; ręcznie można dopasować zawsze).
- **O-11b2-6**: opłaty bankowe, odsetki i przelewy własne można tylko pominąć z powodem — brak zapisu w KPiR z wyciągu i zapamiętanych reguł użytkownika („ten nadawca zawsze…”).
- **O-11b2-7**: ekran dopasowania ręcznego pokazuje 100 otwartych rozrachunków o najwcześniejszym terminie; dalsze można rozliczyć z ekranu płatności. Brak testu Playwright/axe nowych ekranów na pełnym stacku.
- **O-11b2-8** (do potwierdzenia): domyślne początki rachunków ZUS i mikrorachunku podatkowego oraz układ tytułu przelewu podatkowego sprawdzić na prawdziwym wyciągu (V-19).
- **O-06a-1**: wysłany XML i UPO faktury sprzedaży są w archiwum (06b). Plik faktury zakupu pobranej z KSeF też (06c-1); plik wczytany z dysku nadal trzeba samemu dołączyć jako załącznik.
- ~~**O-06a-2**~~: rozwiązane w 06b — numer KSeF korygowanej i zaliczkowej faktury jest w pliku, a bez niego wysyłka jest odrzucana.
- **O-06a-3**: bez obsługi — podmiot trzeci (faktor, odbiorca), jednostka podrzędna samorządu i grupa VAT (zawsze „nie”), załącznik, samofakturowanie, marża, nowe środki transportu, procedura uproszczona, OSS, GTU i oznaczenia procedur, rabaty w pozycjach, faktura uproszczona.
- **O-06a-4**: faktura niezgodna z KSeF nie jest blokowana przy wystawieniu; od 06b blokuje się dopiero jej wysyłka. Czy blokować już wystawienie — **decyzja właściciela**.
- **O-06a-5**: program nie sumuje sprzedaży do progu 10 000 zł miesięcznie (art. 145m) i nie ocenia wyłączeń z art. 106ga ust. 2. Od 2027-01-01 progu nie ma.
- **O-06a-6**: komunikaty walidatora XSD są po angielsku (dołączane do polskiego opisu).
- **O-06a-7**: odczyt zakupu rozpoznaje tylko FA(3); starsze pliki są czytane po nazwach pól z ostrzeżeniem. Zakup w walucie: kurs ustala program, a nie plik.
- ~~**O-06a-8**~~: rozwiązane w 06b — po zleceniu wysyłki program wydaje zapisany plik, niezależnie od późniejszych zmian danych firmy.

## Etap 10b — pojazdy (2026-12-24, ADR-091)

- **O-10b-1** (do potwierdzenia z księgową): składki OC i NNW samochodu używanego w sposób mieszany ujmujemy w 100%, bo art. 23 ust. 1 pkt 46a ich nie wymienia. Nie znaleziono przepisu, który mówi o tym wprost.
- **O-10b-2** (do potwierdzenia): motocykl traktujemy jak samochód osobowy (art. 5a pkt 19a ustawy o PIT czytany literalnie), czyli koszt 75%. Ostrożniej, ale być może mniej korzystnie.
- **O-10b-3**: zrobione w 10b-3 — umowa leasingu z harmonogramem i wykupem na karcie pojazdu (ADR-115).
- **O-10b-4** (do potwierdzenia): opłaty z umów leasingu i najmu zawartych przed 2026 r. liczymy limitem z dnia wydatku. Przepis przejściowy (art. 30, Dz.U. 2021 poz. 2269) mówi tylko o samochodach wprowadzonych do ewidencji środków trwałych.
- **O-10b-5**: limity mamy od 2019 r., pozostałe reguły pojazdów od 2026-01-01; wcześniejszych wydatków program nie rozlicza.
- **O-10b-6**: zrobione w 10b-2 — korekta VAT po zmianie sposobu używania lub sprzedaży (ADR-113).
- **O-10b-7**: VAT-26 trzeba złożyć poza programem i wpisać datę złożenia.
- **O-10b-8**: zrobione w 10a-2 — przy sprzedaży samochodu osobowego kosztem jest limit wartości minus odpisy zaliczone do kosztów (art. 24 ust. 2a ustawy o PIT).
- ~~**O-25-w-1**: wybór wyglądu zapisany na koncie i domyślna paleta firmy~~ — zrobione w 25d (ADR-118).
- ~~**O-25-w-2**: układ pulpitu (kolejność i ukrywanie kart, własne karty, także z pluginów) jako układ firmowy i osobisty~~ — zrobione w 25e (ADR-119).

## Etap 16a — ryczałt (2026-12-24, ADR-038)

- **O-16a-1**: zrobione w 16c dla nadwyżki 15% (stawka `8_5_15` od 2027-01-01, reguła `pit.ryczalt_powiazani`, ADR-107). Umowy najmu i dzierżawy własności intelektualnej z podmiotem powiązanym mają 17% — wybiera się istniejącą stawkę 17%; program jej nie podpowiada. Podstawa składki zdrowotnej na 2027: O-09a-2.
- **O-16c-1** (pytanie podatkowe): jak dzielić próg 100 000 zł między przychody od podmiotów powiązanych (15%) i pozostałe (12,5%). Ustawa tego nie mówi, więc po przekroczeniu wspólnego progu program nie księguje zapisu i odsyła do doradcy.
- **O-16c-2**: art. 12 ust. 3 pkt 4 (15%, gdy ewidencja nie pozwala ustalić stawek) nieobsłużone — program zawsze zna stawkę zapisu.
- **O-16c-3**: od 2029 r. sprawdzić, czy zwolnienie z JPK_ST (Dz.U. 2026 poz. 1695 i 1697, lata 2026–2028) przedłużono.
- **O-16a-2**: przychód ze stanu początkowego nie ma podziału na stawki; program opodatkowuje go domyślną stawką z początku roku i ostrzega.
- **O-16a-3** (do potwierdzenia): różnice kursowe od zobowiązań (zakupów) są pomijane. Art. 6 ust. 1c mówi o różnicach zwiększających i zmniejszających przychód — sprawdzić, czy obejmuje także zakupy ryczałtowca.
- **O-16a-4**: brak metody kasowej przy ryczałcie oraz zmniejszenia i zwiększenia przychodu o nieopłacone faktury (ulga na złe długi, art. 11 ust. 4).
- **O-16a-5**: zmiana formy w trakcie roku — o formie całego roku decyduje stan na 31 grudnia, więc składki i odliczenia mogą zostać policzone dwa razy. Takiego roku nie rozliczać programem bez sprawdzenia.
- **O-16a-6**: brak wykazu środków trwałych ryczałtowca w układzie z rozporządzenia; dane są w module środków trwałych.
- **O-16a-7**: brak przychodów małżonka, udziałów w spółce i najmu prywatnego.
- **O-16a-8**: korekta większa niż przychód danej stawki nie przechodzi na następne okresy ani lata (art. 6 ust. 1e); wewnątrz roku działa przez liczenie narastające.
- **O-16a-9**: program nie sprawdza prawa do ryczałtu (wyłączenia z art. 8) i nie podpowiada stawki z PKD (jak O-09c-1).
- ~~**O-16a-10**: zawieszenie działalności i jego terminy wpłat (art. 21 ust. 1d–1k)~~ — zrobione w 09d (ADR-121).
- **O-16a-11**: numer KSeF nadany po zaksięgowaniu nie uzupełnia się na zapisie ewidencji. JPK_EWP sam go odnajduje (16b); lista i wydruk ewidencji nadal go nie pokazują.
- **O-16a-12**: przy ryczałcie nadal można ręcznie dodać zapis w KPiR. Zamknięcia miesiąca pilnuje program, a nie baza (tak samo jak w KPiR).
- ~~**O-16a-13**~~: zrobione w 05e — wybór z katalogu na fakturze uzupełnia też stawkę ryczałtu (ADR-100).
- **O-16a-14**: ~~ekran miesięcy ewidencji i roczne rozliczenie nie mają edytora układu~~ — zrobione w 05e. Brak testu Playwright/axe nowych ekranów na pełnym stacku.

## Etap 06b — wysyłka do KSeF (2026-12-24, ADR-094)

- **O-06b-1**: klient nie był sprawdzony na środowisku testowym MF. Przed produkcją: próba z fikcyjnymi danymi i tokenem testowym od właściciela (test `External`, nigdy w CI).
- **O-06b-2** (**decyzja właściciela**): czy wysyłać automatycznie po wystawieniu faktury. Teraz wysyłkę zawsze zleca człowiek.
- **O-06b-3**: zamknięte w 06c-2 (ADR-099). Zostaje: faktura wysłana zwykłą drogą po dniu wystawienia zostanie w KSeF oznaczona jako offline.
- **O-06b-4**: gdy KSeF nie zwróci już sesji, w której wynik przesłania był niepewny, wysyłka zostaje wstrzymana. Brakuje operacji „uznaj za nieprzesłaną” po sprawdzeniu w Aplikacji Podatnika.
- **O-06b-5**: zamknięte dla faktur offline (06c-2: brak limitu prób przy braku łączności). Zwykłe wysyłki po ok. 7 godzinach awarii nadal trzeba ponowić ręcznie.
- **O-06b-6**: numer KSeF nie trafia do zapisów VAT już rozliczonych (są niezmienne) — potrzebna korekta JPK.
- **O-06b-7**: nie ma zbiorczego UPO sesji, sesji wsadowej ani unieważniania sesji uwierzytelnienia w KSeF przy usunięciu połączenia.
- **O-06b-8**: jedno połączenie na firmę; biuro rachunkowe konfiguruje je osobno u każdego klienta.
- **O-06b-9**: brak przypięcia certyfikatu serwera KSeF (TLS sprawdza system).

## Etap 06c-1 — pobieranie zakupów z KSeF (2026-12-24, ADR-097)

- **O-06c-1-1**: klient nie był sprawdzony na środowisku testowym MF; próba razem z O-06b-1.
- **O-06c-1-2** (**decyzja właściciela**): czy importować faktury od razu do szkiców zakupu. Teraz każdą importuje człowiek.
- **O-06c-1-3**: brak pobierania paczkami (`/invoices/exports`). Przy domyślnych limitach to ok. 60 plików na godzinę, więc duża firma czeka na pierwsze pobranie.
- **O-06c-1-4**: pobieramy tylko faktury, w których firma jest nabywcą (Subject2) — bez ról podmiotu trzeciego i upoważnionego.
- **O-06c-1-5**: faktury RR i PEF są na liście, ale dokument trzeba wprowadzić ręcznie. Faktura w walucie obcej i inne przypadki, których odczyt z 06a nie zna, wymagają poprawek w szkicu albo ręcznego wpisu.
- **O-06c-1-6**: numerów KSeF 36-znakowych (z KSeF 1.0) nie sprawdzamy sumą kontrolną — brak opisu w dokumentacji.
- **O-06c-1-7**: przy powiązaniu z istniejącym dokumentem numer KSeF trzeba dopisać samemu; zatwierdzonego dokumentu nie da się o niego uzupełnić.
- **O-06c-1-8**: numer faktury dłuższy niż 100 znaków (KSeF dopuszcza 256) nie mieści się w dokumencie zakupu.
- **O-06c-1-9**: brak importu i pomijania wielu faktur naraz oraz reguł („ten dostawca → ta kategoria”).
- **O-06c-1-10**: biuro ustawia pobieranie osobno u każdego klienta; brak zbiorczego widoku nowych faktur.

## Etap 06c-2 — tryby offline KSeF (2026-12-24, ADR-099)

- **O-06c-2-1**: nie sprawdzano na środowisku testowym MF (także podpisu KODU II na stronie weryfikacji). Próba razem z O-06b-1.
- **O-06c-2-2**: program nie sprawdza wystawcy ani odwołania certyfikatu Offline i nie porównuje jego podmiotu z firmą.
- **O-06c-2-3**: komunikaty ministerstwa wpisuje człowiek; brak odczytu ze stron MF.
- **O-06c-2-4** (**do potwierdzenia**): przy drugiej korekcie technicznej wysyłamy skrót pierwszego pliku, który dostał nabywca. Dokumentacja nie opisuje tego przypadku.
- **O-06c-2-5** (**do potwierdzenia**): oznaczenie JPK_V7 faktur zwolnionych z przesłania podczas awarii całkowitej — zostaje to z wystawienia.
- **O-06c-2-6**: gdy numer KSeF przyjdzie po rozliczeniu miesiąca, oznaczenie `DI`/`OFF` w wysłanym JPK wymaga korekty zrobionej ręcznie (jak O-06b-6).
- **O-06c-2-7**: komunikaty mają dni, bez godzin. Gdy awaria zaczęła się i skończyła tego samego dnia, program zostawia krótszy termin offline24.
- **O-06c-2-8**: podczas awarii całkowitej fakturę wystawia się poza KSeF bez kodów QR; program nie ma osobnego wydruku ani śladu przekazania jej nabywcy.
- **O-06c-2-9**: biuro wgrywa certyfikat i komunikaty osobno u każdego klienta. Komunikat ministerstwa mógłby być wspólny dla instancji.
- **O-06c-2-10**: brak zbiorczego wystawiania offline.

## Etap 06c-3 — uzgodnienie z KSeF (2026-12-25, ADR-101)

- **O-06c-3-1**: nie sprawdzano na środowisku testowym MF; próba razem z O-06b-1.
- **O-06c-3-2** (**decyzja właściciela**): czy zgłaszać dokumenty zakupu od polskich firm, których nie ma w KSeF. Teraz nie, bo program nie wie, czy sprzedawca musiał przesłać fakturę.
- **O-06c-3-3**: wyłączeń z obowiązku (art. 106ga ust. 2) program nie ocenia; faktura bez NIP nabywcy jest tylko informacją.
- **O-06c-3-4**: zatwierdzonego dokumentu zakupu nie da się uzupełnić o numer KSeF bez anulowania (jak O-06c-1-7), więc różnica zostaje do wyjaśnienia.
- **O-06c-3-5**: dwa równoczesne powiązania dwóch faktur z tym samym dokumentem nie są blokowane w bazie; skutek pokaże uzgodnienie.
- **O-06c-3-6**: historia wyjaśnień nie pokazuje imienia osoby (jest w audycie). Nazw nabywców nie porównujemy, tylko identyfikatory.
- **O-06c-3-7**: brak wyjaśniania wielu różnic naraz i reguł wyłączanych lub zmienianych przez firmę (waga w danych).
- **O-06c-3-8**: biuro uzgadnia każdego klienta osobno; brak zbiorczego widoku różnic.
- **O-06c-3-9**: reguły różnic można dodać w module programu, ale nie w pluginie DLL — kontrakt `Extensions.Abstractions` ich nie obejmuje.

## Etap 10c — JPK_ST (2026-12-24, ADR-096)

- **O-10c-1** (do potwierdzenia): pole G_16 (zaktualizowana kwota odpisów) pomijamy, a G_22 (reklasyfikacja) zawsze ma „2 — nie”; broszura nie wyjaśnia, kiedy mają inną wartość, a karta nie pozwala zmienić KŚT po odpisie.
- **O-10c-2** (do potwierdzenia): stawkę indywidualną (art. 22j) wykazujemy jako metodę liniową „L”, a odpis jednorazowy ze stawką 100%.
- **O-10c-3** (do potwierdzenia z księgową): w odpisach (G_14, G_15) jest pełna kwota odpisu, także część odpisu samochodu ponad limit, która nie jest kosztem.
- **O-10c-4**: grunty i inne środki nieamortyzowane (kod metody „X”) nie mają karty w ewidencji.
- **O-10c-5**: karta przechowuje jeden numer KSeF faktury zbycia; schemat dopuszcza więcej.
- **O-10c-6**: zrobione w 10c-4 — kalendarz pokazuje termin JPK_PKPIR od pierwszego roku obowiązku firmy (rok 2026 dla JPK_V7M, 2027 dla pozostałych); o JPK_ST mówi opis terminu.
- ~~**O-10c-7**~~: zrobione w 16b — wariant wykazu dla ryczałtu (ADR-105).

## Etap 04b — wykaz podatników VAT i VIES (2026-12-24, ADR-095)

- **O-04b-1** (do potwierdzenia u źródła): limity dobowe API wykazu (100/5000/50 000) i odpowiedź po ich przekroczeniu. Strony gov.pl były niedostępne dla programu; wartości są w konfiguracji (`BialaLista:Limit*`).
- **O-04b-2**: nikt nie sprawdził integracji na prawdziwej usłudze wykazu — testy używają atrap. Przed włączeniem wykonać jedno zapytanie na środowisku testowym MF; ochrona ruchu usługi może odrzucać programy.
- **O-04b-3**: plik płaski wykazu (skróty wszystkich rachunków, bez wysyłania NIP do usługi, bez limitu, ok. 200 MB dziennie) jako druga metoda sprawdzania. Tylko on rozpoznaje rachunki wirtualne bez pytania API.
- **O-04b-4**: program nie wie, na który rachunek poszła zapłata — po połączeniu z wyciągami (11b) i poleceniami przelewu (11c) sprawdzać konkretny rachunek na dzień zlecenia. Zawiadomienia ZAW-NR program nie przygotowuje.
- ~~**O-04b-5**~~: zrobione w 04b-2 — ostrzeżenie na fakturze dla nabywcy z UE i lista numerów w informacji VAT-UE. VIES nadal sprawdza się na karcie kontrahenta; program nie pyta sam przy wystawianiu.
- ~~**O-04b-6**~~: zrobione w 04b-2 — pilne powiadomienie dla osób z prawem wpisywania płatności.
- **O-04b-7**: limit dzienny jest wspólny dla instancji i jedna firma może go zużyć (dostęp hamuje tylko limit żądań na użytkownika). Podział limitu między firmy, gdy pojawi się taka potrzeba.
- **O-04b-8**: adres z wykazu jest jednym wierszem — formularz go pokazuje, ale nie rozkłada na pola.
- ~~**O-04b-9**~~: zrobione w 11c — rola aplikacji może przeszyfrować rachunki kontrahentów po rotacji klucza, a test pilnuje tego prawa dla każdej kolumny z szyfrogramem.

## Etap 05e — katalog na fakturze (2026-12-24, ADR-100)

- **O-05e-1**: kod CN z pozycji faktury nie trafia do pliku KSeF (zakres etapu wykluczał zmiany logiki KSeF). Do sprawdzenia w schemacie FA(3) i podjęcia razem ze zmianami w KSeF.
- ~~**O-05e-2**~~: zrobione w 12a-2 — raport `sprzedaz.katalog`.
- **O-05e-3**: katalog ma jedną cenę w jednej walucie; na fakturze w innej walucie cenę wpisuje się ręcznie (bez przeliczania i cenników).
- **O-05e-4**: zmiana metody liczenia albo waluty faktury po wstawieniu pozycji nie przelicza cen — trzeba wybrać pozycję ponownie.
- **O-05e-5**: dokumenty zakupu nie korzystają z wyszukiwarki katalogu.

## Etap 11c — paczki przelewów (2026-12-24, ADR-098)

- **O-11c-1** (do właściciela): plików nie wgrano do żadnego banku — zgodność wynika z dokumentacji. Przed pierwszym użyciem wgrać paczkę na małą kwotę i sprawdzić dane w banku. Z którego banku korzysta firma?
- **O-11c-2**: brak odmian dla Banku Pocztowego i Nest (inny zapis kwoty VAT) oraz dla ING, którego opisu nie udało się pobrać. Dokument PKO BP to wersja 7 i nie opisuje MPP; nowszej nie udało się pobrać.
- **O-11c-3**: budowę rachunku składkowego ZUS potwierdzono tylko na podstawie fragmentów stron zus.pl z wyszukiwarki. Program sprawdza początek numeru, NIP i cyfry kontrolne; środkowych trzech cyfr nie interpretuje.
- **O-11c-4**: symbol dłuższy niż 6 znaków (JPK-V7M, JPK-V7K) nie mieści się w formatach PKO BP i Alior — program odmawia utworzenia takiego pliku.
- **O-11c-5**: brak zbiorczego identyfikatora płatności KSeF i jednego przelewu MPP za wiele faktur.
- **O-11c-6**: w komunikacie MPP numer faktury jest skracany do 35 znaków, a słowa kluczowe (`/VAT/`) zamieniane, żeby nie rozbić komunikatu.
- ~~**O-11c-7**: dzień realizacji nie jest sprawdzany pod kątem weekendów i świąt~~ — zrobione w 11c-6: ostrzeżenie `dzien_wolny` z najbliższym dniem roboczym.
- **O-11c-8**: tylko przelewy w złotych na polskie rachunki; przelewy zagraniczne wymagają innego formatu.
- **O-11c-9**: gdy bank zaksięguje całą paczkę jednym obciążeniem, wyciąg trzeba dopasować ręcznie do kilku płatności.
- **O-11c-10**: gdy zapłata z wyciągu różni się dniem o więcej niż tolerancja parowania, program nie skojarzy jej z płatnością paczki i może zaproponować rozrachunek drugi raz. Widać to po saldzie; automat wymaga wysokiej pewności.
- ~~**O-11c-11**: zapłata VAT nie ma ewidencji wpłat, więc paczka jej nie zapisuje~~ — zrobione w 08d (ADR-116).
- ~~**O-11c-12**~~: zrobione — przy odtwarzaniu starszej kopii kolumna, której w niej nie ma, dostaje wartość domyślną z bazy. Nowa wymagana kolumna musi więc mieć wartość domyślną.
- **O-11c-13** (do właściciela): domyślne 30 dni „nowego rachunku” i to, które wyniki są błędem, a które ostrzeżeniem.

## Etap 24 — faktury cykliczne (2026-12-25, ADR-104)

- **O-24-1** (do właściciela): faktura wystawiona automatycznie czeka na ręczne wysłanie do KSeF. Program nie sprawdza, czy wysłano ją tego samego dnia. Czy dodać osobne przypomnienie?
- **O-24-2**: obowiązek podatkowy z art. 19a ust. 5 pkt 4 ustawy o VAT (m.in. najem, media, ochrona, stała obsługa prawna i biurowa) powstaje z chwilą wystawienia faktury. Program tego nie modeluje — tak samo jak przy fakturach ręcznych (O-05a2-6).
- **O-24-3**: usługa ciągła bez terminów płatności dłużej niż rok (art. 19a ust. 3) nie ma osobnej obsługi. Data przychodu w PIT dla usług okresowych — O-07a2-4.
- **O-24-4**: gdy firma ma na fakturze wymagane pole własne bez wartości domyślnej, harmonogram nie potrafi go wypełnić.
- **O-24-5**: tylko zwykłe faktury sprzedaży — bez zaliczkowych, korekt i dokumentów zakupu.
- **O-24-6** (do właściciela): operator biura bez członkostwa w firmie klienta nie włączy automatu. Czy ma móc to zrobić za zgodą klienta?
- **O-24-7**: biuro nie ma zbiorczego widoku harmonogramów wszystkich klientów; ogląda je po przełączeniu firmy.

## Etap 12a-2 — raporty (2026-12-25, ADR-102)

- **O-12a2-1**: sprzedaż według kontrahenta grupuje po nazwie i NIP z faktury, więc zmiana nazwy klienta daje dwa wiersze.
- **O-12a2-2**: tabela wyniku i edytor raportu nie mają „Dostosuj widok” (`IUkladZasob`) — kolumny zmienia się w samym raporcie. Wbudowanego raportu nie można skopiować do własnego.
- **O-12a2-3**: zrobione w 12a-3 — źródła środków trwałych i odpisów, przebiegu pojazdów, składek i wpłat ZUS, zaliczek i wpłat PIT, ryczałtu, wpłat VAT i transakcji bankowych. Rachunek firmy przy transakcjach bankowych zrobiony w 12a-4. Zostaje: pola własne ma tylko źródło kontrahentów.
- **O-12a2-4**: edytor pokazuje nazwy i nagłówki po polsku i angielsku. Inne języki ustawia się przez plik albo API; edycja ich nie usuwa.
- **O-12a2-5**: dodatkowe filtry są łączone wyłącznie przez „i”; nie ma grup „lub” ani kolumn wyliczanych.
- **O-12a2-6** (do właściciela): czy `raporty.wrazliwe` ma pozostać tylko u właściciela i czy księgowość ma domyślnie zmieniać raporty firmy (`raporty.firmowe`).
- **O-12a2-7**: agent (MCP, klucz API) nie układa raportów, tylko je czyta i uruchamia.
- **O-14b-1**: zrobione w 14b-2 (ADR-106): dane wolumenowe, przegląd zapytań, indeksy, bufor reguł, metryki i retencja kolejki. Zostają punkty niżej.
- **O-14b-2**: `rodo/moje-dane` ok. 0,6 s przy 10 tys. wpisów audytu użytkownika (7,5 MB JSON) — ponad budżet 400 ms, przyjęte, bo to rzadki eksport; przy większych danych przenieść do zadania w tle.
- **O-14b-3**: uzgodnienie KSeF i salda rozrachunków wczytują wszystkie wiersze zakresu; przy kilkunastu tysiącach dokumentów policzyć w SQL.
- **O-14b-4**: skrypty k6 nie były uruchomione (brak k6 w sesji); zmierzone są tylko odczyty (`przeglad.mjs`), bez zapisów, importu wyciągu i ruchu równoległego.
- **O-14b-5**: wielkość puli i limity czasu Npgsql są domyślne (100 połączeń, 30 s); ustawia się je w `ConnectionStrings:App`. Dobrać po pomiarze ruchu równoległego.
- **O-14b-6**: blokada głowy łańcucha audytu nie była mierzona przy wielu równoległych zapisach jednej firmy.

## Etap 16b — JPK_EWP (2026-12-29, ADR-105)

- **O-16b-1** (do potwierdzenia z księgową albo KAS): zapis z kilkoma stawkami daje w pliku kilka wierszy z tą samą liczbą porządkową. Broszura mówi tylko, że kolumna 1 to numer kolejny zapisu.
- **O-16b-2**: przychodów sprzed prowadzenia ewidencji w programie (stan początkowy) nie ma w pliku. Przed złożeniem za rok trzeba je dopisać do ewidencji; brak importu takich zapisów.
- **O-16b-3**: kalendarz nie pokazuje osobno terminu JPK_ST — jest tylko w opisie terminu JPK_EWP i JPK_PKPIR.
- **O-16b-4**: pliku nie sprawdzono na bramce MF ani w kliencie JPK — razem z 07d.
- **O-16b-5**: roku bez żadnego przychodu nie da się wykazać, bo schemat wymaga co najmniej jednego wiersza. Do sprawdzenia, czy wtedy składa się plik.

## Etap 25 — Raport zgodności dla kontroli (2026-12-30, ADR-108)

- **O-25-1**: PDF księgi i ewidencji pochodzi z ogólnego eksportera raportów (tabela z powtarzanym nagłówkiem), a nie z urzędowego układu księgi. Do sprawdzenia czytelność wydruku 17/19 kolumn na papierze i ewentualny szablon dedykowany.
- **O-25-2**: urzędowe poświadczenie odbioru JPK (UPO) trafi do pakietu razem z wysyłką JPK (07d, V-28). Dziś „potwierdzenie” to status, data wysyłki i numer referencyjny z archiwum JPK.
- **O-25-3** (do właściciela): podpis pakietu to HMAC z kluczem firmy — wykrywa zmiany, ale poprawność potwierdzi tylko system firmy, nie osoba trzecia. Czy dodać podpis asymetryczny (klucz firmy, certyfikat X.509) albo kwalifikowany podpis/pieczęć elektroniczną (wymaga dostawcy usługi zaufania i decyzji, kto podpisuje)?
- **O-25-4**: pakiet jest budowany w pamięci i trzymany w bazie (domyślnie do 128 MiB, 72 h). Dla dużych firm potrzebny magazyn zewnętrzny (S3/lokalny dysk jak `IBackupSink`) i budowa strumieniowa.
- **O-25-5**: miesiąc częściowo objęty okresem trafia do księgi i ewidencji VAT w całości; JPK i KSeF są dobierane po dacie wystawienia, audyt po czasie zdarzenia w UTC (nie w czasie polskim). Do decyzji, czy dokładne granice dni mają obowiązywać także w księdze.
- **O-25-6**: nie ma jeszcze sekcji z deklaracjami (VAT-7, PIT), ZUS, rozrachunkami, kopiami faktur w PDF i załącznikami-dowodami. Każda to nowa klasa `IComplianceSection` (bez edycji istniejących plików); załączniki wymagają decyzji o retencji i RODO (O-13a-9).
- **O-25-7**: raporty w pakiecie działają bez uprawnień wrażliwych (`raporty.wrazliwe`), więc kolumny z danymi wrażliwymi są pominięte. Do potwierdzenia z audytorem, czy to wystarcza.
- **O-25-8**: ekran SPA `/raport-zgodnosci` zrobiony (25b: zlecenie z wyborem okresu i sekcji, lista z odświeżaniem w toku, pobranie, sprawdzenie zapisu, weryfikacja przesłanej kopii). Zostaje: edytor układu na tym ekranie (ekran jest ręczny, nie z metadanych), pozycja w menu, e2e na stacku, ekran nie obsługuje okna step-up poza globalnym interceptorem (do sprawdzenia w przeglądarce). Narzędzia MCP powstały z OpenAPI (zlecenie i pobranie wymagają step-up — agent ich nie wykona bez świeżego potwierdzenia); weryfikacja przesłanej kopii jest wykluczona. Klucze API nie mają dostępu do tych endpointów (poza allowlistą).
- **O-25-9**: zapis zlecenia z kluczem podpisu zostaje po wygaśnięciu pliku bez terminu; polityka usuwania takich zapisów razem z retencją (V-16). Test limitu rozmiaru pakietu na dużym wolumenie nie został wykonany.
- **O-20-1**: zrobione w 13a-3 — kontrola „Skany zakupów” zgłasza zatwierdzone zakupy bez pliku (bez faktur z KSeF i dowodów wewnętrznych), gdy firma dodała plik choć do jednego zakupu.
- **O-20-2**: nie ma kontroli kosztów podejrzanych o charakter prywatny; wymaga reguł i etapu 17b.
- **O-20-3**: zrobione w 20b — kontrola `limit_ryczaltu` (obecny i następny rok) i `pojazdy` (braki w kartach, samochody bez karty). Zostaje limit kwartalnych wpłat ryczałtu, widoczny dziś tylko na ekranie rozliczenia.
- **O-20-4** (do właściciela): czy błędy mają blokować zamknięcie miesiąca albo zatwierdzenie VAT. Dziś tylko informują.
- **O-20-5**: zrobione w 20c — kontrola `zgodnosc_ksiegi` porównuje kwoty zapisu z dokumentem i zgłasza zapisy usunięte lub wystornowane, a ręczny zapis z numerem dokumentu i tym samym kontrahentem zdejmuje sprawę z listy. W 20d to samo dla ewidencji przychodów ryczałtu (`zgodnosc_ewidencji`): porównuje sumę przychodu, bez podziału na stawki, bo stawkę można zmienić świadomie.
- **O-21-1**: symulator nie przenosi strat na następne lata i nie liczy wartości pieniądza w czasie (mówi o tym w wyniku).
- **O-21-2** (do sprawdzenia): podstawa VAT przy leasingu finansowym — przyjęto wszystkie opłaty razem z odsetkami, płatne przy odbiorze. Podział na towar i usługę finansową zależy od umowy.
- **O-21-3**: limit kosztu aut w opłatach leasingu i najmu zaokrągla się osobno dla każdej opłaty. Sprawdzone 2027-01-01: różnica to najwyżej pół grosza na opłatę (do 30 gr przy 60 ratach). Liczenie narastające zależałoby od kolejności wpisywania faktur, więc zostaje.
- **O-21-4**: nie można zapisać założeń zakupu jako scenariusza ani porównać dwóch różnych rzeczy.

## Naprawa kopii zapasowej (2027-01-01)

- **Błąd:** po odtworzeniu kopii część odwołań wskazywała stare ID: dokument i zapis w rejestrze auto-księgowania, dokument źródłowy zapisu KPiR, zapisy przy odpisach, fakturach kasowych i ewidencjach sprzedaży, pozycje pism windykacyjnych. Ponowne księgowanie albo naliczenie odpisu mogło wtedy dodać drugi zapis. Wrażliwe pola własne środków trwałych były w archiwum nieczytelne po odtworzeniu.
- **Naprawa:** restore zamienia ID także wewnątrz kolumn jsonb (`OdwolaniaJson`), brakujące kolumny są zadeklarowane, a test `BackupCompletenessTests` pilnuje, żeby każda kolumna uuid była zadeklarowana. Format archiwum się nie zmienił, więc starsze kopie odtwarzają się poprawnie.
- **O-KOPIA-1**: firmy odtworzone z kopii przed tą naprawą mają nadal stare ID. Trzeba odtworzyć je jeszcze raz z tej samej kopii; program nie naprawia ich sam.

## Etap 10a-3 — automat odpisów i raporty środków trwałych (2027-01-01)

- **O-10a3-1** Automat nalicza tylko poprzedni miesiąc. Gdy brakuje wcześniejszego odpisu, powiadamia i czeka, bo zaległy odpis zmienia zamknięte rozliczenia i decyduje o nim człowiek.
- **O-10a3-2** Zapis automatu zostaje w buforze; automatycznego księgowania nie ma.
- **O-10a3-3** Raport ewidencji pokazuje stawkę obowiązującą dziś, a nie historię jej zmian.

## Etap 10b-2 — korekta VAT od zakupu samochodu (2027-01-01)

- **O-10b2-1** (do potwierdzenia z księgową): skutku korekty w PIT (przychód albo koszt, zmiana wartości początkowej) program nie księguje.
- **O-10b2-2** Korekta dotyczy tylko podatku z faktury zakupu. Ulepszenia samochodu i zakup podzielony na kilka faktur trzeba wpisać na karcie jako jedną sumę.
- **O-10b2-3** Proporcji sprzedaży opodatkowanej i zwolnionej (art. 90b ust. 5) program nie uwzględnia: korekta zakłada pełne prawo do odliczenia.
- **O-10b2-4** Próg 15 000 zł porównujemy z wartością samochodu z karty, a przepis mówi o wartości początkowej. Dla zwykłego zakupu to ta sama kwota.

## Etap 10b-3 — umowa leasingu (2027-01-01)

- **O-10b3-1** Harmonogramu nie można poprawić ręcznie ani zmienić raty w trakcie umowy (np. po zmianie WIBOR-u). Kwoty z faktury i tak wpisuje się w zakupie.
- **O-10b3-2** Leasing maszyn i innych rzeczy niż pojazdy nie ma harmonogramu. Limitu tam nie ma, więc cała rata jest kosztem.
- **O-10b3-3** Leasing finansowy: samochód amortyzuje korzystający, więc przyjmuje się go do środków trwałych; harmonogramu odsetek brak.
- **O-10b3-4** Zrobione w 10b-4: „Wpisz fakturę” przy racie otwiera zakup z podziałem. Zakup wczytany z KSeF albo z pliku nadal trzeba podzielić ręcznie.
