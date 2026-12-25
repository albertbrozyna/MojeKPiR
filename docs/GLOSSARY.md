# Glosariusz PL → EN

Konwencja nazewnictwa: ADR-001. Nazwy w kodzie domenowym są polskie bez znaków diakrytycznych (kolumna „Nazwa w kodzie”). Podstawy prawne wymagają weryfikacji w źródłach pierwotnych na początku etapu, który z nich korzysta (rejestr: `docs/ZRODLA.md`); wpis „do weryfikacji (V-xx)” oznacza, że przepis nie został jeszcze sprawdzony.

| Termin PL | Nazwa w kodzie | Odpowiednik EN | Definicja | Podstawa prawna |
|---|---|---|---|---|
| Firma (Tenant) | `Firma`, `TenantId` | Company / Tenant | Działalność gospodarcza prowadzona w systemie; jednostka izolacji danych (multi-tenancy). | — (pojęcie systemowe) |
| Kontrahent | `Kontrahent` | Counterparty / Business partner | Nabywca lub dostawca, z którym firma zawiera transakcje. | — |
| KPiR (Księga Przychodów i Rozchodów) | `Kpir` | Tax revenue and expense ledger | Uproszczona ewidencja podatkowa przychodów i kosztów osób fizycznych prowadzących działalność. | rozporządzenie MF w sprawie prowadzenia KPiR — do weryfikacji (V-01) |
| Wpis KPiR | `WpisKpir` | Ledger entry | Pojedynczy zapis w KPiR z liczbą porządkową (Lp) w roku. | j.w. (V-01) |
| Bufor | `Bufor` (status `Roboczy`) | Draft buffer | Wpisy przygotowane, jeszcze nieprzeniesione do księgi; bez Lp, edytowalne. | — (pojęcie systemowe) |
| Okres rozliczeniowy | `OkresRozliczeniowy` | Settlement period | Miesiąc lub kwartał, za który rozlicza się VAT/PIT; stany: Otwarty, Zamknięty, Zablokowany. | ustawy o VAT i PIT — do weryfikacji (V-07, V-08) |
| Remanent | `Remanent` | Inventory valuation | Wartość towarów, materiałów i półproduktów ustalona na podstawie spisu z natury. | rozporządzenie KPiR — do weryfikacji (V-18) |
| Spis z natury | `SpisZNatury` | Physical stocktaking | Inwentaryzacja ilościowo-wartościowa stanu magazynu na dany dzień. | rozporządzenie KPiR — do weryfikacji (V-18) |
| KSeF | `Ksef` | National e-Invoicing System (KSeF) | Krajowy System e-Faktur prowadzony przez MF. | ustawa o VAT (nowelizacja KSeF) — t.j. Dz.U. 2026 poz. 1263 (V-06, V-26) |
| Numer KSeF | `NumerKsef` | KSeF number | Identyfikator nadawany fakturze przyjętej przez KSeF. | j.w. (V-06) |
| UPO | `Upo` | Official Receipt Confirmation (UPO) | Urzędowe Poświadczenie Odbioru dokumentu przez system MF. | dokumentacja KSeF 2.0 (V-06) |
| FA(3) | `Fa3` | FA(3) e-invoice schema | Struktura logiczna e-faktury obowiązująca w KSeF. | XSD FA(3), crd.gov.pl (V-05) |
| JPK | `Jpk` | Standard Audit File for Tax (SAF-T, PL) | Jednolity Plik Kontrolny — ustrukturyzowany plik XML przekazywany do administracji skarbowej (np. JPK_V7, JPK_PKPIR). | struktury JPK MF — do weryfikacji (V-02, V-03, V-04) |
| MPP | `Mpp` | Split payment mechanism | Mechanizm podzielonej płatności VAT. | ustawa o VAT art. 108a |
| OO (odwrotne obciążenie) | `OdwrotneObciazenie` | Reverse charge | Rozliczenie VAT przez nabywcę zamiast sprzedawcy. | ustawa o VAT — do weryfikacji (V-07) |
| WDT | `Wdt` | Intra-Community supply of goods | Wewnątrzwspólnotowa dostawa towarów. | ustawa o VAT — do weryfikacji (V-03) |
| WNT | `Wnt` | Intra-Community acquisition of goods | Wewnątrzwspólnotowe nabycie towarów. | ustawa o VAT — do weryfikacji (V-03) |
| Biała Lista | `BialaLista` | VAT whitelist | Wykaz podatników VAT z rachunkami bankowymi prowadzony przez KAS. | art. 96b ustawy o VAT, art. 117ba Ordynacji, art. 22p ustawy o PIT (V-13, ADR-095) |
| VIES | `Vies` | VAT Information Exchange System | Unijny system weryfikacji numerów VAT UE. | ec.europa.eu/taxation_customs/vies (V-13, ADR-095) |
| Faktura cykliczna (harmonogram) | `HarmonogramFaktur` | Recurring invoice | Przepis, według którego w ustalone dni powstaje szkic albo faktura. | — (ADR-104) |
| Paczka przelewów | `PaczkaPrzelewow` | Payment batch | Zestaw przelewów sprawdzany razem i zapisywany do jednego pliku dla banku. | — (ADR-098) |
| Ryczałt | `Ryczalt` | Lump-sum tax on recorded revenue | Ryczałt od przychodów ewidencjonowanych. | ustawa o zryczałtowanym podatku — do weryfikacji (V-14) |
| Skala | `Skala` | Progressive tax scale | Opodatkowanie według skali podatkowej. | ustawa o PIT — do weryfikacji (V-08) |
| Liniowy | `Liniowy` | Flat-rate income tax | Podatek liniowy od dochodu z działalności. | ustawa o PIT — do weryfikacji (V-08) |
| Zaliczka | `Zaliczka` | Advance tax payment | Zaliczka na podatek dochodowy za miesiąc/kwartał. | ustawa o PIT — do weryfikacji (V-08) |
| ŚT (środek trwały) | `SrodekTrwaly` | Fixed asset | Składnik majątku o przewidywanym okresie używania > 1 rok, amortyzowany. | ustawa o PIT art. 22a i n. — do weryfikacji (V-11) |
| WNiP | `WartoscNiematerialna` | Intangible asset | Wartości niematerialne i prawne. | ustawa o PIT art. 22b — do weryfikacji (V-11) |
| KŚT | `Kst` | Fixed asset classification (KŚT) | Klasyfikacja Środków Trwałych. | rozporządzenie RM w sprawie KŚT — do weryfikacji (V-11) |
| DEK | `Dek` | Data Encryption Key | Klucz szyfrujący dane (per tenant), sam szyfrowany KEK. | — (ADR-018) |
| KEK | `Kek` | Key Encryption Key | Klucz główny szyfrujący klucze DEK, z `IKeyProvider`. | — (ADR-018) |
| Storno | `Storno` | Reversal entry | Wpis korygujący o przeciwnym znaku, z odwołaniem do korygowanego wpisu (księga append-only). | — (zasada systemowa, CLAUDE.md) |
