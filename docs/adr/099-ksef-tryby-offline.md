# ADR-099: Tryby offline KSeF, certyfikat Offline i KOD II (06c-2)

- **Status:** Zaproponowany (uzupełnia ADR-094)
- **Data:** 2026-12-24
- **Etap:** 06c-2
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263, art. 106nda (offline24), 106nf (awaria), 106ng (awaria całkowita), 106nh i 106nha (niedostępność), 106gb, 106ni;
  zmiana Dz.U. 2026 poz. 1745 (od 31.12.2026). API ELI Sejmu, odczyt 2026-12-24.
- CIRFMF/ksef-docs, commit `ac7de0f`: `tryby-offline.md`, `offline/korekta-techniczna.md`, `kody-qr.md`, `certyfikaty-KSeF.md`, `sesja-interaktywna.md`, `open-api.json`.

Sprawdzone **wyłącznie na symulatorze w programie**. Żadne żądanie nie trafiło do środowisk KSeF.

## Decyzje

1. **Wystawienie offline jest zleceniem przesłania.** Wydaje je człowiek i ekran mówi o tym wprost. Potem program przesyła fakturę sam. Zasada z ADR-094 zostaje: klucz API i agent
   nie wystawią faktury offline, a globalna zapora wysyłki obowiązuje też tutaj — bez niej faktury offline nie da się wystawić.
2. **Zamrożone bajty.** Przy wystawieniu powstaje wysyłka z gotowym plikiem XML. Ten sam plik liczy skrót w KODZIE I i II i ten sam trafia do KSeF. Późniejsza zmiana danych firmy go nie zmienia,
   a baza blokuje zmianę pliku, trybu i kodów triggerem. Faktura już czekająca w kolejce przechodzi w offline z tym samym plikiem; wysłana — nie.
3. **Jeden mechanizm wysyłki.** Dosyłanie to zwykły `KsefProcesor` z ADR-094, więc ochrona przed podwójnym przesłaniem jest ta sama. Różnice: `offlineMode=true` i brak limitu prób
   przy braku łączności, bo awaria może trwać dłużej niż 12 prób.
4. **Terminy są w danych** (`ksef.offline`): offline24 — następny dzień roboczy po wystawieniu; niedostępność — następny dzień roboczy po jej końcu; awaria — 7 dni roboczych od jej końca.
   Nowa awaria w biegu terminu liczy go od nowa. Dni wolne bierze wspólny kalendarz. Po terminie faktura ma stan „Przeterminowana”, ale program nadal ją przesyła.
5. **Tryb wynika z komunikatów ministerstwa**, które zapisuje człowiek z podaniem podstawy (`ksef.konfiguracja`, potwierdzenie tożsamości, audyt). Podczas awarii dozwolony jest tylko
   tryb awaryjny; w pierwszym i ostatnim dniu zostaje wybór, bo program nie zna godzin. Komunikatu, na który powołują się faktury, nie da się unieważnić.
6. **Awaria całkowita** (art. 106ng) zwalnia z przesłania: niewysłane faktury dostają stan „Zwolniona” i program ich nie wysyła. W tym czasie nie wystawia też faktur offline.
7. **Certyfikat Offline** — jeden na firmę i środowisko, szyfrowany kopertowo jak poświadczenia KSeF. Program przyjmuje tylko certyfikat z samym przeznaczeniem `NonRepudiation`,
   ważny, z pasującym kluczem RSA 2048–4096 albo P-256. API zwraca opis, nigdy klucz. Klucza nie ma w kopii zapasowej ani w logach.
8. **KOD II** podpisuje adres bez `https://`: RSA-PSS (SHA-256, sól 32 bajty) albo ECDSA P-256 (SHA-256, format P1363), wynik w Base64URL. Powstaje raz, przy wystawieniu.
9. **Wydruk:** do nadania numeru dwa kody z napisami OFFLINE i CERTYFIKAT (nie do przetłumaczenia), potem jeden kod z numerem KSeF.
10. **Korekta techniczna** jest możliwa po odrzuceniu pliku. Program porównuje dane faktury i odmawia, gdy zmieniłaby się treść inna niż techniczna. Wysyła skrót pliku, który dostał nabywca.
    Przy braku uprawnień (410, 415) dosyła się ten sam plik, bez korekty.
11. **Oznaczenia JPK_V7** (tylko produkcja): awaria — `OFF`, offline24 i niedostępność — `DI`, do czasu nadania numeru KSeF.
12. **Alarmy** (powiadomienie i kalendarz): dzień przed terminem, w dniu terminu i po terminie; każdy raz.

## Konsekwencje

Odwołania certyfikatu i jego wystawcy program nie sprawdza. Komunikaty wpisuje człowiek. Braki: BACKLOG O-06c-2-*.
