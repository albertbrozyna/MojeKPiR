# ADR-113: Korekta VAT od zakupu samochodu po zmianie używania (etap 10b-2)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 10b-2
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Art. 90b ustawy o VAT (t.j. Dz.U. 2026 poz. 1263, sprawdzony 2027-01-01) każe skorygować podatek odliczony przy zakupie samochodu, gdy w ciągu 60 miesięcy zmienia się sposób jego używania (12 miesięcy, gdy wartość nie przekracza 15 000 zł). Przejście na używanie mieszane zmniejsza odliczenie, przejście na wyłączne i sprzedaż je zwiększają. Program dotąd o tym nie przypominał.

## Decyzje

1. **Kwota z osi używania.** VAT z faktury × zmiana procentu odliczenia × pozostałe miesiące / okres korekty. Pierwszym miesiącem okresu jest miesiąc zakupu, a miesiąc zmiany należy już do nowego sposobu używania. Okres i próg to reguła `pojazdy.korekta_vat`.
2. **VAT-26 po terminie** przesuwa zmianę na miesiąc złożenia (art. 90b ust. 3).
3. **Sprzedaż** bierzemy ze środka trwałego przypisanego do pojazdu. Samo wycofanie pojazdu nie oznacza sprzedaży, więc daje tylko uwagę.
4. **Ujmuje człowiek.** `POST /api/v1/pojazdy/{id}/korekty-vat` wymaga `vat.edycja` i jest niedostępny dla klucza API. Zapisuje różnicę między kwotą należną a już ujętą, więc powtórzenie nic nie dodaje, a poprawka karty daje kolejny wpis wyrównujący.
5. **Zwykły zapis ewidencji zakupu VAT** z miesiąca zmiany, z oznaczeniami `DI` i `WEW`. W JPK_V7 trafia do `K_44` i `P_44` (broszura MF do JPK_VAT (3)), a pozostałe korekty mają gotowe pola `K_45` i `P_45`.

## Konsekwencje

- Karta pojazdu ma dzień zakupu i cały VAT z faktury. Bez nich program pokazuje uwagę zamiast kwoty.
- Korektę do ujęcia pokazuje też „Zdrowie księgi”.
- Tabela `pojazdy_korekty_vat` (RLS, kopia zapasowa). Pojazdu z ujętą korektą nie można usunąć.
- Skutku korekty w PIT program nie księguje (BACKLOG O-10b2-1).
