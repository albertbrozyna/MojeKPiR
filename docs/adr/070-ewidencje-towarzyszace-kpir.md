# ADR-070: Ewidencje towarzyszące KPiR — zestawienie sprzedaży, raporty fiskalne, faktury kasowe i metoda kasowa

- **Status:** Zaproponowany (do akceptacji właściciela; pytania P-12–P-14 w BACKLOG, zależność od P-06)
- **Data:** 2026-12-17
- **Etap:** 07b-1
- **Decydujący:** właściciel projektu

## Kontekst

Rozporządzenie KPiR (Dz.U. 2025 poz. 1299, od 2026 r.) wymaga zapisów przychodów z raportów fiskalnych (§ 12 — dobowe albo miesięczne,
korekty dowodem wewnętrznym ze znakiem minus) i z zestawienia sprzedaży (§ 17–18 — wpis do zestawienia raz dziennie, do księgi jedną pozycją
na koniec miesiąca, § 11 ust. 3 pkt 2). Ustawa o PIT (t.j. Dz.U. 2026 poz. 592) wymaga przy metodzie kasowej (art. 14c; limit 2 000 000 zł
od 2026 r., Dz.U. 2025 poz. 1858) ewidencji faktur kasowych (art. 24a ust. 1da). Moduł faktur (05a-2) jest zablokowany.

## Decyzja

1. **Jedna encja `EwidencjaSprzedazyKpir` na (firma, rodzaj, rok, miesiąc)** z pozycjami w jsonb — rodzaj `ZestawienieSprzedazy` albo
   `KasaRejestrujaca`. Rodzaje pozycji (sprzedaż nieudokumentowana fakturą, raport dobowy, raport miesięczny, korekta raportu) są **danymi**
   reguły `kpir.rodzaje_pozycji_ewidencji_sprzedazy` z datą obowiązywania: ewidencja, znak w księdze, kolumna wzoru (`poleKsiegi`), sposób wpisu
   (`ZbiorczyMiesieczny` | `KazdaPozycja`), wymagane dane (numer, oznaczenie raportu, przyczyna), „na koniec miesiąca” i wzajemne wykluczenia
   (raport dobowy ↔ miesięczny w jednym miesiącu). Nowy rodzaj = nowy rekord danych.
2. **Wpis do księgi** tworzy zapisy zbiorcze w buforze (bez kol. 3–7, objaśnienie 1): zestawienie — jeden zapis z ostatnim dniem miesiąca;
   raporty i korekty — zapis z każdej pozycji z jej datą, korekta ze znakiem minus (§ 12 ust. 5). Ewidencja trzyma identyfikatory zapisów;
   jest niezmienialna, dopóki istnieje którykolwiek z nich (usunięcie z bufora zwalnia ją). Zmiany ewidencji, wpis i usunięcie są odrzucane,
   gdy miesiąc księgi nie jest otwarty (zamknięte okresy niemodyfikowalne).
3. **Faktury kasowe** — osobna encja `FakturaKasowaKpir` (data wystawienia, numer unikalny w roku, kwota należności, lista uregulowań — także
   częściowych, art. 14c ust. 3); data uregulowania całości i data powstania przychodu z każdego uregulowania (nie później niż upływ okresu
   z reguły od wystawienia, art. 14c ust. 2 pkt 1) liczone, nie wpisywane. Dane ręczne do czasu modułu faktur.
4. **Znacznik metody kasowej** — encja `MetodaKasowaKpir` per rok (przychód roku poprzedniego, data oświadczenia albo kontynuacja wyboru,
   data rozpoczęcia działalności). Limit, termin oświadczenia (20 lutego; rozpoczynający — 20. dzień miesiąca następnego, grudzień — koniec
   roku) i okres do powstania przychodu to reguła `kpir.metoda_kasowa` (dane z datą obowiązywania, nie kod).
5. Kwoty ewidencji są kwotami przychodu (netto); tryb brutto z § 13 nie jest obsługiwany do rozstrzygnięcia P-06.
6. Uprawnienie `kpir.ewidencje` (odczyt przez `kpir.odczyt`), audyt przez `IAuditSubject`, RLS i filtr tenanta dla trzech nowych tabel,
   metadane UI z układami (`kpir.ewidencje.lista`, `kpir.ewidencja.formularz`, `kpir.ewidencja.pozycja`, `kpir.faktury_kasowe.lista`,
   `kpir.faktura_kasowa.formularz`, `kpir.faktura_kasowa.uregulowanie`, `kpir.metoda_kasowa.formularz`) i `_actions` z rejestru.

## Konsekwencje

- Ewidencje za lata 2020–2025 (rozporządzenie 2019, inna konstrukcja zestawienia) nie są obsługiwane (O-07b1-1).
- Auto-księgowanie z faktur (07a-2) dołoży automatyczne pozycje ewidencji faktur kasowych i wpis przychodu w dniu uregulowania (O-07b1-3). Od 11j pozycje przepisuje się z rozrachunków po wyborze faktur przez użytkownika, a od 11k przychód trafia do księgi w dniu zapłaty (ADR-122).
- Znacznik metody kasowej zasila `Kasowy_PIT` w JPK_PKPIR od etapu 07c-2 (ADR-071).
- Liczba porządkowa zestawienia sprzedaży jest ciągła od początku roku (decyzja właściciela 2026-12-17, P-13): domena numeruje pozycje w miesiącu, widok i opis zapisu w księdze dodają liczbę pozycji zestawień wcześniejszych miesięcy roku; ewidencja raportów fiskalnych zachowuje numerację miesięczną.
