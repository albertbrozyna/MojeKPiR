# ADR-056: Import wyciągów bankowych bez parowania (etap 11b-core)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 11b-core
- **Decydujący:** właściciel projektu

## Kontekst

PLAN etap 11b łączy import wyciągów z automatycznym parowaniem z dokumentami i płatnościami. Dokumenty sprzedaży/zakupu (11a) jeszcze nie istnieją, a import nie wymaga źródeł prawa podatkowego, więc realizujemy część bez parowania (11b-core). Parowanie (`IMatchingRule`, powiązanie ZUS/podatków, akceptacja/odrzucenie) zostaje jako 11b-2. Wyciągi to dane wrażliwe (numery rachunków, kontrahenci, salda) i powierzchnia ataku (parsowanie plików z zewnątrz).

## Decyzja

1. **Moduł `Wyciagi`** (Domain/Application/Infrastructure/Api, nowe pliki, bez edycji istniejących poza rejestracją DI). Agregaty: `ImportWyciagu` (rachunek firmy, parser, nazwa pliku, SHA-256, opcjonalny załącznik, waluta, okres, salda, liczniki), `TransakcjaBankowa` (data księgowania i operacji jako `DateOnly`, kwota `decimal` + waluta, kontrahent, IBAN kontrahenta zaszyfrowany kopertowo + blind index + wersja maskowana, tytuł, referencja banku, saldo po operacji, hash) i `ProfilCsv` (mapowanie kolumn jako dane, `jsonb`). Tabele `importy_wyciagow`, `transakcje_bankowe`, `profile_csv` z RLS; migracja `Wyciagi`.
2. **Rejestr parserów `IStatementParser`** wykrywany skanem asemblii (jak inne rejestry, także z pluginów); nowy bank = nowy plik z klasą. Wbudowane: `csv` (profil mapowania per bank: separator, kodowanie, pominięte wiersze, format daty, separator dziesiętny, kolumny, kwota ze znakiem albo obciążenia/uznania, kolumny tytułu składane), `mt940` (tagi 20/25/60/61/62/86, pole 86 strukturalne `?NN`, `/TAG/` lub wolny tekst), `camt053` (ISO 20022, wyłącznie `System.Xml`, `DtdProcessing.Prohibit`, `XmlResolver = null`, dopasowanie po nazwach lokalnych, `RvslInd` odwraca znak, wpisy zbiorcze rozbijane). Wszystkie parsery mają limity rozmiaru pliku, liczby wierszy/transakcji i długości pól; CSV nie wykonuje formuł. Elixir-O jest formatem poleceń przelewu, nie wyciągu — przenosimy do 11c.
3. **Podgląd, potem zatwierdzenie.** `POST /api/v1/wyciagi/podglad` (multipart, bezstanowy, nic nie zapisuje) zwraca okres, salda, liczbę nowych/duplikatów, ostrzeżenia i listę transakcji (z przycięciem). `POST /api/v1/wyciagi` parsuje plik ponownie i zapisuje. Pola tekstowe formularza (`rachunekId`, `parser`, `profilId`, `potwierdzOstrzezenia`) muszą poprzedzać plik.
4. **Idempotencja i duplikaty.** Ten sam plik (SHA-256) na ten sam rachunek zwraca istniejący import (HTTP 200, `powtorzony=true`; unikalny indeks `(tenant, rachunek, sha256)`). Transakcje mają hash SHA-256 z kanonicznej postaci `v1|data|dataOp|kwota|waluta|iban|nazwa|tytuł|ref|indeksWystąpienia` (bez klucza, żeby przetrwał restore z backupu); unikalny indeks `(tenant, rachunek, hash)`. Indeks wystąpienia odróżnia identyczne transakcje tego samego dnia w jednym pliku; nakładające się okresy pomijają już zapisane transakcje (`liczbaPominietychDuplikatow`).
5. **Kontrole spójności.** Rachunek z pliku musi zgadzać się z wybranym rachunkiem firmy (porównanie po blind index IBAN), waluta z walutą rachunku. Ostrzeżenia sald (saldo początkowe + suma operacji ≠ końcowe; saldo początkowe ≠ końcowe poprzedniego importu) blokują zatwierdzenie błędem 422 `wyciagi.ostrzezenia`, dopóki klient nie poda `potwierdzOstrzezenia=true`; decyzja jest zapisana w imporcie. CSV malejący z kolumną salda jest automatycznie odwracany.
6. **Plik źródłowy jako załącznik** przez istniejący moduł załączników (właściciel typu `wyciag`, `IWlascicielZalacznika`, odczyt `wyciagi.odczyt`, zapis `wyciagi.import`). Zapis jest best-effort: typy dozwolone `text/plain` i `application/xml`; gdy konfiguracja globalna (`Zalaczniki:DozwoloneTypy`) ich nie dopuszcza lub plik nie jest UTF-8, import przechodzi z `zalacznikId = null` i uwagą w odpowiedzi. Wycofanie importu (`DELETE /wyciagi/{id}`) usuwa transakcje i przenosi załącznik do kosza.
7. **Wrażliwość danych.** IBAN kontrahenta szyfrowany kopertowo (cel `wyciagi-iban-kontrahenta`, kontekst tenant/id), filtr po IBAN przez blind index, w API tylko wersja maskowana; re-szyfrowanie po rotacji DEK (`IbanyTransakcjiBankowychReencryptor`). Parsery nie logują treści.
8. **Uprawnienia:** `wyciagi.odczyt` (jak inne `*.odczyt`) i `wyciagi.import` (import, wycofanie, profile CSV; role z prawem zapisu). Trasy pod `/api/v1/wyciagi`; profile pod `/api/v1/wyciagi/profile-csv` (zamiast `/profile-csv` z PLAN — jedna przestrzeń nazw modułu). Parametry zakresu dat to `dataOd`/`dataDo` (`do` jest słowem zastrzeżonym w generowanym kliencie TypeScript).
9. **Backup:** `WyciagiBackup` (moduł `wyciagi`, trzy tabele, IBAN jako kolumna szyfrowana z blind index). **MCP:** odczyty i profile są narzędziami; operacje multipart (`POST /wyciagi/podglad`, `POST /wyciagi`) są wykluczone z MCP z uzasadnieniem (upload pliku).
10. **SPA:** ekran `/wyciagi` (wybór rachunku i parsera, edytor profilu CSV, podgląd z ostrzeżeniami i potwierdzeniem, lista importów z wycofaniem, lista transakcji z filtrami i stronicowaniem kursorem).

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Podgląd zapisujący import w stanie „szkic” | Dodatkowy stan do sprzątania i wyciek danych wrażliwych bez decyzji użytkownika; ponowne parsowanie jest tanie (limity rozmiaru). |
| Hash z kluczem HMAC | Po restore do innego tenanta/klucza hashe przestałyby pasować i import zdublowałby transakcje; hash nieszyfrowany nie zdradza więcej niż same dane, które i tak są w tabeli. |
| `Idempotency-Key` zamiast SHA-256 pliku | Użytkownik ponawia import tego samego pliku bez klucza; SHA-256 jest naturalnym kluczem, a hash transakcji obsługuje nakładanie się okresów. |
| Elixir-O w tym etapie | To format poleceń przelewu (11c), nie wyciąg. |
| Parsowanie XML przez zewnętrzną bibliotekę | Zbędna zależność; `System.Xml` z wyłączonym DTD wystarcza i ogranicza powierzchnię ataku. |

## Konsekwencje

- **Pozytywne:** nowy bank = nowy plik parsera lub profil CSV (dane); import jest idempotentny, a dane wrażliwe zaszyfrowane; model gotowy pod parowanie (11b-2) bez zmian schematu importu.
- **Negatywne / koszty:** (1) podgląd i zatwierdzenie parsują plik dwa razy; (2) usunięcie rachunku firmy z importami nie jest blokowane (O-11b-1); (3) równoległe nakładające się importy mogą trafić na naruszenie unikalności (O-11b-2); (4) bez konfiguracji `Zalaczniki:DozwoloneTypy` plik camt/Windows-1250 nie jest archiwizowany jako załącznik.
- **Egzekwowanie:** `ParseryWyciagowTests` (w tym deterministyczny fuzz), `WyciagiDomainTests`, `WyciagiTests` (authz: brak tokena/zła rola/obcy tenant, walidacja, podgląd vs zatwierdzenie, idempotencja, duplikaty, ostrzeżenia sald, XXE, szyfrowanie IBAN w bazie, wycofanie, backup round trip), `WyciagiIsolationScenarios`, testy architektury i MCP (przewodnik, wykluczenia), Vitest ekranu.

## Źródła i data weryfikacji

Format MT940 (SWIFT, tagi 20/25/28C/60F/61/62F/86) i camt.053.001.xx (ISO 20022 Bank-to-Customer Statement) zaimplementowano według publicznie znanej struktury; warianty bankowe pola 86 i wersji camt różnią się między bankami — nie zweryfikowano ich na realnych wyciągach (dane tylko syntetyczne), pozostaje V-19 (PLAN). Analiza zagrożeń XML: wyłączenie DTD i resolvera (OWASP XXE Prevention Cheat Sheet). Data weryfikacji: 2026-12-12.
