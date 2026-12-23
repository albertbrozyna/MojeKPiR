# ADR-087: Informacja podsumowująca VAT-UE i korekta VAT-UEK (08c)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 08c
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-23)

- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 100 ust. 1, 3 i 8, art. 101, art. 102.
- Wykaz struktur e-Deklaracji na podatki.gov.pl: najnowsze są VAT-UE(5)_v2-0E (wzór CRD 10293) i VAT-UEK(5)_v2-1E (wzór CRD 10316).
- Treść obu schematów odczytano z nieoficjalnego lustra (`docs/zrodla/INDEKS.md`), bo crd.gov.pl zwracał 503. Numery wzorów, wersje i przestrzenie nazw zgadzają się z wykazem MF. Porównanie z oryginałem zostaje w O-08c-1.

## Decyzje

1. **Zakres i struktura są daną.** Reguła `vat.informacja_ue` przypisuje kody stawek ewidencji do części informacji (`wdt` → dostawy, `wnt` → nabycia, `np-ue` → usługi) i podaje termin, zaokrąglenie, nazwy pól oraz identyfikację schematów.
2. **Źródłem jest ewidencja VAT**, a nie dokumenty. Informacja obejmuje zapisy ujęte w danym miesiącu, więc zgadza się z JPK_V7 za ten miesiąc. Dostawa bez dowodów wywozu nie wchodzi, a program o niej ostrzega.
3. **Zawsze miesięcznie**, także przy kwartalnym rozliczeniu VAT. Miesiąc bez transakcji nie pojawia się na liście i nie ma terminu.
4. **Kwoty** sumuje się per kontrahent i zaokrągla raz, do pełnych złotych.
5. **Brak właściwego numeru VAT-UE blokuje zatwierdzenie.** Program podaje numery dokumentów. Prefiks XI jest dopuszczony tylko dla towarów.
6. **Wersje są niezmienne** (także na poziomie bazy). Pierwsza to VAT-UE, każda następna — VAT-UEK z parami „było” i „jest” tylko dla zmienionych pozycji.
7. **Zatwierdzenie nie blokuje ewidencji.** Późniejsza zmiana zapisów oznacza informację jako wymagającą korekty.
8. **Plik XML powstaje przy pobraniu** z zatwierdzonej wersji i danych podatnika z profilu. Wymaga uprawnienia `jpk.odczyt` i zostawia ślad w audycie.
9. **Zatwierdzenie nie jest złożeniem.** Termin w kalendarzu użytkownik odhacza sam, dopóki nie ma wysyłki (07d).

## Konsekwencje

- Przykładowe pliki VAT-UE i VAT-UEK sprawdzono jednorazowo ze schematami. Importowane typy zastąpiono: strukturę danych podatnika nowszą wersją z JPK_PKPIR, a kody krajów i urzędów uproszczonym wzorcem. Program sam nie waliduje pliku schematem (O-08c-1).
- Transakcje trójstronne, call-off stock i firmy zwolnione z VAT są poza zakresem (O-08c-2, O-08c-5).
