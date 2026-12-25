# ADR-102: Źródła raportów i raporty układane przez użytkownika

- **Status:** Zaproponowany
- **Data:** 2026-12-25
- **Etap:** 12a-2
- **Decydujący:** sesja (do akceptacji właściciela)

## Decyzja

1. **Raport nie liczy podatku.** Raporty startowe biorą kwoty z modułów i ich istniejących wyliczeń (KPiR, ewidencja ryczałtu, VAT, rozrachunki, faktury). Testy porównują sumę raportu z sumą modułu. Kwoty faktury na pozycje dzieli `PodzialSprzedazy`, tak że suma pozycji zawsze równa się podsumowaniu faktury.
2. **Rejestr źródeł.** `IReportSource` podaje pola (typ, etykieta, uprawnienie, waluta, czy można sumować) i wiersze z ograniczeniem okresu. Nowe źródło to nowa klasa, także we wtyczce. Pola własne kontrahenta dochodzą same.
3. **Raport użytkownika to dane.** Definicja zawiera źródło, kolumny, filtry, grupowanie, funkcje, sortowanie, okres, sumy, wykres i nagłówki w wielu językach. Składa się wyłącznie z nazw z rejestrów i wartości; nie ma w niej SQL ani wyrażeń. Kwoty w walucie dokumentu wymagają kolumny waluty, a sumy różnych walut nie są pokazywane.
4. **Osobisty albo firmowy.** Każda zmiana to nowa wersja (historia do 100 wersji, przywracanie, kontrola wersji oczekiwanej). Udostępnienie firmie tworzy kopię. Kopia zapasowa odtwarza raporty firmowe z historią, osobistych nie, bo dotyczą kont spoza archiwum.
5. **Uprawnienia sprawdza każde uruchomienie.** Raport widać i można go uruchomić tylko z uprawnieniem do źródła i do każdego użytego pola; w innym razie wygląda jak nieistniejący, także dla autora. Zapis wymaga `raporty.wlasne`, zmiana raportów firmy `raporty.firmowe`.
6. **Pola wrażliwe** (szyfrowane pola własne) wymagają `raporty.wrazliwe`, domyślnie tylko właściciel. Wartości filtra takiego pola nie da się zapisać w definicji — podaje się ją przy uruchomieniu.
7. **Ta sama droga co raporty wbudowane.** Raport użytkownika ma kod `wlasny.{id}` i trafia do katalogu przez `IReportProvider`, więc wykonanie, eksport, limity i audyt są wspólne. Klucz API może raporty czytać i uruchamiać, ale nie układać.
8. **Limity.** Źródło zwraca najwyżej `Raporty:MaksRekordowZrodla` (50 000) rekordów; powyżej jest błąd z prośbą o krótszy okres, nigdy cicho obcięta suma.
9. **Ekran.** Wykres jest zwykłym HTML bez biblioteki, w kolorach z motywu; dokładne liczby zawsze są w tabeli. Sortowanie i filtr działają w przeglądarce, sumy zostają z serwera. Ostatnie parametry są pamiętane osobno dla użytkownika i firmy. W przeglądarce na stałe zostają tylko okresy, wybory i liczby raportów wbudowanych; teksty (np. nazwisko, NIP) i filtry raportów własnych znikają po odświeżeniu strony.

## Konsekwencje

- Grupowanie odbywa się w pamięci serwera. Przy bardzo dużych firmach potrzebne będą zapytania agregujące (O-12a-1) i zadania w tle (O-12a-3).
- Raport ze źródła usuniętej wtyczki nie działa, ale osoba uprawniona widzi go na liście definicji i może usunąć.
- Usunięte pole własne powoduje błąd z nazwą pola przy uruchomieniu; raport trzeba poprawić.
