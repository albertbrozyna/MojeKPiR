# ADR-061: Wymiana danych — import i eksport (etap 13c-core)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 13c-core
- **Decydujący:** właściciel projektu

## Kontekst

Dawny etap 13c („import z innych programów”) był odłożony (Q-12), bo wymagał profili mapowań konkretnych programów, a rzetelnego opisu ich formatów nie da się zweryfikować w dostępnych źródłach. Wymaganie właściciela (rozszerzalność, otwarte źródła) jest inne: ogólny, rozszerzalny mechanizm wymiany danych — własne formaty plików, mapowanie kolumn zapisywane jako dane per firma i możliwość dołożenia formatów oraz encji pluginem. Nie rościmy sobie zgodności z żadnym zewnętrznym formatem.

## Decyzja

1. **Moduł `Wymiana`** (Domain/Application/Infrastructure/Api; nowe pliki, edycje istniejących plików tylko w rejestracji DI i w rejestrach dokumentacji). Agregaty: `ProfilWymiany` (nazwa, encja, format, opcje formatu, mapowanie kolumna → pole), `ImportWymiany` (historia z odciskiem pliku), `ZadanieEksportu` (zlecenie i wynik asynchronicznego eksportu).
2. **Rejestr formatów `IDataExchangeFormat`** (skan asemblii, także z pluginów). Wbudowane: `csv` (separator `auto`/`;`/`,`/tab/`|`, kodowanie `auto` = BOM → UTF-8 → Windows-1250, `utf-8`, `windows-1250`, `iso-8859-2`; format daty i separator dziesiętny jako opcje; nagłówek lub kolumny `#N`), `json` (własny, udokumentowany schemat `mojekpir.wymiana` v1 albo goła tablica obiektów), `xlsx` (odczyt własnym, minimalnym czytnikiem OOXML — bez biblioteki i bez wpisu w rejestrze licencji ADR-006; zapis przez istniejący eksporter raportów).
3. **Rejestr encji `IExchangeEntity`** (jeden plik na encję). Encja deklaruje pola (typ, wymagalność, tożsamość, aliasy nagłówków), filtry eksportu, walidację wiersza i zapis przez **istniejące komendy** (te same reguły domenowe, pola własne, audyt). Rdzeń zawiera encję `kontrahenci` (tożsamość: NIP); katalog towarów/usług nie istnieje na `main`, więc jego encja dojdzie razem z katalogiem. Pola własne (nie wrażliwe, nie `reference`) są kolumnami `pw.<klucz>` bez zmiany kodu.
4. **Przepływ importu bez stanu na serwerze:** `POST /wymiana/import/rozpoznaj` (format, kodowanie, nagłówki, próbka, sugerowane mapowanie z aliasów) → `POST /wymiana/import/podglad` (próbny przebieg: nowe, aktualizacje, duplikaty po NIP w bazie i w pliku, błędy wierszy, ostrzeżenia; nic nie zapisuje) → `POST /wymiana/import` (zatwierdzenie w jednej transakcji). Plik jest za każdym razem przesyłany ponownie (jak w ADR-056), co upraszcza model i zamyka powierzchnię na przechowywanie obcych plików.
5. **Idempotencja:** odcisk = SHA-256 pliku + encja + format + mapowanie + tryb + opcje (unikalny indeks `(tenant, encja, odcisk)`); ponowne zatwierdzenie zwraca istniejący import (HTTP 200, `powtorzony=true`). Dodatkowo nagłówek `Idempotency-Key` (treść pliku jest wyłączona z serializacji żądania).
6. **Błędne wiersze blokują zatwierdzenie** (422 `wymiana.bledy`), chyba że `pominBledne=true`; duplikat w pliku: pierwsze wystąpienie wygrywa. Tryb `pomin` (domyślny) lub `aktualizuj` (niepuste komórki nadpisują istniejący rekord).
7. **Eksport:** `POST /wymiana/eksport` (synchroniczny, do `MaksWierszyEksportuSynchronicznego`, powyżej 422 z odesłaniem do zadania) i zadania asynchroniczne `POST/GET/DELETE /wymiana/eksport/zadania…` przetwarzane jobem Quartz (`wymiana-eksport-kolejka`, per tenant, limit aktywnych zadań, TTL wyniku, sprzątanie wygasłych). Pobranie pliku zadania jest audytowane. Filtry, wybór kolumn, pola własne jako kolumny.
8. **Bezpieczeństwo:** (a) ochrona przed wstrzyknięciem formuł przy eksporcie CSV/XLSX (prefiks `'` dla komórek zaczynających się od `= + - @` i znaków sterujących; przy imporcie prefiks jest zdejmowany, co daje round-trip); (b) XLSX: limity liczby wpisów, rozmiaru po rozpakowaniu, współczynnika kompresji i strumieniowy budżet bajtów (zip-bomb), DTD zabronione i `XmlResolver=null` (XXE/XML-bomb), formuł nie wykonujemy (tylko wartości zbuforowane); (c) limity rozmiaru pliku, wierszy, kolumn i komórki (`WymianaOptions`, sekcja `Wymiana`); (d) własny czytnik multipart: pola ≤64 KiB, plik buforowany z limitem i SHA-256, nazwa pliku tylko etykietą; (e) odpowiedzi plikowe z `nosniff` i `no-store`; (f) limit `heavy` na upload/eksport; (g) izolacja tenantów (RLS na trzech tabelach, filtry EF, testy scenariuszy izolacji); (h) nieistniejąca/niedozwolona encja → 404 (nie zdradza istnienia).
9. **Uprawnienia:** `wymiana.odczyt` (katalog, profile, historia), `wymiana.import` (podgląd, import, profile), `wymiana.eksport` (`DlaAudytora`; eksport i zadania). Encja dodatkowo wymaga własnych uprawnień (kontrahenci: `kontrahenci.odczyt` do eksportu, `kontrahenci.edycja` do importu). Trasy pod `/api/v1/wymiana`.
10. **Profile mapowań to dane.** Nie dostarczamy profili „popularnych programów” — nie da się ich zweryfikować, a nazwy produktów budziłyby błędne oczekiwania. Zamiast tego encje podają ogólne aliasy nagłówków (np. „nip”, „nazwa firmy”, „tax id”), a `docs/WYMIANA-DANYCH.md` opisuje, jak użytkownik zapisuje własny profil.
11. **Backup:** `WymianaBackup` (moduł `wymiana`; profile i historia importów; `zadania_eksportu` wyłączone z kopii — wynik tymczasowy z TTL). **MCP:** odczyty i profile są narzędziami; upload multipart i pobieranie plików wykluczone (dane osobowe, czynność człowieka) — wpisy w `McpExclusions` i w przewodniku. **SPA:** ekran `/wymiana` — kreator (wybór → mapowanie → podgląd z błędami → zatwierdzenie), historia, eksport z zadaniami w tle.

## Alternatywy

- **Zewnętrzna biblioteka XLSX/CSV** — odrzucone: nowa zależność i wpis licencyjny dla wąskiego odczytu; własny czytnik z limitami jest mały i w pełni testowalny.
- **Sesja importu przechowywana na serwerze** (wgraj → mapuj → waliduj → zatwierdź, jak w opisie 07a) — odrzucone na rzecz bezstanowego przepływu; `IImportTarget` z 07a pozostaje właściwym mechanizmem dla stanu otwarcia.
- **Profile popularnych programów** — odrzucone (brak weryfikowalnych źródeł), patrz p. 10.

## Konsekwencje

- Nowa encja wymiany = jedna klasa `IExchangeEntity`; nowy format = jedna klasa `IDataExchangeFormat` (też w pluginie, bez edycji rdzenia).
- Import wywołuje handlery domenowe bezpośrednio w jednej transakcji — reguły i audyt jak przy ręcznym wprowadzaniu.
- Luki i dalsze encje: BACKLOG O-13c-*.
