# ADR-095: Wykaz podatników VAT i VIES — sprawdzenia z dowodem (04b)

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 04b (zamyka V-13; zastępuje dla tych usług planowany ADR-024)
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-24)

- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 96b (wykaz, dane od pięciu lat wstecz, aktualizacja raz dziennie w dni robocze, rachunki tylko podatników czynnych i zwolnionych), art. 42 ust. 1 pkt 1, art. 97 ust. 17. Zmiany w poz. 1446 i 1556 nie dotyczą art. 96b.
- Ordynacja podatkowa, t.j. Dz.U. 2026 poz. 622: art. 117ba — nabywca odpowiada za VAT dostawcy, gdy zapłaci przelewem na rachunek spoza wykazu; wyłączenia w § 3 (transakcje do limitu, zawiadomienie w 7 dni od zlecenia przelewu, podzielona płatność i inne). Zmiana w poz. 846 dodaje tylko § 3a o pełnomocnictwie.
- Ustawa o PIT, t.j. Dz.U. 2026 poz. 592: art. 22p ust. 1 pkt 2 — taka zapłata nie jest kosztem. **Uchylone od 1.01.2027** (Dz.U. 2026 poz. 1371, art. 1 pkt 2); do faktur wystawionych wcześniej stosuje się dawne przepisy (art. 3 ust. 2).
- API wykazu, specyfikacja 1.6.2: https://wykazpodatnikowvat.mf.gov.pl/api2. Adres zastąpił dawny `wl-api.mf.gov.pl` (https://podatki.gov.pl/aktualnosci/wdrozenie-zmodernizowanego-wykazu-podatnikow-vat-13102026).
- Limity dobowe wykazu (100 zapytań o dane podmiotu, 5000 o rachunek, 50 000 o status) znamy tylko z wyników wyszukiwarki dla stron MF — O-04b-1.
- VIES, REST Komisji Europejskiej: https://ec.europa.eu/assets/taxud/vow-information/swagger_publicVAT.yaml; kody błędów z https://ec.europa.eu/taxation_customs/vies/checkVatTestService.wsdl. Komisja nie podaje limitu dobowego.

## Decyzje

1. **Połączenie jest domyślnie wyłączone** (`BialaLista:Tryb`, `Vies:Tryb` = `Offline`). Po włączeniu program wysyła do Ministerstwa Finansów albo Komisji NIP i rachunek kontrahenta. Adres usługi pochodzi z konfiguracji i musi być HTTPS.
2. **Brak odpowiedzi to osobny wynik „Nieustalony”.** Awaria, strona ochrony ruchu zamiast danych, nieznany kod i wyczerpany limit nigdy nie znaczą „nie ma w wykazie” i nie zmieniają statusu rachunku.
3. **Każda próba zostawia niezmienny dowód** w firmie: co sprawdzono, na jaki dzień, wynik, identyfikator zapytania i czas podany przez usługę. Dowód nie zawiera pełnego numeru rachunku. Zmienia go tylko anonimizacja RODO, która usuwa numery kontrahenta.
4. **Odpowiedź z tego samego dnia zastępuje nowe zapytanie** (bieżący dzień: przez `CacheMinuty`, domyślnie 4 godziny). Pamięć jest wspólna dla instancji i przechowuje skrót zapytania zamiast NIP. Gdy usługa milczy, program pokazuje starszą odpowiedź oznaczoną jako nieaktualna.
5. **Limity dobowe liczy program**, wspólnie dla wszystkich firm instancji. Po odpowiedzi „za dużo zapytań” nie pyta do końca dnia.
6. **Rachunek ma cztery stany**: niesprawdzony, w wykazie, poza wykazem, kontrahent nie jest czynnym podatnikiem. Ostatni wynika z drugiego pytania, o status: API odpowiada „nie” także wtedy, gdy podmiot nie jest podatnikiem czynnym, a tylko takich dotyczą art. 117ba i art. 22p.
7. **Wynik tylko ostrzega**: na karcie kontrahenta, zakupie i płatności powyżej limitu z art. 19 Prawa przedsiębiorców. Ostrzeżenie o utracie kosztu dotyczy faktur do dnia z reguły `platnosci.wykaz_koszt_do`; o odpowiedzialności za VAT — wszystkich. Kolejne ostrzeżenie przy płatności to nowa klasa `IOstrzezeniePlatnosci`.
8. **Codziennie rano** program sprawdza rachunki jeszcze niesprawdzone i rachunki kontrahentów, którym firma jest winna pieniądze.
9. **Identyfikator zapytania VIES** dostaje tylko ten, kto poda swój numer. Służy do tego `Vies:PrzekazujNumerFirmy`, domyślnie wyłączone.
10. **Odporność to własny handler** (limit czasu, ponowienie z rozrzutem, bezpiecznik osobny dla każdej usługi), jak przy kursach NBP, bez nowej zależności. Adresy z NIP nie trafiają do dzienników ani śladów telemetrii.

## Konsekwencje

- Program nie wie, na który rachunek poszedł przelew, więc ostrzega, gdy kontrahent ma jakikolwiek rachunek poza wykazem.
- Dowodem jest odpowiedź na dzień sprawdzenia. Przepisy liczą dzień zlecenia przelewu, więc rachunek trzeba sprawdzić w dniu zapłaty.
- Ograniczenia i pytania: O-04b-1…9 w BACKLOG.
