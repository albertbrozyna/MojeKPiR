# ADR-064: Tłumaczenia po stronie serwera (etap 39a)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-13
- **Etap:** 39a (backend; frontend i przełącznik języka = 39b)
- **Decydujący:** sesja implementacyjna (domyślne rozstrzygnięcia zapisane niżej)

## Kontekst

Każdy komunikat zwracany przez backend (błędy `ProblemDetails`, walidacja, e-maile, nazwy uprawnień, etykiety metadanych UI) musi dać się przetłumaczyć na wiele języków, bez zmiany kodów błędów i kształtu odpowiedzi. Wymaganie CLAUDE.md „Wielojęzyczność”: katalogi jako dane, pluginy dostarczają własne, nadpisania per tenant, kompletność pilnowana testem.

## Decyzja

1. **Port `ITranslator`** (Application): `T(klucz, params args)`, `T(klucz, args nazwane)`, `Translate(Error)`, `Label(...)`, `Has`, `ForLanguage(kod)` (jawny język dla e-maila/PDF), formatowanie dat/liczb/kwot wg kultury (`TranslatorFormatting`; kwota to nadal `decimal` + waluta, zmienia się tylko tekst).
2. **Klucze = stabilne kody błędów** oraz przestrzenie `ui.*`, `email.*`, `permission.*`, `role.*`, `validation.*`. `Error` dostał `Args` (nazwane argumenty) i `Key` (gdy klucz różni się od `Code`); polski `Message` zostaje domyślnym tekstem i ostatnim fallbackiem.
3. **Składnia szablonów: własny, minimalny podzbiór ICU MessageFormat** — `{nazwa}`, `{0}`, `number`, `date`, `time`, `plural` (`=N`, `offset:`, `#`), `select`; reguła apostrofu jak w ICU. Nigdy nie rzuca: błąd składni zwraca szablon bez zmian, brakujący argument zostawia `{nazwa}`. **Reguły liczby mnogiej CLDR** jako osobne klasy `IPluralRule` (pl, en/de/nl/sv/nb/da/it/es, cs/sk, uk/ru, fr/pt); język bez reguły dostaje tylko `other`. **Bez nowego pakietu** (zob. dopisek w ADR-006); alternatywy (MessageFormat.NET, ICU4N) odrzucone: dodatkowa zależność i licencja do utrzymania dla wąskiego zakresu.
4. **Katalogi jako dane:** pliki JSON `{language, module, languageName, messages, needsTranslation[]}` osadzone w assembly jako zasoby `i18n.{modul}.{jezyk}.json` (csproj: `EmbeddedResource ... WithCulture="false" LogicalName="i18n.%(Filename)%(Extension)"`; **`WithCulture="false"` jest obowiązkowe** — inaczej SDK uznaje `.pl.` w nazwie za kulturę i kieruje plik do assembly satelickiego). Skan idzie po `ModuleCatalog.Assemblies` (rdzeń, potem pluginy); kolizja klucza: wygrywa pierwszy, wpis trafia do `Conflicts` (test: rdzeń bez kolizji).
5. **Nadpisania per tenant** w bazie (`tlumaczenia_nadpisania`, RLS, unikalny (tenant, język, klucz), migracja `Tlumaczenia`), cache z TTL (`Tlumaczenia:CacheSekundy`, domyślnie 60), edycja endpointami z uprawnieniem `tlumaczenia.zarzadzanie` (tylko właściciel), odczyt `tlumaczenia.odczyt`. Język firmy: `tlumaczenia_jezyk_firmy`; preferencja konta: `tlumaczenia_jezyk_uzytkownika` (bez tenant_id — dane konta).
6. **Łańcuch fallbacku (nigdy nie rzuca):** nadpisanie firmy → katalog, kolejno dla języków łańcucha; na końcu język domyślny `pl`, a potem sam klucz (lub `Error.Message`).
7. **Rozstrzyganie języka żądania** (`ICurrentLanguage`, zakres żądania, nie globalny): nagłówek `Accept-Language` (pierwszy obsługiwany wg q) → preferencja konta → język firmy → `pl`. Przy użyciu nagłówka łańcuch to [język nagłówka, domyślny]. Ustawia `CurrentUICulture`, `Content-Language`, `Vary: Accept-Language`. Nieznany język wraca do `pl`.
8. **Integracja:** `ResultHttpExtensions.ToProblem` zwraca `LocalizedProblem` (tłumaczy `title`/`detail` przy zapisie, zachowuje `code`, `errors` i pola maszynowe); FluentValidation przez `CatalogLanguageManager` (`validation.{Walidator}` w składni FV) i tłumaczenie komunikatów-kluczy w `ValidationBehavior`; e-maile przez `IEmailTemplate.Render(..., ITranslator)` w języku zdarzenia `ZazadanoWyslaniaEmaila.Jezyk` (ustawianym z języka żądania w `OutboxEventPublisher`); opisy uprawnień `permission.{kod}`; metadane UI: etykieta to klucz, tekst lub słownik `{"pl":..,"en":..}` (`LocalizedText`, zapis: zwykły tekst albo JSON, klucz neutralny `*`).
9. **JSON bez System.Text.Json w Domain/Application** (testy architektury): minimalny `MiniJson` w Domain (obiekty, tablice, teksty, liczby), używany przez `LocalizedText` i `CatalogFile.FromJson`.
10. **API:** `GET /api/v1/tlumaczenia/jezyki` i `GET /api/v1/tlumaczenia/{jezyk}` (anonimowe, ETag + 304; nadpisania firmy tylko dla członka), `GET/PUT /tlumaczenia/ustawienia[/uzytkownik|/firma]`, CRUD nadpisań, eksport i import JSON (tryb „zastąp”). MCP przekazuje `Mcp:Language` jako `Accept-Language`.
11. **Kompletność:** test architektury (refleksja po rejestrze kodów błędów, katalogu uprawnień, szablonach e-mail i ról; skan źródeł `Error.X("kod",` i `.WithKey(...)`) wymaga wpisów pl i en dla modułów zmigrowanych; kody jeszcze niezmigrowane są na jawnej liście `docs/i18n/niezmigrowane.txt` (lista musi być aktualna). `scripts/i18n-report.sh` raportuje braki per język.

## Konsekwencje

- Nowy język = nowy plik JSON (bez kodu); nowy klucz = wpis w pl (źródło prawdy) + en; plugin dostarcza własny katalog (patrz `docs/TLUMACZENIA.md`).
- Kody błędów i kształt odpowiedzi nie zmieniają się; testy zakładające polski tekst działają przy domyślnym `pl`.
- Ograniczenia v1 (BACKLOG O-39a-*): niezmigrowane kody błędów, język e-maila = język żądania wyzwalającego, nadpisania `validation.*` nie działają dla domyślnych komunikatów FV, nazwy ról nie są jeszcze tłumaczone w `RolaDto`.
