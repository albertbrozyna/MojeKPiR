# MojeKPiR — master prompt dla Claude Code

## 0. Jak tego użyć (dla Ciebie, nie dla Claude'a)

1. Utwórz pusty katalog repo, wejdź w niego i uruchom `claude` w **Plan mode** (Shift+Tab).
2. Wklej **całą sekcję "CZĘŚĆ A"** jako pierwszą wiadomość. Ona każe Claude'owi samemu rozbić się na pliki: `CLAUDE.md`, `docs/SPEC.md`, `docs/PLAN.md`, `docs/PROGRESS.md`.
3. Po zatwierdzeniu planu pracujesz **jeden etap = jedna sesja**: `/clear`, wklej **PROMPT ETAPU** (CZĘŚĆ C) z numerem etapu.
4. Do planowania użyj mocniejszego modelu (Opus), do implementacji zwykle wystarczy Sonnet.
5. Commity są Twoje: w `CLAUDE.md` jest zakaz `Co-Authored-By` i stopek o Claude.

---

# CZĘŚĆ A — PROMPT STARTOWY (wklej do Claude Code)

Jesteś senior .NET developerem i architektem oprogramowania. Razem zbudujemy **MojeKPiR**: system księgowo-podatkowy dla **jednoosobowej działalności gospodarczej (JDG) w Polsce**. Najpierw backend, kompletny i produkcyjnej jakości. Frontend będzie osobnym projektem później.

**Na tym etapie NIE piszesz jeszcze kodu aplikacji.** Zrób dokładnie to:

1. Zapisz sekcje 1–14 poniżej do `docs/SPEC.md` (bez zmian merytorycznych).
2. Zapisz sekcję 15 do `CLAUDE.md` w korzeniu repo (to Twoja stała pamięć projektu).
3. Wykonaj PROMPT PLANISTY z sekcji 16 i zapisz wynik do `docs/PLAN.md`.
4. Utwórz pusty `docs/PROGRESS.md` (tabela: etap, status, data, uwagi) oraz katalog `docs/adr/`.
5. Zatrzymaj się i czekaj na moją akceptację planu.

---

## 1. Cel i zakres

System dla jednego przedsiębiorcy (z możliwością obsługi wielu firm, patrz sekcja 5), który pozwala **samodzielnie i zgodnie z prawem** prowadzić księgowość uproszczoną: wystawiać i odbierać faktury (KSeF), księgować do KPiR, rozliczać VAT i podatek dochodowy, generować pliki JPK, pilnować terminów, ZUS i środków trwałych.

**Poza zakresem (v1):** pełne księgi handlowe, kadry i płace pracowników, e-ZUS (wysyłka), wysyłka PIT/CIT do e-Deklaracji. Mają być jednak **punkty rozszerzeń** (sekcja 9), żeby dodać je później bez przebudowy.

**Forma opodatkowania obsługiwana w v1:** skala (12%/32%) i liniowy (19%). **Ryczałt** jako moduł dodawany w jednym z późniejszych etapów (własna ewidencja przychodów, JPK_EWP). Architektura ma to uwzględniać od początku.

## 2. Wymagania pozaprawne (nienegocjowalne)

- **.NET 10 (LTS)**, C# 14, nullable reference types włączone, `TreatWarningsAsErrors`, analizatory (`Microsoft.CodeAnalysis.NetAnalyzers`, Roslynator lub podobny), `Directory.Build.props`, `Directory.Packages.props` (Central Package Management), `global.json`.
- **Baza: PostgreSQL** (darmowa, działa wszędzie). Dostęp przez **EF Core 10 + Npgsql**. Zapytania odczytowe mogą używać Dappera, ale za abstrakcją.
- **Przenośność jest wymaganiem nr 1:** ta sama aplikacja ma działać (a) lokalnie jako instalka/`docker compose`, (b) w chmurze (Azure Container Apps / dowolny Kubernetes / VPS) **bez zmian w kodzie**, tylko konfiguracją. Szczegóły w sekcji 6.
- **Bezpieczeństwo jest cechą nadrzędną:** sekcja 7. Przy konflikcie wygodna implementacja kontra bezpieczeństwo, wygrywa bezpieczeństwo.
- **Clean Architecture, cztery warstwy**, w domenie pełny **DDD**: sekcja 3 i 4.
- **Rozszerzalność przez dodawanie, nie edycję (Open/Closed):** sekcja 9. Dodanie przycisku w UI, nowej akcji, nowego typu dokumentu, nowej reguły podatkowej czy zmiana bazy/storage nie mogą wymagać przebudowy istniejącego kodu.
- **Wiele tenantów** na jednej bazie: sekcja 5.
- Wszystko po angielsku w kodzie (nazwy klas, metod, komentarze techniczne). **Terminologia domenowa po polsku tam, gdzie to termin prawny** (np. `Kontrahent`, `KsiegaPrzychodowIRozchodow`) albo angielski odpowiednik z glosariuszem w `docs/GLOSSARY.md`. Wybierz jedną konwencję i trzymaj ją konsekwentnie (decyzja w ADR-001).

## 3. Architektura: cztery warstwy

```
src/
  MojeKpir.Domain/          # DDD: brak zależności od czegokolwiek poza BCL
  MojeKpir.Application/     # use case'y (CQRS), porty (interfejsy), pipeline behaviors
  MojeKpir.Infrastructure/  # adaptery: EF Core, KSeF, storage, e-mail, AI, czas, sekrety
  MojeKpir.Api/             # ASP.NET Core: endpointy, auth, middleware, composition root
tests/
  MojeKpir.Domain.UnitTests/
  MojeKpir.Application.UnitTests/
  MojeKpir.Infrastructure.IntegrationTests/   # Testcontainers (PostgreSQL)
  MojeKpir.Api.IntegrationTests/              # WebApplicationFactory
  MojeKpir.Architecture.Tests/                # NetArchTest / ArchUnitNET
  MojeKpir.Security.Tests/                    # izolacja tenantów, authz, nagłówki
```

**Reguły zależności (egzekwowane testami architektury, build ma się wywalić przy naruszeniu):**
- `Domain` → nic. `Application` → `Domain`. `Infrastructure` → `Application` (+`Domain`). `Api` → `Application` i `Infrastructure` (tylko w composition root).
- Żadnych typów EF Core, ASP.NET ani JSON w `Domain`/`Application`.
- Encje domenowe nie są DTO. Mapowanie ręczne lub **Mapperly** (source generator).

**Modularność wewnątrz warstw:** kod grupuj **per moduł biznesowy** (`Faktury`, `Kpir`, `Vat`, `Ksef`, …), a nie per typ techniczny. Moduły komunikują się przez **zdarzenia domenowe/integracyjne** i publiczne interfejsy, nie przez sięganie do cudzych encji (modularny monolit gotowy do ewentualnego wydzielenia).

## 4. DDD: wymagania szczegółowe

- **Bounded contexts / moduły:** `Identity & Tenancy`, `Firma`, `Kontrahenci`, `Dokumenty` (faktury i inne dowody), `Ksef`, `Kpir`, `Vat`, `PodatekDochodowy`, `Zus`, `SrodkiTrwale`, `Pojazdy`, `Platnosci`, `Raporty`, `Kalendarz`, `Powiadomienia`, `Zalaczniki`, `Audyt`, `Ai` (opcjonalny plugin).
- **Agregaty** małe, z niezmiennikami chronionymi w konstruktorze/metodach (brak publicznych setterów). Odwołania między agregatami **tylko po ID**. Przykłady: `Faktura` (z pozycjami), `WpisKpir`, `OkresRozliczeniowy` (otwarty/zamknięty/zablokowany), `SrodekTrwaly` (plan amortyzacji), `Kontrahent`, `Firma`.
- **Value Objects (rekordy, niemutowalne, z walidacją):** `Money` (decimal + waluta, jawna polityka zaokrągleń `MidpointRounding.AwayFromZero`, **nigdy `double`/`float`**), `Nip` (suma kontrolna), `Regon`, `Iban`, `NumerKsef`, `StawkaVat`, `OkresPodatkowy`, `NumerDokumentu`, `Adres`, `ProcentOdliczenia`.
- **Zdarzenia domenowe** (`FakturaZaksiegowana`, `OkresZamkniety`, `FakturaWyslanaDoKsef`, …) zbierane w agregacie i publikowane po commit transakcji (**Transactional Outbox**, patrz niżej).
- **Domain Services** i **Specifications** dla reguł wielo-agregatowych (np. czy koszt jest uznawalny, ile VAT można odliczyć).
- **Reguły podatkowe jako dane z datą obowiązywania** (`ZestawReguł` z `ObowiazujeOd/Do`): stawki, progi, limity (samochody, gotówka, zwolnienie z VAT, ulgi), terminy. Rozwiązywane przez `IRuleSetResolver.For(data)`. Zmiana przepisów = nowy rekord danych + test, a nie edycja logiki. **Wartości podaj z oficjalnych źródeł i zweryfikuj je, nie zgaduj z pamięci** (sekcja 14).
- **Czas przez `TimeProvider`**, daty kalendarzowe jako `DateOnly`. Zero `DateTime.Now`.
- **Księgowość jest append-only:** zaksięgowanego wpisu się nie edytuje, tylko **koryguje storno/korektą**. Zamknięty okres jest niemodyfikowalny (z kontrolowanym, audytowanym odblokowaniem).

## 5. Multi-tenancy

- **Tenant = Firma (podmiot gospodarczy).** Użytkownik może mieć dostęp do wielu tenantów (np. księgowa obsługująca klientów) z **rolą per tenant** (`Owner`, `Accountant`, `Viewer`, `Auditor`).
- **Model:** jedna baza, jedna schema, kolumna `TenantId` w każdej tabeli tenantowej.
- **Obrona w głąb (wszystkie trzy warstwy):**
  1. `ITenantContext` wyznaczany z claimów tokenu, nigdy z body/query.
  2. **EF Core global query filters** po `TenantId` + interceptor ustawiający `TenantId` przy zapisie i **blokujący zapis do obcego tenanta**.
  3. **PostgreSQL Row Level Security** (`SET app.current_tenant` na połączeniu), włączona jako defense-in-depth, z osobnym użytkownikiem DB bez `BYPASSRLS` dla aplikacji.
- Jawny, audytowany mechanizm `IgnoreTenantFilter` tylko dla zadań systemowych (migracje, joby administracyjne).
- **Testy izolacji są obowiązkowe** (projekt `Security.Tests`): dla każdego endpointu i agregatu sprawdź, że tenant A nie widzi, nie zmienia i nie wnioskuje istnienia danych tenanta B (zwracaj 404, nie 403).
- Klucze szyfrowania i storage **izolowane per tenant** (prefiks/kontener, osobny klucz DEK).
- Design przygotuj tak, żeby dało się później przenieść wybranego tenanta do osobnej bazy (tenant → connection string przez `ITenantConnectionResolver`), ale **nie implementuj tego teraz**.

## 6. Przenośność: lokalnie i chmura

Wszystko, co dotyka świata zewnętrznego, jest **portem (interfejs w Application) + wymienialnymi adapterami w Infrastructure**, wybieranymi konfiguracją:

| Port | Adaptery (minimum) |
|---|---|
| `IFileStorage` | system plików, Azure Blob, S3/MinIO |
| `ISecretStore` / `IKeyProvider` | plik + ASP.NET Data Protection (lokalnie), Azure Key Vault |
| `IEmailSender` | SMTP (Mailpit lokalnie), Azure Communication Services / SendGrid |
| `IClock` (`TimeProvider`) | systemowy, testowy |
| `IBackgroundJobs` | Quartz.NET (in-process, persystencja w PostgreSQL) |
| `IKsefGateway` | prawdziwe API KSeF 2.0, środowisko testowe, fake do testów |
| `IBankStatementImporter` | CSV/MT940 per bank (rejestr importerów) |
| `ITextExtractor` (AI/OCR) | Ollama (lokalny LLM), Azure OpenAI, no-op |
| `INotificationChannel` | e-mail, webhook, in-app |

Zasady:
- **Konfiguracja 12-factor:** zmienne środowiskowe + `appsettings.{Env}.json`, walidacja opcji przy starcie (`ValidateOnStart`), **zero sekretów w repo**.
- **Stateless API** (można skalować poziomo): sesje/stan w bazie, klucze Data Protection persystowane, joby z blokadą rozproszoną.
- **Dostawca bazy za konfiguracją** (`Database:Provider`). Funkcje specyficzne dla PostgreSQL (RLS, `jsonb`) izoluj w `IDbProviderStrategy`. **Tryb lokalny single-user z SQLite** to etap opcjonalny. Zanim go ruszysz, napisz ADR z kosztami (osobne migracje, brak RLS).
- **Trzy tryby uruchomienia, każdy z gotowym artefaktem:**
  1. `docker compose up` (API + PostgreSQL + MinIO + Mailpit + opcjonalnie Ollama), wersja "zainstaluj u siebie".
  2. Obraz kontenera do chmury + szablon **Terraform** (Azure Container Apps, PostgreSQL Flexible Server, Key Vault, Blob) w `infra/`. Etap późny.
  3. Self-contained publish (Windows/Linux) jako usługa. Etap opcjonalny.
- Migracje EF jako **migration bundle** uruchamiany osobno od API (init container / krok wdrożenia). Aplikacja **nie** migruje bazy sama w produkcji.
- Health checks (`/health/live`, `/health/ready`), **OpenTelemetry** (traces, metrics, logs) z eksportem OTLP, **Serilog** ze strukturalnymi logami.

## 7. Bezpieczeństwo (traktuj jak wymaganie funkcjonalne)

Standardy odniesienia: **OWASP ASVS poziom 2**, **OWASP API Security Top 10**, RODO.

**Tożsamość i dostęp**
- ASP.NET Core Identity (lub OpenIddict, jeśli uzasadnisz w ADR) + **JWT krótkożyjące + refresh token rotowany** (z wykrywaniem reuse) albo cookie `HttpOnly; Secure; SameSite` dla przyszłego BFF.
- Hasła: Argon2id lub PBKDF2 z aktualnymi parametrami, sprawdzanie haseł wyciekłych (k-anonymity HIBP, opcjonalnie), polityka długości.
- **MFA TOTP** (obowiązkowe dla ról `Owner`/`Accountant` do konfiguracji), kody odzyskiwania, blokada konta po nieudanych próbach, anty-enumeracja użytkowników.
- **Autoryzacja oparta na politykach i uprawnieniach** (`permission:faktury.zatwierdz`), sprawdzana w Application (pipeline behavior), a nie tylko na endpointach. Zasada najmniejszych uprawnień. Deny by default.

**API**
- Walidacja wejścia na granicy (FluentValidation), limity rozmiarów, `ProblemDetails` (RFC 9457) **bez wycieku szczegółów wewnętrznych**.
- **Rate limiting** (wbudowany middleware, per IP/user/tenant), **CORS** z whitelistą, **nagłówki bezpieczeństwa** (HSTS, CSP, X-Content-Type-Options, Referrer-Policy, Permissions-Policy), wymuszony HTTPS.
- **Idempotency-Key** dla operacji tworzących i wysyłających (faktura, wysyłka do KSeF), **optymistyczna współbieżność** (ETag/`xmin`/rowversion).
- Brak masowego przypisania (mass assignment): osobne modele wejściowe, nigdy encje.
- Upload: whitelista typów po sygnaturze (magic bytes), limit rozmiaru, losowe nazwy plików, skan antywirusowy jako port (`IMalwareScanner`, adapter ClamAV opcjonalnie), pliki serwowane z `Content-Disposition: attachment`.

**Dane**
- **Szyfrowanie w spoczynku** pól wrażliwych (tokeny/certyfikaty KSeF, numery rachunków): **envelope encryption** (DEK per tenant szyfrowany KEK z `IKeyProvider`), rotacja kluczy.
- Szyfrowane backupy, TLS do bazy, **brak danych wrażliwych w logach** (destrukturyzacja z maskowaniem, testy tego).
- **Audit log append-only** (kto, kiedy, co, z jakiego IP, przed/po), łańcuch hashy dla wykrywania manipulacji. Oddzielny od logów technicznych.
- **RODO:** eksport danych tenanta (maszynowo czytelny), anonimizacja/usunięcie z poszanowaniem obowiązku przechowywania ksiąg (5 lat od końca roku podatkowego), rejestr czynności przetwarzania w docs.

**Łańcuch dostaw i proces**
- CI: **CodeQL**, `dotnet list package --vulnerable`, **Dependabot**, skan sekretów (gitleaks), skan obrazu (**Trivy**), **SBOM** (CycloneDX). Build kontenera jako non-root, read-only filesystem, minimalny obraz.
- **Model zagrożeń (STRIDE)** w `docs/THREAT-MODEL.md`, aktualizowany przy każdym etapie dotykającym nowej powierzchni ataku.
- **Moduł AI:** traktuj tekst z faktur i załączników jako **niezaufany** (prompt injection). Model **tylko proponuje**, człowiek zatwierdza, wywołania narzędzi tylko z whitelisty i w kontekście tenanta/uprawnień użytkownika, strukturalne wyjście walidowane schematem, brak automatycznego księgowania z wyjścia modelu.

## 8. Zakres funkcjonalny (kompletna lista, nic nie pomijaj)

Dla **każdej** pozycji: komendy, zapytania, walidacje, zdarzenia, endpointy, uprawnienia, testy, wpis w audycie.

**8.1 Tożsamość i tenancy**
Rejestracja/logowanie, odzyskiwanie hasła, MFA, zarządzanie sesjami i urządzeniami, zaproszenia do firmy z rolą, przełączanie kontekstu firmy, zarządzanie rolami i uprawnieniami, klucze API (scoped, hashowane, z wygasaniem).

**8.2 Firma**
Profil (NIP, REGON, nazwa, adres, PKD, rachunki bankowe), forma opodatkowania z historią zmian i datą obowiązywania, status VAT (czynny/zwolniony), okres rozliczeń VAT (miesięczny/kwartalny), rozliczenia PIT (miesięcznie/kwartalnie), ulgi (np. ulga na start, Mały ZUS Plus), rok podatkowy, saldo/stan początkowy przy wejściu do systemu, konfiguracja numeracji dokumentów.

**8.3 Kontrahenci**
CRUD z walidacją NIP, wyszukiwanie, **weryfikacja na Białej Liście VAT** (adapter, z cache i trybem offline), VIES dla UE, historia zmian danych, oznaczenia (dostawca/odbiorca), rachunki bankowe kontrahenta, ostrzeżenie o rachunku spoza białej listy.

**8.4 Dokumenty**
- Faktury sprzedaży: VAT, korekty (in plus/in minus), zaliczkowe i końcowe, proforma (niezaksięgowana), waluty obce z kursem NBP z dnia poprzedzającego (adapter), MPP (split payment), odwrotne obciążenie, WDT/WNT/eksport/import usług (podstawy), stawki 23/8/5/0/zw/np.
- Dokumenty zakupu: faktury (z KSeF i ręczne), rachunki, paragony z NIP, dowody wewnętrzne, noty księgowe, wyciągi, umowy zlecenia/o dzieło (jako dowód kosztu).
- **Rejestr typów dokumentów** (rozszerzalny): każdy typ opisuje swoje pola, walidacje, reguły księgowania i dostępne akcje.
- Statusy i cykl życia (szkic → zatwierdzony → zaksięgowany → rozliczony/zapłacony → skorygowany), numeracja bez luk, generowanie PDF (port `IPdfRenderer`, wersja do wydruku i wizualizacja KSeF), szablony, wysyłka e-mailem, duplikaty (wykrywanie), załączniki.

**8.5 KSeF**
Uwierzytelnianie (token i certyfikat), pobieranie faktur zakupowych (inkrementalne, z kontynuacją), wysyłka sprzedażowych w schemacie **FA(3)**, UPO, statusy sesji, **tryb offline24 / awaryjny**, ponawianie z backoffem i dead-letter, mapowanie FA(3) ↔ model domenowy, walidacja XSD przed wysyłką, przechowywanie XML źródłowego (niemutowalne), numer KSeF na dokumencie i we wpisie KPiR, rozbieżności/uzgodnienia (co jest w KSeF, a czego nie ma w księdze), środowiska test/demo/prod przełączane konfiguracją.

**8.6 KPiR**
Zapisy według **aktualnego wzoru z załącznika do rozporządzenia MF obowiązującego od 2026 r.** (z kolumnami na numer KSeF i identyfikator kontrahenta; **pobierz i zaimplementuj dokładnie wg oficjalnego wzoru**), automatyczne księgowanie z dokumentów (reguły + ręczna korekta kolumny), **bufor** (zapisy robocze) → księga główna, numeracja ciągła, **zamknięcie miesiąca/roku**, storno i korekty, **spis z natury i remanent** początkowy/końcowy, przychody i koszty memoriałowe/kasowe zgodnie z przepisami, koszty uzyskania przychodów (uznawalne/nieuznawalne, limity), **wydruk/eksport księgi** (PDF, CSV) zgodny ze wzorem, **JPK_PKPIR** (generacja zgodna z XSD, walidacja, archiwizacja wysłanych plików), blokada edycji zamkniętych okresów.

**8.7 VAT**
Ewidencja sprzedaży i zakupów, odliczenia **100% / 50% / 0%** (pojazdy mieszane, wg przepisów), kasowy VAT, korekty VAT, **JPK_V7M / JPK_V7K** (generacja, kody GTU/procedur/oznaczeń, walidacja XSD), VAT-UE (informacja podsumowująca), deklaracja VAT-7(K) w ramach V7, rozliczenie kwoty do wpłaty/zwrotu, **monitoring limitu zwolnienia z VAT** i ostrzeżenia, przeniesienie nadwyżki.

**8.8 Podatek dochodowy**
Zaliczki miesięczne/kwartalne (skala, liniowy), uwzględnienie składek zdrowotnej i społecznych zgodnie z formą opodatkowania, kwota wolna/kwota zmniejszająca, progi, straty z lat ubiegłych, ulgi, **symulator porównujący skalę / liniowy / ryczałt** na danych firmy, projekcja roczna (nie pełne PIT-36/36L w v1, ale model danych je umożliwia), eksport danych pod roczne zeznanie.

**8.9 ZUS**
Kalendarz i wyliczenie składek (pełne, preferencyjne, Mały ZUS Plus, ulga na start), składka zdrowotna wg formy opodatkowania, historia opłaconych składek powiązana z płatnościami bankowymi, przypomnienia. Dane o stawkach i podstawach jako reguły z datą obowiązywania. (Bez wysyłki do ZUS.)

**8.10 Środki trwałe i WNiP**
Ewidencja i wykaz, klasyfikacja (KŚT), metody amortyzacji (liniowa, jednorazowa/de minimis, degresywna), plany i naliczenia miesięczne, zmiany wartości, likwidacja/sprzedaż, **JPK_ST**, powiązanie z fakturą zakupu i wpisem KPiR (kolumna wg wzoru).

**8.11 Pojazdy**
Ewidencja pojazdów, sposób użytkowania (firmowy/mieszany), **limity i proporcje odliczeń** (VAT 50/100, koszty 20/75/100% — **z danych obowiązujących, zweryfikowanych**), leasing (opłata wstępna, raty, wykup), **ewidencja przebiegu** (wymagana przy odliczeniu 100% VAT), limit wartości dla amortyzacji i składek leasingowych.

**8.12 Płatności i rozrachunki**
Zobowiązania i należności, statusy płatności, **import wyciągów** (CSV/MT938, rejestr parserów per bank), **automatyczne parowanie** płatności z dokumentami (kwota, numer, kontrahent, tytuł) z oceną pewności, ręczne dopasowanie, płatności częściowe, noty odsetkowe i wezwania do zapłaty (szablony), kontrola **limitu płatności gotówkowych** w kosztach (wartość z reguł), generowanie **paczek przelewów** (np. format Elixir-O) z ostrzeżeniem o Białej Liście i MPP.

**8.13 Raporty**
Przychody/koszty (okres, kontrahent, kategoria), wynik finansowy (P&L uproszczony), cashflow, **należności przeterminowane**, zestawienia VAT, podsumowania pod PIT, porównanie rok do roku, eksporty (CSV/XLSX/PDF). Raporty jako **rejestr definicji** (dodanie raportu = nowa klasa).

**8.14 Kalendarz i powiadomienia**
Kalendarz podatkowy generowany z reguł (VAT, PIT, ZUS, JPK, odpisy amortyzacyjne), przypomnienia z konfigurowalnym wyprzedzeniem, kanały (e-mail/webhook/in-app), potwierdzenie "wykonane", eskalacje.

**8.15 Załączniki i dokumenty źródłowe**
Magazyn plików per tenant, powiązania z dokumentami, wersjonowanie, hash integralności, retencja, szybkie wyszukiwanie.

**8.16 Audyt, kopie, import/eksport**
Przeglądarka audytu, **pełny eksport/backup tenanta** (szyfrowany) i **restore**, import z innych programów (CSV z mapowaniem, kreator), import stanu otwarcia.

**8.17 Ai (opcjonalny plugin, etap końcowy)**
Ekstrakcja danych z PDF/skanów (`ITextExtractor`), **propozycja kategoryzacji kosztu / kolumny KPiR / procentu odliczenia z uzasadnieniem**, wykrywanie duplikatów i anomalii (np. wydatek prywatny, nietypowa kwota), pytania w języku naturalnym przez **serwer MCP** z narzędziami tylko do odczytu w kontekście tenanta. Domyślnie **lokalny model (Ollama)**, dane nie opuszczają infrastruktury. Zawsze zapisuj: co zaproponował model, co zatwierdził człowiek.

## 9. Rozszerzalność (dodawanie zamiast edycji)

To ma być **udowodnione testem**, nie deklaracją. Wymagane mechanizmy:

1. **Auto-rejestracja endpointów:** każdy endpoint to klasa `IEndpoint` (Minimal API), wykrywana skanowaniem assembly. Nowy endpoint = nowy plik, zero zmian w `Program.cs`.
2. **Auto-rejestracja handlerów, walidatorów, mapperów, reguł, importerów, raportów, typów dokumentów** przez skanowanie i konwencje DI (Scrutor lub własny moduł).
3. **Katalog akcji (backend-driven UI):** każda odpowiedź zasobu zawiera `_actions: [{ id, label, method, href, enabled, disabledReason }]` wyliczone przez `IActionProvider<TResource>` na podstawie **stanu zasobu i uprawnień użytkownika**. Dodanie przycisku w UI = nowy `IActionProvider` + handler komendy. **Frontend nie jest zmieniany i nie ma twardych reguł "kiedy pokazać przycisk".** Analogicznie: `IFieldMetadataProvider` (pola formularza, walidacje, widoczność) dla dynamicznych formularzy.
4. **Pipeline Behaviors** (w kolejności): logowanie → **autoryzacja/uprawnienia** → **walidacja** → **tenant context** → **idempotencja** → **transakcja + Unit of Work** → **outbox** → audyt → cache dla zapytań. Dodanie cross-cutting concern = nowy behavior.
5. **Moduły jako wtyczki:** interfejs `IModule` (rejestracja usług, endpointów, migracji, uprawnień, definicji reguł, zadań w tle). Nowy moduł = nowy projekt/folder, rejestrowany konfiguracją.
6. **Strategie i rejestry** (Strategy + Registry) zamiast `switch` po typach: formy opodatkowania, metody amortyzacji, parsery wyciągów, szablony PDF, kanały powiadomień.
7. **Feature flags** (`Microsoft.FeatureManagement`) i konfiguracja per tenant.
8. **Wersjonowanie API** (`Asp.Versioning`) i **kontrakty zdarzeń** z wersją, żeby zmiany były wstecznie kompatybilne.
9. **Test rozszerzalności** (projekt Architecture.Tests): dodaj w teście przykładowy nowy typ dokumentu, akcję i raport **w osobnym assembly** i pokaż, że działają bez modyfikacji istniejących plików.

## 10. Wzorce i biblioteki (wybór z uzasadnieniem w ADR)

- **CQRS** w Application: komendy i zapytania, `Result<T>`/`Error` zamiast wyjątków dla przepływu biznesowego.
- **Mediator:** uwaga na licencje. **MediatR i AutoMapper przeszły w 2025 r. na licencję komercyjną dla części zastosowań, zweryfikuj aktualne warunki.** Zaproponuj w ADR wybór spośród: **Mediator (martinothamar, source generator, MIT)**, własny lekki dispatcher z pipeline'em, Wolverine. Mapowanie: **Mapperly**. Walidacja: **FluentValidation** (zweryfikuj licencję). Wyniki: własny `Result` lub biblioteka z jasną licencją.
- **EF Core:** konfiguracja per agregat (`IEntityTypeConfiguration`), owned types dla VO, value converters, `DateOnly`, `xmin` jako token współbieżności, **interceptory** (audyt, tenant, zdarzenia domenowe, soft-delete tam, gdzie prawnie dopuszczalne), **Transactional Outbox** (tabela + worker, at-least-once, idempotentni konsumenci), migracje jako bundle.
- **API:** Minimal APIs z grupami i filtrami, wbudowany OpenAPI (.NET 10) + Scalar/Swagger UI tylko poza produkcją, paginacja kursorowa, sortowanie/filtrowanie przez bezpieczne whitelisty pól, `ProblemDetails`, kompresja, ETag.
- **Joby:** Quartz.NET (persystencja w PostgreSQL), joby idempotentne, retry z backoffem, dead-letter widoczny w UI/API admina.
- **Testy:** xUnit, **Shouldly** lub AwesomeAssertions, **Testcontainers**, **Bogus**/buildery danych, **FsCheck** dla rachunku podatkowego (property-based), golden files dla XML JPK/FA(3) walidowanych względem oficjalnych XSD, **Stryker.NET** (mutation testing) dla Domain, progi pokrycia (Domain ≥ 90%, Application ≥ 85%).

## 11. Jakość i definicja ukończenia (DoD) dla każdego etapu

- Kod się buduje bez ostrzeżeń, wszystkie testy zielone, testy architektury zielone.
- Każdy endpoint ma: testy autoryzacji (brak tokena / zła rola / obcy tenant), walidacji i szczęśliwej ścieżki.
- Każda zmiana stanu księgowego ma wpis w audycie i test.
- Migracja jest odwracalna lub udokumentowana, a skrypt SQL trafia do przeglądu.
- Zaktualizowane: `docs/PROGRESS.md`, OpenAPI, ADR-y, `THREAT-MODEL.md` (jeśli nowa powierzchnia ataku), glosariusz.
- **Zero "TODO na później" w kodzie produkcyjnym** (rzeczy odłożone idą do `docs/BACKLOG.md` z uzasadnieniem).
- Brak martwego kodu, brak "na zapas" abstrakcji bez drugiego konsumenta, wyjątek: porty z sekcji 6 i punkty rozszerzeń z sekcji 9.

## 12. Dodatkowe pomysły do uwzględnienia w planie (jako osobne, oznaczone etapy opcjonalne)

1. **Portal księgowej:** jedno konto obsługuje wiele firm klientów, widok zbiorczy terminów i zaległości.
2. **Skrzynka wpływu faktur:** dedykowany adres e-mail/folder, z którego załączniki trafiają do przetwarzania.
3. **Asystent AI przez MCP** (sekcja 8.17), działający lokalnie, z rygorystycznym modelem uprawnień.
4. **"Zdrowie księgi":** automatyczne kontrole spójności (luki w numeracji, dokumenty bez księgowania, VAT bez odpowiednika w KPiR, rozjazd KSeF vs księga, koszty podejrzane o charakter prywatny, zbliżanie się do limitów).
5. **Symulator "co jeśli":** wpływ planowanego zakupu (leasing vs zakup, amortyzacja jednorazowa) na VAT, PIT i ZUS.
6. **Weryfikacja kontrahenta przed płatnością** (Biała Lista, status VAT) jako obowiązkowy krok paczki przelewów.
7. **Tryb demo** z syntetycznymi danymi (do prezentacji i testów E2E).
8. **Webhooki wychodzące** per tenant (podpisywane HMAC), do integracji z innymi systemami.
9. **Zadania cykliczne** (faktury abonamentowe generowane automatycznie).
10. **Raport zgodności** dla kontroli: pakiet dowodów (księga, JPK, UPO, audyt) generowany jednym kliknięciem.

## 13. Struktura dokumentacji w repo

`README.md` (uruchomienie w 5 minut), `CLAUDE.md`, `docs/SPEC.md`, `docs/PLAN.md`, `docs/PROGRESS.md`, `docs/BACKLOG.md`, `docs/GLOSSARY.md`, `docs/THREAT-MODEL.md`, `docs/adr/NNN-tytul.md`, `docs/ARCHITECTURE.md` (diagramy C4 w Mermaid), `docs/OPERATIONS.md` (wdrożenie, backup, rotacja kluczy, runbook).

## 14. Zasada weryfikacji przepisów

Przepisy (KSeF, JPK, KPiR, stawki, limity, terminy) zmieniają się często, a część z nich jest w trakcie nowelizacji. **Nie opieraj się na pamięci.** Przy implementacji każdej reguły podatkowej: (1) znajdź źródło pierwotne (rozporządzenie MF, ksef.podatki.gov.pl, podatki.gov.pl, oficjalne XSD), (2) zapisz w komentarzu/ADR **link i datę weryfikacji**, (3) trzymaj wartości w danych z datą obowiązywania, (4) jeśli źródła są niejednoznaczne, **zapisz otwarte pytanie w `docs/BACKLOG.md` zamiast zgadywać**. Dodaj w README i UI zastrzeżenie, że narzędzie nie zastępuje doradcy podatkowego.

---

## 15. TREŚĆ DLA `CLAUDE.md` (zapisz dokładnie to, krótko, to Twoja stała pamięć)

```text
# MojeKPiR — zasady pracy

Projekt: backend .NET 10, Clean Architecture (Domain/Application/Infrastructure/Api), DDD,
CQRS, multi-tenant (TenantId + EF filters + PostgreSQL RLS), PostgreSQL. Pełna specyfikacja: docs/SPEC.md.
Plan etapów: docs/PLAN.md. Status: docs/PROGRESS.md. Decyzje: docs/adr/.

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

## Oszczędność tokenów
- Najpierw Grep/Glob, potem Read z offset/limit. Nie czytaj całych dużych plików i nie czytaj ponownie tego, co już znasz.
- Ograniczaj wyjście komend: `dotnet build -v q --nologo`, `dotnet test --nologo --filter ... | tail -n 40`, bez zrzucania pełnych logów.
- Do przeszukiwania wielu plików używaj subagenta Explore, w głównym kontekście zostaw tylko wnioski.
- Używaj Edit zamiast Write dla istniejących plików. Powtarzalny boilerplate generuj skryptem/szablonem (dotnet new, mały generator), nie ręcznie.
- Nie powtarzaj planu ani podsumowań w kółko. Odpowiedzi krótkie: co zrobione, co dalej, ewentualne decyzje do mnie.
- Stan pracy zapisuj w docs/PROGRESS.md, nie polegaj na historii rozmowy. Jeden etap = jedna sesja.

## Komendy
- Build: dotnet build -v q --nologo
- Testy: dotnet test --nologo
- Testy jednej klasy: dotnet test --nologo --filter "FullyQualifiedName~NazwaKlasy"
- Lokalnie: docker compose up -d
```

---

# CZĘŚĆ B — (sekcja 16) PROMPT PLANISTY

Wykonaj to jako krok 3 z CZĘŚCI A, w Plan mode, najlepiej na najmocniejszym dostępnym modelu:

```text
Jesteś architektem prowadzącym projekt MojeKPiR. Na podstawie docs/SPEC.md i CLAUDE.md
przygotuj docs/PLAN.md: szczegółowy plan realizacji BACKENDU, podzielony na etapy,
każdy wykonalny w jednej sesji Claude Code (jeden etap = jedna sesja, rozmiar S/M/L).

Wymagania wobec planu:
1. Kolejność z uwzględnieniem zależności. Orientacyjnie: (0) szkielet repo, CI, docker compose,
   testy architektury, ADR-y startowe; (1) SharedKernel + pipeline behaviors + outbox + wyniki/błędy;
   (2) Identity, multi-tenancy (filtry + RLS + testy izolacji), uprawnienia, MFA, audyt;
   (3) Firma + reguły podatkowe jako dane z datą obowiązywania; (4) Kontrahenci + Biała Lista/VIES;
   (5) Dokumenty (rejestr typów, faktury, korekty, numeracja, PDF); (6) KPiR + okresy + JPK_PKPIR;
   (7) VAT + JPK_V7; (8) Podatek dochodowy + ZUS + symulator; (9) KSeF (FA(3), offline24, UPO);
   (10) Środki trwałe + Pojazdy + JPK_ST; (11) Płatności i import wyciągów; (12) Raporty +
   Kalendarz + Powiadomienia; (13) Załączniki, backup/restore, import, RODO; (14) hardening
   bezpieczeństwa i wydajność; (15) infra: Terraform, obrazy, wdrożenie chmurowe;
   (16+) etapy opcjonalne z sekcji 12 (AI/MCP, portal księgowej itd.). Możesz zmienić kolejność,
   jeśli uzasadnisz.
2. Dla KAŻDEGO etapu podaj: cel; zakres (agregaty, value objects, komendy, zapytania,
   zdarzenia, endpointy z metodami i ścieżkami, uprawnienia); zmiany w bazie i migracje;
   reguły biznesowe i niezmienniki; wpływ na bezpieczeństwo i THREAT-MODEL; mechanizmy
   rozszerzalności, które ten etap dostarcza lub wykorzystuje; plan testów (jednostkowe,
   integracyjne, izolacja tenantów, bezpieczeństwo, golden files XSD); zależności od
   poprzednich etapów; ryzyka i pytania otwarte; kryteria ukończenia (DoD z sekcji 11).
3. Żadna funkcja z sekcji 8 SPEC nie może zginąć. Na końcu dodaj **macierz pokrycia**:
   każdy podpunkt 8.x -> numer etapu. Jeśli czegoś brakuje, plan jest niepoprawny.
4. Wypisz decyzje, które wymagają ADR przed kodowaniem (mediator/licencje, framework tożsamości,
   konwencja nazewnictwa, strategia SQLite, format outboxa itd.) wraz z Twoją rekomendacją i alternatywami.
5. Wypisz rzeczy, które musisz zweryfikować w źródłach pierwotnych (wzór KPiR od 2026, XSD JPK_PKPIR,
   JPK_V7, FA(3), API KSeF 2.0, limity i stawki) i zaplanuj to jako zadania w odpowiednich etapach.
6. NIE pisz kodu aplikacji. Nie skracaj planu kosztem szczegółów, ale bez lania wody.
7. Po zapisaniu planu zatrzymaj się i czekaj na moją akceptację lub uwagi.
```

---

# CZĘŚĆ C — PROMPT ETAPU (szablon, wklejany w nowej sesji po `/clear`)

Podmień `{N}`. Jeden etap na sesję.

```text
Realizujemy ETAP {N} z docs/PLAN.md.

Kontekst wczytaj minimalnie: CLAUDE.md, sekcję ETAPU {N} w docs/PLAN.md, docs/PROGRESS.md
oraz wyłącznie pliki, których dotykasz (Grep/Glob, Read z limitem). Nie czytaj całego repo.

Przebieg:
1. Plan mode: wypisz listę plików do utworzenia/zmiany, kolejność slice'ów i otwarte pytania.
   Jeśli etap wymaga ADR lub weryfikacji przepisów, zrób to najpierw (źródło + data w ADR).
2. Po mojej akceptacji implementuj PIONOWYMI slice'ami (use case od domeny po endpoint),
   każdy ze swoimi testami (w tym authz, obcy tenant, walidacja). TDD dla Domain i rachunku podatkowego.
3. Po każdym slice: dotnet build -v q --nologo oraz testy z ograniczonym wyjściem; napraw, zanim ruszysz dalej.
4. Zachowaj zasady z CLAUDE.md i sekcji 9 SPEC (rozszerzalność przez dodawanie, nie edycję).
5. Na koniec: pełny build + wszystkie testy + testy architektury; zaktualizuj docs/PROGRESS.md,
   OpenAPI, THREAT-MODEL (jeśli dotyczy), BACKLOG (rzeczy odłożone, z uzasadnieniem).
6. Commity: Conventional Commits, małe, na branchu etap-{N}-nazwa. Bez Co-Authored-By i wzmianek o Claude.
7. Zakończ podsumowaniem do 10 linijek: co dostarczone, co z DoD niespełnione (jeśli coś),
   decyzje do mnie. NIE przechodź do następnego etapu.

Jeśli zbliżasz się do limitu kontekstu: zapisz stan w docs/PROGRESS.md (co zrobione, co zostało,
pliki w toku), zrób commit i powiedz mi, żebym zrobił /clear i wznowił od tego miejsca.
```

---

# CZĘŚĆ D — Praktyczne wskazówki o tokenach (dla Ciebie)

- **`CLAUDE.md` krótki, a specyfikacja w pliku.** `CLAUDE.md` ładuje się za każdym razem, więc trzymaj go do ~60 linii. `docs/SPEC.md` Claude czyta tylko w razie potrzeby (fragmentami).
- **Jeden etap = jedna sesja + `/clear`.** Długa rozmowa to płacenie za ten sam kontekst przy każdej wiadomości. Stan żyje w `PROGRESS.md`, nie w historii.
- **`/compact` z instrukcją** (np. `/compact zachowaj: aktualny etap, listę zmienionych plików, otwarte pytania`) tylko gdy musisz kontynuować w środku etapu.
- **Plan mode na starcie etapu:** tani plan zamiast kosztownych poprawek po błędnym kierunku.
- **Model:** planowanie i ADR na Opus, implementacja slice'ów na Sonnet, proste zmiany mechaniczne na Haiku.
- **Subagenci** do szerokiego przeszukiwania kodu, bo ich wyjście nie zaśmieca głównego kontekstu.
- **Filtruj wyjście komend** (`-v q`, `| tail`, `--filter`), bo cały log buildu to tysiące zbędnych tokenów.
- **Generuj powtarzalny kod skryptem/szablonem** (np. nowy slice: komenda + handler + walidator + endpoint + testy), a nie za każdym razem ręcznie. Po etapie 1–2 zrób taki generator.
- **Nie wklejaj całych plików ani stack trace'ów w całości**, tylko istotny fragment.
- **Limity planu** (okno 5-godzinne + tygodniowe) obowiązują wspólnie dla czatu i Claude Code. Planuj etapy tak, żeby kończyły się z czystym commitem.
