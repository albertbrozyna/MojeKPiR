# ADR-074: Auto-księgowanie faktury sprzedaży do KPiR (07a-2)

- **Status:** Przyjęty (do akceptacji właściciela: D-07a2-1, D-07a2-2 w BACKLOG)
- **Data:** 2026-12-20
- **Etap:** 07a-2
- **Decydujący:** sesja (domyślne rozstrzygnięcia; pytania do właściciela w BACKLOG)

## Kontekst

`Faktura` (ADR-073) publikuje `FakturaWystawiona` przez outbox. Księga KPiR (ADR-031) ma bufor (zapis roboczy) i księgowanie z Lp. Etap łączy je:
wystawiona faktura sprzedaży ma sama trafić do bufora księgi — bez omijania okresów, authz, RLS ani audytu — i bez zaszywania w kodzie kolumny
przychodu (numer kolumny to 7 we wzorze 2019/2025, 9 w 2026; kod pola jest taki sam, ale mapowanie ma pochodzić z danych).

## Źródła

- Ustawa o PIT, t.j. Dz.U. 2026 poz. 592 (`docs/zrodla/pit/`): art. 14 ust. 1 (przychód u podatnika VAT — kwota netto) i ust. 1c (data przychodu:
  dzień wydania rzeczy/wykonania usługi, **nie później niż** dzień wystawienia faktury albo uregulowania należności), art. 14c (metoda kasowa:
  przychód w dniu uregulowania należności, ust. 2) — zob. `docs/zrodla/pit/2026-12-15_przeglad-pit-e-kpir.md` §1.2–1.3.
- Rozporządzenie w sprawie KPiR: Dz.U. 2019 poz. 2544 ze zm. (wzór dla 2025), Dz.U. 2025 poz. 1299 (wzór 2026) — kolumny 7/9 „wartość sprzedanych towarów i usług”,
  identyfikator podatkowy zamiast nazwy i adresu (obj. wzoru 2026), numer KSeF w osobnej kolumnie.

## Decyzje

1. **Kontrakt `IPostingRule`** (Application, `Kpir/Autoksiegowanie`): reguła rozpoznaje dokument (`DokumentDoKsiegowania` — migawka bez agregatów),
   wylicza datę zdarzenia i proponuje `DaneWpisuKpir` na podstawie wzoru obowiązującego **w dniu zdarzenia**. Nie zapisuje niczego sama. Rejestracja:
   skan assembly (rdzeń, moduły, pluginy) → `RejestrReguKsiegowania` (duplikat kodu = błąd startu). Nowy typ dokumentu = nowa klasa reguły + nowy wpis danych.
2. **Dane reguły** `kpir.reguly_ksiegowania` (z datą obowiązywania, status Zweryfikowana): kod reguły, `poleKwoty` (kod pola wzoru), `kwotaZrodlowa` (Netto/Brutto),
   `dataZdarzenia` (strategia: najwcześniejsza z dat sprzedaży i wystawienia wg art. 14 ust. 1c albo data wystawienia), pola numeru dowodu/KSeF/kontrahenta/identyfikatora,
   klucz opisu. Dwa rekordy: 2025 (wzór 2019, bez identyfikatora i KSeF) i od 2026. Rekord pól wskazuje kody pól wzoru — pole, którego wzór nie ma, jest pomijane
   (kontrahent: identyfikator, gdy jest — wtedy bez nazwy i adresu, wg objaśnień wzoru 2026).
3. **Konsument `FakturaWystawionaAutoksiegowanieHandler`** (`IEventHandler<FakturaWystawiona>`): przełącza tenant (jak inne konsumenty outboxa), ładuje fakturę
   (migawka nabywcy, numer, sumy) i woła `AutoksiegowanieDokumentow`. Tworzy zapis **roboczy** — księgowanie (Lp) pozostaje decyzją użytkownika (`ZaksiegujWpisyKpir`),
   więc w buforze można go poprawić lub usunąć przed zaksięgowaniem.
4. **Idempotencja w trzech warstwach:** (a) skrzynka odbiorcza outboxa (`inbox_consumed`: wiadomość × konsument), (b) rejestr `kpir_autoksiegowanie` z unikalnością
   (tenant, dokument, reguła) — serwis nie robi nic drugi raz, (c) unikalny indeks `ux_kpir_wpisy_zrodlo` (tenant, `dokument_zrodlowy_id`, `regula_zrodlowa`)
   na zapisach księgi. `WpisKpir` dostał `DokumentZrodlowyId` i `RegulaZrodlowa` (plik partial; zapisy ręczne mają `null`).
5. **Rejestr wyniku `AutoksiegowanieDokumentu`** (RLS, backup): status `WpisUtworzony` / `Pominiety` / `Odrzucony`, kod powodu (klucz tłumaczenia błędu),
   data zdarzenia, liczba prób; zdarzenia `kpir.autoposting_done` / `kpir.autoposting_rejected` (outbox → webhooki/powiadomienia).
6. **Metoda kasowa (art. 14c):** gdy w roku wystawienia faktury istnieje znacznik `MetodaKasowaKpir` (07b-1), faktura **nie** jest księgowana jako przychód przy wystawieniu
   — rejestr dostaje status `Pominiety` z kodem `kpir.autoksiegowanie_metoda_kasowa`. Przychód powstaje przy uregulowaniu należności (art. 14c ust. 2) — to zadanie ewidencji
   faktur kasowych (07b-1) i przyszłych płatności (O-05a2-3), nie tego etapu. Pominięcie nie jest ponawiane.
7. **Okres zamknięty/zablokowany:** konsument **nie rzuca wyjątku** (outbox ponawiałby w nieskończoność z backoffem aż do dead-letter, a użytkownik nie miałby sygnału).
   Przyczyny biznesowe (okres nieotwarty, brak reguły/wzoru na dzień, waluta obca, błąd walidacji zapisu) zapisują rekord `Odrzucony` z kodem i zdarzeniem; wiadomość outboxa
   jest uznana za obsłużoną. Użytkownik z `kpir.edycja` ponawia ręcznie (`POST /api/v1/kpir/autoksiegowanie/{id}/ponow`) po odblokowaniu okresu lub uzupełnieniu danych;
   lista: `GET /api/v1/kpir/autoksiegowanie?status=` (`kpir.odczyt`). **Nie** przesuwamy zapisu do innego okresu — data zdarzenia to fakt gospodarczy (art. 14 ust. 1c).
   Wyjątki infrastruktury (baza, współbieżność) nadal wracają do outboxa (ponowienie z backoffem).
8. **Tylko PLN:** faktura w walucie obcej jest odrzucana (`kpir.autoksiegowanie_waluta`) — przeliczenie kursem to 05b (Faktura i tak jest dziś tylko PLN).
9. **Opis zdarzenia** z klucza tłumaczenia `kpir.autoksiegowanie.opis_sprzedazy` (pl/en), parametr: numer faktury.

## Konsekwencje

- Migracja `KpirAutoksiegowanie`: kolumny `dokument_zrodlowy_id`, `regula_zrodlowa` w `kpir_wpisy`, tabela `kpir_autoksiegowanie` (RLS, grant dla roli aplikacji), indeksy unikalne. Skrypt
  SQL (`db/scripts`) nie powstał — katalogu nie ma w repo od wcześniejszych etapów (BACKLOG O-07a2-8).
- `WpisKpirDto` ma dodatkowe pola `dokumentZrodlowyId`, `regulaZrodlowa` (zmiana addytywna; klient generowany do odświeżenia).
- Luki: BACKLOG O-07a2-1…8, decyzje D-07a2-1/2.
