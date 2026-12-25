# ADR-104: Faktury cykliczne

- **Status:** Zaproponowany
- **Data:** 2026-12-25
- **Etap:** 24
- **Decydujący:** sesja (do akceptacji właściciela)

## Decyzja

1. **Harmonogram to dane firmy.** Zawiera kontrahenta, pozycje, walutę, język, rytm i koniec. Powstaje jako roboczy; uruchamia go człowiek. Zapis, uruchomienie i wznowienie sprawdzają, czy najbliższą fakturę da się zbudować. Nową zmienną tekstu dodaje się jako nowy plik.
2. **Domyślnie szkic.** Program przygotowuje szkic i powiadamia. Fakturę buduje ten sam kod co przy ręcznym wystawianiu, więc numeracja, kursy, daty i sumy są wspólne.
3. **Automat wymaga zgody.** Tryb „wystaw” albo „wystaw i wyślij e-mailem” włącza osoba z uprawnieniami, po ponownym potwierdzeniu tożsamości. Zgoda obejmuje skrót (SHA-256) danych, które ta osoba widziała: rytm, treść, dane kontrahenta i bieżące ceny z katalogu. Zmiana czegokolwiek poza nazwą harmonogramu albo utrata uprawnień przez tę osobę daje szkic, powiadomienie i prośbę o nową zgodę.
4. **Zgody udziela członek firmy.** Operator biura bez członkostwa w firmie klienta może prowadzić harmonogram, ale nie włączy automatu.
5. **KSeF tylko ręcznie.** Automat nigdy nie wysyła do KSeF i nie wystawia faktury offline.
6. **Jedna faktura na termin.** Pilnuje tego blokada wiersza i unikalność (firma, harmonogram, termin) w bazie. Każdy termin ma osobną transakcję, a każdy harmonogram osobny zakres, więc błąd jednego nie zatrzymuje innych. Historia wystawień jest niezmienna (trigger, GRANT tylko na odczyt i dopisanie).
7. **Zaległe terminy to zawsze szkice.** Mają dzisiejszą datę wystawienia i datę sprzedaży z pierwotnego terminu. Przy wznowieniu człowiek wybiera: przygotować szkice albo zapisać terminy jako pominięte.
8. **Błędy.** Zarchiwizowany kontrahent lub pozycja, nieważna stawka i inne błędy danych wstrzymują harmonogram, podają powód i wysyłają powiadomienie. Błąd przejściowy (brak kursu NBP) jest widoczny na karcie i ponawiany. Gdy nie da się wysłać e-maila, faktura jest wystawiona, a historia zawiera uwagę.
9. **Data sprzedaży to wybór człowieka:** dzień wystawienia albo koniec okresu. Drugi wariant odpowiada art. 19a ust. 3 ustawy o VAT (Dz.U. 2026 poz. 1263, odczyt 2026-12-25): usługa z kolejnymi terminami płatności lub rozliczeń jest wykonana z upływem okresu, którego te płatności dotyczą. Program nie ocenia, czy dana usługa pod to podlega.
10. **Klucze API i MCP** czytają, liczą podgląd, tworzą harmonogram i zmieniają roboczy. Nie uruchamiają go i nie włączają automatu.
11. **Kopia zapasowa.** Po odtworzeniu aktywne harmonogramy są wstrzymane, a zgody na automat skasowane.

## Konsekwencje

- Zadanie działa co 15 minut od godziny 6 czasu polskiego i obsługuje do 24 terminów harmonogramu w jednym przebiegu.
- Pominięty termin nie wlicza się do liczby faktur. Zmiana rytmu nie fakturuje drugi raz tego samego okresu.
- Usunąć można tylko harmonogram roboczy; pozostałe się wstrzymuje albo kończy datą lub liczbą faktur.
- Faktury wystawione automatycznie trzeba samemu wysłać do KSeF (O-24-1).
