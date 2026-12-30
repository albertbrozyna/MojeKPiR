# ADR-108: Raport zgodności dla kontroli (etap 25)

- **Status:** Zaproponowany
- **Data:** 2026-12-30
- **Etap:** 25 (rozwija ADR-013/13b: kopie zapasowe, weryfikację łańcucha audytu i wzorzec zadań w tle)
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Przy kontroli (US, KAS, biegły) firma musi szybko wydać komplet dokumentów za okres: księgę, ewidencje VAT, pliki JPK, dowody z KSeF, wykaz środków trwałych, ewidencje przebiegu i dowód, że dane nie były zmieniane. Dane są w programie, ale rozproszone po modułach, a dowód niezmienności (łańcuch audytu) widzi tylko program. Kopia zapasowa nie jest do tego dobra: jest zaszyfrowana, służy do odtwarzania i zawiera całą bazę.

## Decyzje

1. **Pakiet ZIP za okres (`POST /api/v1/raport-zgodnosci`).** Zlecenie (`od`, `do`, opcjonalnie lista sekcji) tworzy zadanie w tle (job Quartz `raport-zgodnosci-kolejka`, osobny zakres DI, kontekst firmy i transakcja na zlecenie, błąd zlecenia kończy je statusem `Blad` w nowej transakcji — kolejka się nie zapętla). Operacja wymaga uprawnienia `raport-zgodnosci.generuj` i świeżego potwierdzenia tożsamości (step-up); pobranie pliku (`GET …/{id}/plik`) też i trafia do audytu. Limity: okres ≤ 5 lat, 2 aktywne zlecenia na firmę, rozmiar pakietu 128 MiB, ważność pliku 72 h (`RaportZgodnosci:*`).
2. **Rejestr `IComplianceSection`.** Jedna klasa = jedna sekcja (kod, klucz tłumaczenia nazwy, kolejność, wymagane uprawnienie), wykrywana skanem wszystkich włączonych assembly (rdzeń i pluginy) — nowa sekcja nie wymaga edycji istniejących plików (OCP). Sekcja pisze wyłącznie do swojego katalogu w ZIP-ie przez `IComplianceFiles` (biała lista nazw) i czyta dane zwykłymi portami modułów (filtry EF + RLS). Nazwy sekcji, ostrzeżenia, nagłówki kolumn i kody problemów weryfikacji to klucze tłumaczeń (pl i en).
3. **Sekcje wbudowane:** `kpir` (raport `kpir.ksiega` na każdy miesiąc, CSV + PDF), `ryczalt` (`ryczalt.ewidencja`), `vat` (`vat.ewidencja`, sprzedaż i zakup na miesiąc), `jpk` (XML plików z archiwum JPK, poza zastąpionymi, i wykaz ze skrótem, statusem, datą wysyłki oraz numerem referencyjnym), `ksef-faktury` (dokładnie te bajty FA, które wysłano), `ksef-upo`, `srodki-trwale` (wykaz), `przebieg` (raport `pojazdy.przebieg` na pojazd; art. 86a ust. 7 ustawy o VAT) i `audyt` (wpisy dziennika za okres w NDJSON + `weryfikacja-lancucha.json`). Raporty z katalogu raportów są użyte ponownie — pakiet pokazuje to samo, co ekran. Raport obcięty limitem wierszy kończy sekcję błędem, a nie cichą połowiczną treścią.
4. **Uprawnienia zlecającego zawężają pakiet.** Pakiet obejmuje przecięcie żądanych sekcji z tymi, do których zlecający ma uprawnienie (np. `kpir.odczyt`, `audyt.przegladaj`); wskazanie niedostępnej sekcji to błąd 400. Pakiet nie omija więc uprawnień modułów. Raporty wewnątrz pakietu działają bez uprawnień wrażliwych (pola z `raporty.wrazliwe` pominięte). Uprawnienia `raport-zgodnosci.przegladaj` i `raport-zgodnosci.generuj` mają znacznik `DlaAudytora` (rola Auditor je dostaje; Viewer nie).
5. **Manifest i podpis.** `manifest.json` zawiera okres, firmę, identyfikator zlecenia, status każdej sekcji (ok / pusta / blad, ostrzeżenia, metadane, m.in. hash głowy łańcucha audytu) oraz rozmiar i SHA-256 każdego pliku. `manifest.sig` to HMAC-SHA256 dokładnych bajtów manifestu kluczem pochodnym (HKDF) od losowego klucza zlecenia. Klucz jest owinięty kluczem tenanta (koperta, jak sekrety webhooków i klucz kopii), nie opuszcza serwera, jest re-szyfrowany przy rotacji DEK (`IReencryptable`). Weryfikacja (`GET …/{id}/weryfikacja` dla zapisanego pliku oraz `POST …/weryfikacja` dla przesłanej kopii) sprawdza podpis w stałym czasie, skróty i rozmiary wszystkich plików, brak plików spoza manifestu i niedozwolone nazwy wpisów (zip slip); limit rozmiaru po rozpakowaniu chroni przed zip bombą. Pakiet innej firmy nie przejdzie weryfikacji.
6. **Łańcuch audytu.** Weryfikacja obejmuje cały łańcuch firmy (nie tylko okres), więc zmiana lub obcięcie wcześniejszych wpisów też zostanie wykryte; wynik i hash głowy są w `weryfikacja-lancucha.json`, w manifeście i na zleceniu. Przerwany łańcuch daje ostrzeżenie w sekcji, nie przerywa pakietu. Granice okresu audytu liczone są w UTC (pole `strefa` w manifeście).
7. **Przechowywanie.** Plik ZIP leży w tabeli `zlecenia_raportu_zgodnosci` (bytea, RLS) do upływu ważności; potem jest usuwany (status `Wygasl`), a zapis z kluczem podpisu i skrótami zostaje, więc kopia przekazana kontrolerowi nadal da się zweryfikować. Tabela jest świadomie wyłączona z kopii zapasowej (wynik pochodny, klucz owinięty DEK źródłowej firmy).
8. **Niekompletność jest jawna.** Błąd jednej sekcji nie przerywa pakietu: sekcja dostaje status `blad`, a pakiet `kompletny = false` (w manifeście i na zleceniu).

## Alternatywy odrzucone

- *Rozszerzenie kopii zapasowej o „tryb dla kontroli”*: kopia jest szyfrowana i dotyczy całej bazy, a kontroler potrzebuje czytelnych plików i wyboru okresu.
- *Podpis asymetryczny lub kwalifikowany w tej wersji*: wymaga decyzji o tym, czyj jest klucz i certyfikat (O-25-3); HMAC daje wykrywanie zmian po stronie firmy, nie dowód dla osoby trzeciej.

## Konsekwencje

- Kontroler dostaje czytelne pliki i hash głowy audytu, ale poprawność podpisu może potwierdzić tylko system firmy (O-25-3).
- Pakiet jest budowany w pamięci (limit 128 MiB) — duże firmy będą potrzebować magazynu zewnętrznego (O-25-4).
