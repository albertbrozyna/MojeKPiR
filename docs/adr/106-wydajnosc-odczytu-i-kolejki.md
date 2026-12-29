# ADR-106: Wydajność odczytu, metryki i retencja kolejki zdarzeń (14b-2)

- **Status:** Zaproponowany
- **Data:** 2026-12-29
- **Etap:** 14b-2 (uzupełnia ADR-008 i ADR-015)
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Pomiar na firmie z 38,7 tys. zapisów pokazał, że większość czasu ekranów rozliczeniowych nie szła na liczenie, tylko na powtarzane pytania do bazy. Kalendarz w jednym żądaniu wczytywał całą tabelę reguł kilkadziesiąt razy, osobno pytał o zapisy VAT dla każdego terminu i dla każdego SQL-a od nowa otwierał połączenie, a otwarcie to reset sesji i ustawienie zmiennych RLS. Tabele kolejki zdarzeń rosły bez końca, choć ADR-008 przewidywał sprzątanie.

## Decyzje

1. **Reguły podatkowe w pamięci procesu.** `RuleStore` trzyma całą tabelę przez `Reguly:BuforSekundy` (domyślnie 60 s, 0 wyłącza). Reguły zmienia wyłącznie `seed-rules` przy wdrożeniu, więc nowa wartość jest widoczna najpóźniej po tym czasie.
2. **Jedno połączenie na zapytanie.** `PolaczenieZapytaniaBehavior` otwiera połączenie raz na zapytanie w kontekście firmy. Działa po ustaleniu firmy, a `SwitchAsync` zmienia zmienne RLS także na otwartym połączeniu, więc izolacja się nie zmienia. Zapytania czekające na usługę zewnętrzną mają atrybut `BezWspolnegoPolaczenia`, żeby nie zajmować puli.
3. **Odczyt bez śledzenia zmian.** `IVatRepository.UjeteAsync` służy do odczytu; zatwierdzenie rozliczenia używa osobnej metody `UjeteDoZmianyAsync`.
4. **Indeksy tylko tam, gdzie pomiar je uzasadnił** (migracja `IndeksyIRetencjaOutboxa`): oczekujące zapisy VAT, ostatnie autoksięgowania, kolejka zdarzeń w kolejności pobierania i przetworzone zdarzenia do sprzątania.
5. **Retencja kolejki.** Job `outbox-retencja` usuwa zdarzenia przetworzone ponad `Outbox:RetencjaDni` temu (domyślnie 30, 0 wyłącza) razem ze znacznikami konsumentów. Czekające i wstrzymane zostają. Rola aplikacji dostała do tego prawo DELETE na `outbox_messages` i `inbox_consumed`, dlatego `inbox_consumed` nie jest już na liście tabel niezmiennych. Obie są techniczne; dowodami są audyt i księgi.
6. **Metryki kolejki** w mierniku `MojeKpir`: czas obsługi wg typu i wyniku, liczba czekających i wiek najstarszego. Etykiety to stałe nazwy, bez firm i treści.
7. **Tylko pamięć procesu, bez Redis.** Instalacja to jeden proces API, a po zmianach nic w pomiarze nie wymaga wspólnego bufora. Wrócimy do tego przy wielu instancjach.
8. **Dane wolumenowe w SQL zamiast Bogus.** `tests/load/dane/wolumen.sql` powiela firmę demo w kilkanaście sekund i zawsze daje te same dane; generowanie przez komendy trwałoby godziny.

## Konsekwencje

- **Pozytywne:** wyniki w OPERATIONS §5; 222 z 223 sprawdzonych adresów GET mieści się w 400 ms (p50), mediana 3 ms.
- **Negatywne:** po `seed-rules` na działającej instancji stara reguła może obowiązywać do minuty; zdarzenia usuniętego po 30 dniach nie da się ponowić.
- Pozostałe koszty są w BACKLOG O-14b-2…6.
