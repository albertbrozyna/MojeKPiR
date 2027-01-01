# Uprawnienia i mapowanie ról

Plik generowany testem `PermissionCatalogTests` z implementacji `IPermissionProvider` modułów (`UPDATE_SNAPSHOTS=1` odświeża). Nie edytować ręcznie.

Format uprawnień: `{zasob}.{akcja}` (ADR-016). Deny by default. Role systemowe per tenant są szablonami wyliczanymi z katalogu:
Owner = cały katalog; Accountant = wszystko poza `[TylkoWlasciciel]`; Viewer = `*.odczyt`; Auditor = `*.odczyt` + `[DlaAudytora]`.
Uprawnienie globalne `firma.utworz` (każdy zalogowany) nie należy do katalogu.

| Uprawnienie | Moduł | Opis | Owner | Accountant | Viewer | Auditor |
|---|---|---|---|---|---|---|
| `akcje.dostosowanie` | Akcje | Dostosowanie przycisków firmy i definiowanie akcji własnych (webhook) | ✓ | — | — | — |
| `akcje.odczyt` | Akcje | Podgląd katalogu akcji i dostosowań przycisków | ✓ | ✓ | ✓ | ✓ |
| `akcje.preferencje` | Akcje | Własne dostosowania przycisków (widoczne tylko dla użytkownika) | ✓ | ✓ | — | — |
| `akcje.uruchamianie` | Akcje | Uruchamianie akcji własnych firmy | ✓ | ✓ | — | — |
| `audyt.przegladaj` | Security | Przeglądanie dziennika audytu | ✓ | ✓ | — | ✓ |
| `audyt.weryfikuj` | Security | Weryfikacja łańcucha audytu | ✓ | ✓ | — | ✓ |
| `backup.odczyt` | Backup | Podgląd listy i stanu kopii zapasowych oraz operacji przywracania | ✓ | — | — | — |
| `backup.przywroc` | Backup | Przywracanie kopii zapasowej do pustej firmy | ✓ | — | — | — |
| `backup.utworz` | Backup | Tworzenie i pobieranie kopii zapasowej firmy (eksport wszystkich danych) | ✓ | — | — | — |
| `czlonkowie.odczyt` | Tenancy | Podgląd członków firmy | ✓ | ✓ | ✓ | ✓ |
| `czlonkowie.przypisz-role` | Tenancy | Przypisywanie ról członkom | ✓ | — | — | — |
| `czlonkowie.zapros` | Tenancy | Zapraszanie członków | ✓ | — | — | — |
| `czlonkowie.zarzadzaj` | Tenancy | Zawieszanie, przywracanie i usuwanie członków | ✓ | — | — | — |
| `dodatki.odczyt` | Dodatki | Podgląd ekranów dodatków (każdy ekran wymaga też własnego uprawnienia) | ✓ | ✓ | ✓ | ✓ |
| `dostep-biura.odczyt` | Biuro | Podgląd powiązań z biurem rachunkowym i dziennika dostępu biura | ✓ | — | — | — |
| `dostep-biura.zarzadzaj` | Biuro | Zgoda na dostęp biura, ustalanie sufitu ról i odwoływanie dostępu biura | ✓ | — | — | — |
| `faktury-cykliczne.automat` | Faktury cykliczne | Zgoda na wystawianie (i wysyłanie) faktur bez sprawdzania | ✓ | — | — | — |
| `faktury-cykliczne.edycja` | Faktury cykliczne | Tworzenie, zmiana, uruchamianie i wstrzymywanie harmonogramów faktur | ✓ | ✓ | — | — |
| `faktury-cykliczne.odczyt` | Faktury cykliczne | Podgląd harmonogramów faktur cyklicznych i ich historii | ✓ | ✓ | ✓ | ✓ |
| `faktury.edycja` | Faktury | Tworzenie i edycja szkiców faktur, usuwanie szkiców | ✓ | ✓ | — | — |
| `faktury.korekty` | Faktury | Tworzenie faktur korygujących | ✓ | ✓ | — | — |
| `faktury.odczyt` | Faktury | Podgląd faktur i typów dokumentów | ✓ | ✓ | ✓ | ✓ |
| `faktury.wystaw` | Faktury | Wystawianie faktur (nadanie numeru, zamrożenie treści) | ✓ | ✓ | — | — |
| `faktury.wysylka` | Faktury | Wysyłanie faktur e-mailem do kontrahentów | ✓ | ✓ | — | — |
| `firma-podatnik.edycja` | Firmy | Zmiana danych osobowych podatnika i kodu urzędu skarbowego | ✓ | ✓ | — | — |
| `firma-podatnik.wglad` | Firmy | Wgląd w dane osobowe podatnika (imię, nazwisko, data urodzenia) i kod urzędu skarbowego | ✓ | ✓ | — | — |
| `firma.edycja` | Firmy | Edycja danych firmy | ✓ | ✓ | — | — |
| `firma.odczyt` | Firmy | Podgląd danych i ustawień firmy | ✓ | ✓ | ✓ | ✓ |
| `firma.stan-poczatkowy` | Firmy | Wprowadzanie i zatwierdzanie stanu początkowego | ✓ | ✓ | — | — |
| `firma.ustawienia-podatkowe` | Firmy | Zmiana ustawień podatkowych firmy | ✓ | ✓ | — | — |
| `jpk.generuj` | Jpk | Generowanie plików JPK | ✓ | ✓ | — | — |
| `jpk.odczyt` | Jpk | Podgląd, walidacja i pobieranie wygenerowanych plików JPK | ✓ | ✓ | ✓ | ✓ |
| `jpk.zatwierdz` | Jpk | Zatwierdzanie plików JPK i oznaczanie ich jako wysłanych | ✓ | ✓ | — | — |
| `kalendarz.odczyt` | Kalendarz | Podgląd kalendarza terminów, terminów własnych i źródeł terminów | ✓ | ✓ | ✓ | ✓ |
| `kalendarz.zarzadzanie` | Kalendarz | Tworzenie, zmiana i usuwanie terminów własnych oraz włączanie źródeł terminów | ✓ | ✓ | — | — |
| `katalog.edycja` | Katalog | Tworzenie i edycja pozycji katalogu, archiwizacja | ✓ | ✓ | — | — |
| `katalog.odczyt` | Katalog | Podgląd katalogu towarów i usług | ✓ | ✓ | ✓ | ✓ |
| `kategorie-kosztow.zarzadzaj` | Zakupy | Zarządzanie kategoriami kosztów firmy | ✓ | ✓ | — | — |
| `klienci-firmy.zapros` | Biuro | Zapraszanie użytkowników-klientów (rola Klient) do firmy | ✓ | — | — | — |
| `klucze-api.odczyt` | Tenancy | Podgląd kluczy API | ✓ | — | — | — |
| `klucze-api.zarzadzaj` | Tenancy | Tworzenie i odwoływanie kluczy API | ✓ | — | — | — |
| `kontrahenci.edycja` | Kontrahenci | Tworzenie i edycja kontrahentów | ✓ | ✓ | — | — |
| `kontrahenci.odczyt` | Kontrahenci | Podgląd kontrahentów | ✓ | ✓ | ✓ | ✓ |
| `kontrahenci.weryfikuj` | Kontrahenci | Sprawdzanie kontrahentów w wykazie podatników VAT i VIES | ✓ | ✓ | — | — |
| `kpir.edycja` | Kpir | Tworzenie, zmiana i usuwanie zapisów w buforze księgi | ✓ | ✓ | — | — |
| `kpir.ewidencje` | Kpir | Prowadzenie zestawienia sprzedaży, raportów fiskalnych, ewidencji faktur kasowych i metody kasowej | ✓ | ✓ | — | — |
| `kpir.korekty` | Kpir | Storno i korekta treści zaksięgowanych zapisów | ✓ | ✓ | — | — |
| `kpir.ksieguj` | Kpir | Księgowanie zapisów z bufora (nadanie liczby porządkowej) | ✓ | ✓ | — | — |
| `kpir.odblokuj` | Kpir | Odblokowanie zamkniętego lub zablokowanego miesiąca księgi | ✓ | — | — | — |
| `kpir.odczyt` | Kpir | Podgląd podatkowej księgi przychodów i rozchodów, jej wzoru i słowników | ✓ | ✓ | ✓ | ✓ |
| `kpir.okresy` | Kpir | Zamykanie i blokowanie miesięcy księgi | ✓ | ✓ | — | — |
| `kpir.spis` | Kpir | Sporządzanie, zatwierdzanie i wpisywanie do księgi spisów z natury | ✓ | ✓ | — | — |
| `ksef.import` | Ksef | Pobieranie list faktur z KSeF, import faktur zakupu i ich pomijanie | ✓ | ✓ | — | — |
| `ksef.konfiguracja` | Ksef | Połączenie firmy z KSeF: środowisko, poświadczenia, certyfikat offline i komunikaty o awariach | ✓ | — | — | — |
| `ksef.odczyt` | Ksef | Podgląd wysyłek do KSeF, sesji, UPO i stanu połączenia | ✓ | ✓ | ✓ | ✓ |
| `ksef.uzgodnienia` | Ksef | Wyjaśnianie różnic między KSeF a programem | ✓ | ✓ | — | — |
| `ksef.wysylka` | Ksef | Wysyłanie faktur do KSeF, wystawianie ich w trybie offline i ponawianie wysyłek | ✓ | ✓ | — | — |
| `kursy-walut.odczyt` | KursyWalut | Podgląd kursów walut (ostatni kurs NBP przed dniem) | ✓ | ✓ | ✓ | ✓ |
| `numeracja.odczyt` | Dokumenty | Podgląd serii numeracji dokumentów | ✓ | ✓ | ✓ | ✓ |
| `numeracja.zarzadzaj` | Dokumenty | Tworzenie i zmiana serii numeracji dokumentów | ✓ | ✓ | — | — |
| `ocr.akceptuj` | Ocr | Akceptacja lub odrzucenie szkicu odczytu danych, powiązanie kontrahenta | ✓ | ✓ | — | — |
| `ocr.odczyt` | Ocr | Podgląd zadań odczytu danych z dokumentów (OCR) i ich szkiców | ✓ | ✓ | ✓ | ✓ |
| `ocr.zlec` | Ocr | Zlecanie odczytu danych z załączników (PDF, skany) | ✓ | ✓ | — | — |
| `pit.edycja` | Pit | Odliczenia PIT i rejestrowanie wpłat | ✓ | ✓ | — | — |
| `pit.odczyt` | Pit | Podgląd zaliczek PIT, odliczeń, wpłat i rozliczenia rocznego | ✓ | ✓ | ✓ | ✓ |
| `pit.symulacja` | Pit | Zapisywanie i usuwanie scenariuszy symulatora form opodatkowania | ✓ | ✓ | — | — |
| `pit.zatwierdz` | Pit | Zatwierdzanie i korygowanie zaliczek PIT | ✓ | ✓ | — | — |
| `platnosci.edycja` | Rozrachunki | Rejestrowanie, przypisywanie i anulowanie płatności, potrącenia, ręczne rozrachunki | ✓ | ✓ | — | — |
| `pojazdy.edycja` | Pojazdy | Dodawanie i zmiana pojazdów, sposobu używania i informacji VAT-26 | ✓ | ✓ | — | — |
| `pojazdy.odczyt` | Pojazdy | Podgląd pojazdów, rozliczenia wydatków i ewidencji przebiegu | ✓ | ✓ | ✓ | ✓ |
| `pojazdy.przebieg` | Pojazdy | Prowadzenie i zamykanie ewidencji przebiegu | ✓ | ✓ | — | — |
| `pola-wlasne.odczyt` | PolaWlasne | Podgląd definicji pól własnych | ✓ | ✓ | ✓ | ✓ |
| `pola-wlasne.zarzadzanie` | PolaWlasne | Tworzenie, zmiana i archiwizacja definicji pól własnych | ✓ | ✓ | — | — |
| `powiadomienia.odczyt` | Powiadomienia | Własna skrzynka powiadomień: lista, oznaczanie jako przeczytane, usuwanie i preferencje | ✓ | ✓ | ✓ | ✓ |
| `przelewy.akceptuj-ryzyko` | Przelewy | Akceptacja ryzyka przelewu, który nie przeszedł sprawdzenia | ✓ | — | — | — |
| `przelewy.generuj` | Przelewy | Tworzenie i pobieranie pliku przelewów do banku | ✓ | — | — | — |
| `przelewy.odczyt` | Przelewy | Podgląd paczek przelewów, wyników sprawdzenia i ustawień | ✓ | ✓ | ✓ | ✓ |
| `przelewy.przygotuj` | Przelewy | Przygotowanie i sprawdzanie paczek przelewów, anulowanie, oznaczanie jako zrealizowane | ✓ | ✓ | — | — |
| `przelewy.ustawienia` | Przelewy | Zmiana ustawień przelewów (obowiązkowe sprawdzenie, wagi, rachunek ZUS) | ✓ | — | — | — |
| `raport-zgodnosci.generuj` | RaportZgodnosci | Generowanie i pobieranie pakietu raportu zgodności dla kontroli (ZIP z manifestem i podpisem) | ✓ | ✓ | — | ✓ |
| `raport-zgodnosci.przegladaj` | RaportZgodnosci | Lista, stan i weryfikacja pakietów raportu zgodności dla kontroli | ✓ | ✓ | — | ✓ |
| `raporty.eksport` | Raporty | Eksport raportów do CSV/XLSX | ✓ | ✓ | — | ✓ |
| `raporty.firmowe` | Raporty | Tworzenie i zmiana raportów firmy | ✓ | ✓ | — | — |
| `raporty.odczyt` | Raporty | Katalog i uruchamianie raportów | ✓ | ✓ | ✓ | ✓ |
| `raporty.wlasne` | Raporty | Tworzenie i zmiana własnych raportów | ✓ | ✓ | — | — |
| `raporty.wrazliwe` | Raporty | Pola wrażliwe w raportach | ✓ | — | — | — |
| `reguly.odczyt` | Reguly | Podgląd reguł podatkowych z historią i źródłami | ✓ | ✓ | ✓ | ✓ |
| `rodo.anonimizuj` | Backup | Anonimizacja danych osobowych kontrahenta (RODO) | ✓ | — | — | — |
| `rodo.eksport` | Backup | Eksport danych osobowych kontrahenta (RODO art. 15/20) | ✓ | — | — | — |
| `role.edytuj` | Tenancy | Edycja ról i ich uprawnień | ✓ | — | — | — |
| `role.odczyt` | Tenancy | Podgląd ról i katalogu uprawnień | ✓ | ✓ | ✓ | ✓ |
| `role.usun` | Tenancy | Usuwanie ról | ✓ | — | — | — |
| `role.utworz` | Tenancy | Tworzenie ról | ✓ | — | — | — |
| `rozrachunki.odczyt` | Rozrachunki | Podgląd należności, zobowiązań i płatności | ✓ | ✓ | ✓ | ✓ |
| `ryczalt.edycja` | Ryczalt | Dodawanie, zmiana i usuwanie szkiców w ewidencji przychodów | ✓ | ✓ | — | — |
| `ryczalt.ksieguj` | Ryczalt | Księgowanie i stornowanie zapisów ewidencji przychodów | ✓ | ✓ | — | — |
| `ryczalt.odczyt` | Ryczalt | Podgląd ewidencji przychodów i rozliczeń ryczałtu | ✓ | ✓ | ✓ | ✓ |
| `ryczalt.okresy` | Ryczalt | Zamykanie i otwieranie miesięcy ewidencji przychodów | ✓ | ✓ | — | — |
| `ryczalt.zatwierdz` | Ryczalt | Zatwierdzanie i korygowanie ryczałtu za okres | ✓ | ✓ | — | — |
| `slowniki.edycja` | Slowniki | Tworzenie i edycja słowników własnych oraz ich pozycji, dezaktywacja | ✓ | ✓ | — | — |
| `slowniki.odczyt` | Slowniki | Podgląd słowników własnych i ich pozycji (listy wyboru) | ✓ | ✓ | ✓ | ✓ |
| `srodki-trwale.amortyzacja` | SrodkiTrwale | Naliczanie odpisów amortyzacyjnych z zapisem w księdze | ✓ | ✓ | — | — |
| `srodki-trwale.edycja` | SrodkiTrwale | Przyjmowanie, zmiana, zwiększanie wartości, likwidacja i sprzedaż środków trwałych | ✓ | ✓ | — | — |
| `srodki-trwale.odczyt` | SrodkiTrwale | Podgląd ewidencji środków trwałych i WNiP oraz planów amortyzacji | ✓ | ✓ | ✓ | ✓ |
| `tlumaczenia.odczyt` | Tlumaczenia | Podgląd i eksport nadpisań tłumaczeń firmy | ✓ | ✓ | ✓ | ✓ |
| `tlumaczenia.zarzadzanie` | Tlumaczenia | Zmiana języka firmy oraz własnego brzmienia komunikatów (nadpisania, import) | ✓ | — | — | — |
| `uklady.firma` | UkladyUI | Układy interfejsu całej firmy (udostępnianie, aktywacja, przywracanie) | ✓ | — | — | — |
| `uklady.odczyt` | UkladyUI | Podgląd układów interfejsu (formularze i listy) oraz katalogu pól | ✓ | ✓ | ✓ | ✓ |
| `uklady.preferencje` | UkladyUI | Własne układy interfejsu (widoczne tylko dla użytkownika) | ✓ | ✓ | — | — |
| `usuniecie-firmy.zarzadzaj` | Backup | Zlecanie, anulowanie i podgląd usunięcia firmy | ✓ | — | — | — |
| `vat.edycja` | Vat | Wskazywanie okresu ujęcia i uzupełnianie ewidencji VAT | ✓ | ✓ | — | — |
| `vat.odczyt` | Vat | Podgląd ewidencji i rozliczeń VAT oraz limitu zwolnienia | ✓ | ✓ | ✓ | ✓ |
| `vat.zatwierdz` | Vat | Zatwierdzanie i korygowanie rozliczeń VAT | ✓ | ✓ | — | — |
| `webhooki.odczyt` | Webhooki | Podgląd subskrypcji webhooków i dziennika dostaw | ✓ | ✓ | ✓ | ✓ |
| `webhooki.zarzadzanie` | Webhooki | Tworzenie, zmiana, rotacja sekretu, test i ponawianie webhooków wychodzących | ✓ | — | — | — |
| `windykacja.edycja` | Rozrachunki | Wystawianie, wysyłanie i anulowanie not odsetkowych i wezwań do zapłaty | ✓ | ✓ | — | — |
| `wyciagi.dopasuj` | Wyciagi | Dopasowywanie transakcji bankowych do rozrachunków i wpłat, pomijanie, cofanie i ustawienia parowania | ✓ | ✓ | — | — |
| `wyciagi.import` | Wyciagi | Import i wycofanie wyciągów bankowych, zarządzanie profilami CSV | ✓ | ✓ | — | — |
| `wyciagi.odczyt` | Wyciagi | Podgląd importów wyciągów, transakcji bankowych i profili CSV | ✓ | ✓ | ✓ | ✓ |
| `wymiana.eksport` | Wymiana | Eksport danych do plików (CSV/JSON/XLSX), także zadaniami asynchronicznymi | ✓ | ✓ | — | ✓ |
| `wymiana.import` | Wymiana | Import danych z plików (CSV/JSON/XLSX), zarządzanie profilami mapowań | ✓ | ✓ | — | — |
| `wymiana.odczyt` | Wymiana | Katalog wymiany danych, profile mapowań i historia importów | ✓ | ✓ | ✓ | ✓ |
| `zakupy.edycja` | Zakupy | Wprowadzanie i edycja szkiców dokumentów zakupu | ✓ | ✓ | — | — |
| `zakupy.odczyt` | Zakupy | Podgląd dokumentów zakupu i kategorii kosztów | ✓ | ✓ | ✓ | ✓ |
| `zakupy.zatwierdz` | Zakupy | Zatwierdzanie i anulowanie dokumentów zakupu | ✓ | ✓ | — | — |
| `zalaczniki.dodaj` | Zalaczniki | Dodawanie załączników i nowych wersji | ✓ | ✓ | — | — |
| `zalaczniki.odczyt` | Zalaczniki | Podgląd i pobieranie załączników | ✓ | ✓ | ✓ | ✓ |
| `zalaczniki.retencja` | Zalaczniki | Ustawianie okresu retencji załączników | ✓ | — | — | — |
| `zalaczniki.usun` | Zalaczniki | Usuwanie i przywracanie załączników | ✓ | ✓ | — | — |
| `zalaczniki.usun-po-retencji` | Zalaczniki | Usuwanie załączników po upływie retencji | ✓ | — | — | — |
| `zdrowie-ksiegi.odczyt` | ZdrowieKsiegi | Kontrole spójności ksiąg (bez uprawnienia modułu jego kontrole są pomijane) | ✓ | ✓ | ✓ | ✓ |
| `zus.edycja` | Zus | Ustawienia ZUS i rejestrowanie wpłat | ✓ | ✓ | — | — |
| `zus.odczyt` | Zus | Podgląd składek ZUS, wpłat i rozliczenia rocznego składki zdrowotnej | ✓ | ✓ | ✓ | ✓ |
| `zus.zatwierdz` | Zus | Zatwierdzanie i korygowanie składek ZUS | ✓ | ✓ | — | — |
