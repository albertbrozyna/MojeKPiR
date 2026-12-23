# ADR-080: Korekty zakupu, dowody wewnętrzne, noty i dowody opłat (05c-2)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 05c-2
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- Ustawa o PIT (Dz.U. 2026 poz. 592) art. 22 ust. 7c–7f — okres ujęcia korekty kosztu.
- Ustawa o VAT (Dz.U. 2026 poz. 1263) art. 86 ust. 19a — zmniejszenie podatku naliczonego.
- Rozporządzenie KPiR (Dz.U. 2025 poz. 1299) § 7 (noty, dowody opłat) i § 8 (dowody wewnętrzne). Odczyt 2026-12-23.

## Decyzje

1. **Korekta (`FZK`) to osobny dokument z różnicami ze znakiem**, a nie stan „po korekcie” jak przy sprzedaży — użytkownik przepisuje kwoty z dokumentu dostawcy.
   Kwoty ujemne są dozwolone tylko na korekcie (domena i CHECK w bazie).
2. **Dokument korygowany** może być z programu albo spoza niego (numer i data). Z programu przechodzą dostawca, waluta, kurs oraz procenty odliczenia i kosztu dla tej samej kategorii, więc korekta odwraca
   dokładnie to, co było ujęte. Kolejna korekta wskazuje dokument pierwotny, nie poprzednią korektę.
3. **Okres kosztu** wynika z charakteru przyczyny (słownik `vat.przyczyny_korekt`, wspólny ze sprzedażą): następcza → dzień otrzymania korekty, błąd od początku → dzień dokumentu pierwotnego.
   Gdy tamten miesiąc jest zamknięty, auto-księgowanie odrzuca zapis i czeka na decyzję użytkownika.
4. **VAT:** zmniejszenie trafia do okresu otrzymania korekty, a jeśli podatek pierwotny odliczono później — do tamtego okresu (nowa zasada `korekta_zmniejszajaca_zakup`). Nie da się go przesunąć na dogodny
   miesiąc. Zwiększenie idzie zasadami ogólnymi, z oknem odliczenia. Zasady korekt sprzedaży nie obsługują już zakupów.
5. **Dowód wewnętrzny (`DW`)** jest typem dokumentu zakupu: bez VAT, dostawca opcjonalny, numer z serii firmy nadawany przy zatwierdzeniu. Podstawa pochodzi z zamkniętej listy § 8 ust. 2 (ta sama reguła co w księdze),
   a dodatkowe wymagania (osoba, ilość i cena przy zakupie, dokument obejmujący całość opłat) z nowej reguły `zakup.dowod_wewnetrzny`. Podstawa i dane przechodzą do zapisu KPiR.
6. **Nota (`NOTA`) i dowód opłaty bankowej lub pocztowej (`WB`)** to dokumenty obce bez VAT — bez osobnej logiki.
7. **Jeden układ formularza** (`zakup.formularz`) obejmuje pola wszystkich rodzajów; serwer zwraca tylko pola wskazanego typu (`metadane-formularza?typ=`).
8. **Dokument z zatwierdzoną korektą** można anulować dopiero po anulowaniu korekt.

## Świadomie pominięte

Lista w BACKLOG O-05c2-1…6 — m.in. zwiększenie przychodu przy braku kosztów (art. 22 ust. 7d) i umowy zlecenia/o dzieło.
