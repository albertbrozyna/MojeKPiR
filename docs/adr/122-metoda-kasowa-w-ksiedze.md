# ADR-122: Metoda kasowa PIT w księdze (etapy 11k i 11l)

Status: do akceptacji · 2027-01-01

## Kontekst

Przy metodzie kasowej przychód powstaje w dniu zapłaty, a koszt potrąca się najwcześniej w dniu zapłaty (art. 14c ust. 2–3 i art. 22 ust. 4a ustawy o PIT). Do etapu 11k znacznik roku wstrzymywał księgowanie **wszystkich** dokumentów, także tych spoza metody, a zapłata niczego nie zapisywała.

## Decyzja

1. **Zakres.** Na zapłatę czekają tylko dokumenty z NIP drugiej strony (art. 14c ust. 4 pkt 1). Dowody wewnętrzne i dokumenty bez NIP księgują się zwykle. O zasadzie decyduje rok wystawienia (art. 14c ust. 8–9), a korekta idzie za dokumentem pierwotnym.
2. **Wyłączenia z art. 14c ust. 5–6** (podmioty powiązane, raje podatkowe, sprzedaż środków trwałych) wskazuje użytkownik przy dokumencie — program nie ma danych, żeby je rozpoznać.
3. **Ujęcie kasowe** (`kpir_ujecia_kasowe`) to niezmienny zapis: dokument, płatność, dzień, część przychodu albo kosztu. Serwis `KsiegowanieKasowe` po każdej zmianie przypisania płatności porównuje ujęcia z płatnościami i dopisuje różnicę. Wielokrotne wywołanie nic nie zmienia.
4. **Kwota** = całość netto z korektami × zapłacono narastająco ÷ brutto, minus to, co już ujęto. Pełna zapłata zawsze domyka kwotę co do grosza.
5. **Dzień.** Przychód: dzień zapłaty. Część niezapłacona przez 2 lata od wystawienia (okres z reguły `kpir.metoda_kasowa`) staje się przychodem z dniem ich upływu — zapisuje to codzienne zadanie `metoda-kasowa-termin`. Wpłata po tym dniu nie dodaje przychodu, a dopisana wpłata sprzed tego dnia zmniejsza część ujętą bez zapłaty. Koszt: dzień zapłaty, nie wcześniej niż data dokumentu.
6. **Cofnięcie zapłaty** usuwa szkic zapisu, a zapis będący już w księdze odwraca kwotą przeciwną.
7. **Zaliczki.** Wpłata na poczet dostawy jest uregulowaniem należności (art. 14c ust. 3 pkt 2), więc faktura zaliczkowa daje przychód w dniu wpłaty. Faktura końcowa obejmuje tylko resztę i nie można jej wyłączyć z metody.
8. **Zmiana znacznika** nie przestawia dokumentów sama. „Przelicz dokumenty roku” robi to w obie strony i wymienia dokumenty, których zapis trzeba najpierw wystornować.

Układ zapisu (kolumny, numer faktury, data) to dane: reguła `kpir.reguly_ksiegowania_kasowego`. Ryczałt dzieli zapłaconą część na stawki proporcjonalnie do pozycji faktury.

## Skutki

Nie są obsłużone: waluty (O-11k-1), przychód na dzień likwidacji działalności (O-11k-2), korekta samego netto po zapłacie (O-11k-3).
