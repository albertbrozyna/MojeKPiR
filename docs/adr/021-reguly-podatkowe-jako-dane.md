# ADR-021: Reguły podatkowe jako dane z datą obowiązywania

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 03a

## Decyzja

- **Reguła = dana, nie kod.** `WartoscReguly` (Domain): klucz `{modul}.{nazwa}`, wartość w kanonicznym JSON, przedział obowiązywania **domknięty** `[ObowiazujeOd, ObowiazujeDo]` (`null` = bezterminowo), **źródło** (URL, akt, jednostka redakcyjna — obowiązkowe), `ZweryfikowanoDnia`, `Status` (Zweryfikowana/Niezweryfikowana; spójność statusu z datą walidowana). Brak wartości dla daty to **błąd** (`regula.brak_wartosci`), nigdy wartość domyślna; obliczenia biorą datę zdarzenia/okresu, nie „dziś”.
- **Przechowywanie:** tabela globalna `reguly_wartosci` (bez `tenant_id`), PK `(klucz, obowiazuje_od)`, constraint `EXCLUDE USING gist (klucz WITH =, daterange(obowiazuje_od, obowiazuje_do, '[]') WITH &&)` (`btree_gist`) — nakładanie przedziałów niemożliwe na poziomie bazy. Rola aplikacyjna ma **wyłącznie SELECT**.
- **Zmiana przepisu = nowy rekord w pliku JSON + PR + test**, nie edycja kodu. Pliki: `src/MojeKpir.Infrastructure/Reguly/Dane/{modul}/*.json` (osadzone zasoby; schemat `Dane/schema.json`, walidowany przez `RuleFileParser` i test wszystkich plików). `RuleDataSeeder` (polecenie `dotnet MojeKpir.Api.dll seed-rules`, rola owner, `MOJEKPIR_MIGRATIONS_CONNECTION`) wykonuje idempotentny upsert; **zweryfikowany rekord różny od pliku to błąd** (wymusza nowy rekord), niezweryfikowany może być aktualizowany.
- **Dostęp w kodzie:** moduł deklaruje klucze (`IRuleDefinitionProvider`, typ wartości, opis, jednostka), a stałe nazw trzyma w `RuleKeys`; `IRuleSetResolver.ForAsync(data)` → `IRuleSet.Get<T>(RuleKey<T>)` → `Result<T>`. Gdy `Reguly:WymagajWeryfikacji=true` (domyślnie, w tym produkcja), wartość niezweryfikowana jest błędem (`regula.niezweryfikowana`).
- **API (tylko odczyt):** `GET /api/v1/reguly?data=&prefiks=`, `/reguly/{klucz}/historia`, `/reguly/katalog`; uprawnienie `reguly.odczyt` (wszystkie role). Zapytania buforowane (`ICacheableQuery` + `QueryCachingBehavior` [900], cache w pamięci procesu).
- **Pokrycie historyczne (Q-06):** bieżący i poprzedni rok podatkowy; dalsze lata wyłącznie jako dane.

## Stan danych (V-07 — otwarte)

Środowisko wykonawcze nie ma dostępu do źródeł pierwotnych (ISAP, podatki.gov.pl — blokada sieciowa), więc **żadna wartość nie jest oznaczona jako zweryfikowana**. Pierwsze dane (`vat.stawki` od 2011-01-01; `ue.panstwa_czlonkowskie` od 2020-02-01) mają status `Niezweryfikowana` z adnotacją źródła do potwierdzenia; produkcja ich nie użyje, dopóki ktoś nie zweryfikuje w źródle i nie ustawi `status=Zweryfikowana` + `zweryfikowanoDnia` (zmiana pliku danych + PR). `vat.limit_zwolnienia_podmiotowego` **nie został dodany** — wartość i data zmiany od 2026 r. wymagają weryfikacji w źródle (BACKLOG).

## Konsekwencje

- Seed w obrazie migratora (Docker) nie jest podpięty (Q-18) — procedura w OPERATIONS.
- Dodanie reguły przez moduł: nowy plik JSON + `IRuleDefinitionProvider` + stała w `RuleKeys`; test wartości referencyjnych z przykładem z treści aktu.
