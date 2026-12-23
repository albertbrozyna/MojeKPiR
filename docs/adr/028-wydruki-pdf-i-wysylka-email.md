# ADR-028: Wydruki PDF, ustawienia wydruków i wysyłka faktur e-mailem (05d)

- **Status:** Zaproponowany (wybór biblioteki: decyzja właściciela 2026-11-26, Q-02/Q-03)
- **Data:** 2026-12-23
- **Etap:** 05d (magazyn plików i załączniki opisuje ADR-049)
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 106e (elementy faktury), 106f (zaliczki), 106j (korekty), 106l (duplikat). Odczyt 2026-12-23.
- Warunki licencji QuestPDF: ADR-006.

## Decyzje

1. **QuestPDF tylko za portem.** Aplikacja buduje neutralny opis wydruku (`Wydruk` z bloków: nagłówek, pola, tekst, tabela), a `IPdfRenderer` zamienia go na PDF. Pakiet zna jedynie `Infrastructure/Pdf/QuestPdf` i pilnuje tego test architektury. Zmiana biblioteki to jeden nowy adapter.
2. **Faktura składa się z sekcji i kolumn z rejestru** (`ISekcjaWydrukuFaktury`, `IKolumnaPozycjiFaktury`). Nowa sekcja, także z pluginu, to nowa klasa.
3. **Firma ustawia wygląd danymi:** język, kolor, logo, stopka, kolejność i wybór sekcji, kolumn i pól własnych, treść wiadomości. Każdy zapis to nowa niezmienna wersja; starą można przywrócić. Element wymagany przepisami można przesunąć, ale nie wyłączyć. Kolumna opcjonalna bez wartości się nie drukuje.
4. **Pola wrażliwe** nie trafiają na wydruk.
5. **PDF powstaje przy pobraniu** z danych faktury i bieżących ustawień; nie jest przechowywany. Ten sam dokument i te same ustawienia dają identyczny plik, bo daty w metadanych pochodzą z dokumentu.
6. **Wydruk nie udaje faktury.** Szkic i proforma mają widoczne oznaczenie. Duplikat dotyczy tylko wystawionej faktury i ma datę wystawienia duplikatu.
7. **Wysyłka idzie przez outbox:** jedna wysyłka na adres, najwyżej pięć adresów naraz. Nieudana jest ponawiana przez 5 minut, potem dostaje status „nieudana” z powodem w historii. Temat nie przyjmuje znaków sterujących, a wymagane jest osobne uprawnienie `faktury.wysylka`.
8. **Raporty** dostały format `pdf` przez ten sam port (zamyka O-12a-2).

## Konsekwencje

- Zmiana ustawień zmienia wygląd także starszych faktur przy ponownym pobraniu; treść faktury pozostaje zamrożona.
- Dostarczenie jest „co najmniej raz”: awaria między wysłaniem a zapisem statusu może dać drugi egzemplarz wiadomości.
- Otwarte: O-05d-1…7 w BACKLOG.
