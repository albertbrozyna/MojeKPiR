# ADR-090: Struktura faktury KSeF FA(3) (06a)

- **Status:** Zaproponowany (zastępuje część KSeF z zaplanowanego ADR-029: XML)
- **Data:** 2026-12-24
- **Etap:** 06a
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

- Schemat FA(3) 1-0E, wzór CRD 2025/06/25/13775, obowiązuje faktury wystawiane od 2026-02-01 — `schemas/ksef/FA/3/SOURCES.md` (licencja MIT, sumy kontrolne).
- Dokumentacja KSeF 2.0 (`weryfikacja-faktury.md`, `numer-ksef.md`) z repozytorium CIRFMF/ksef-docs, commit `ac7de0f`, i broszura MF o FA(3).
- Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263: art. 106e, 106ga, 106gb, 145l–145n (V-26). Odczyt 2026-12-23.

## Decyzje

1. **Zapis sekcjami, bez klas generowanych z XSD.** Każda część pliku to osobna klasa `ISekcjaFa` w rejestrze; nowa część to nowy plik. Generator klas dałby tysiące linii i osobną zależność,
   a o poprawności i tak decyduje walidacja oficjalnym schematem.
2. **Struktura to dane.** Reguła `ksef.fa` opisuje schemat, limity rozmiaru, pola stawek i podstaw zwolnień. Stawka bez mapowania blokuje plik; kwota nigdy nie znika po cichu.
3. **Plik jest powtarzalny.** Te same dane dają te same bajty (skrót pliku będzie potrzebny w 06b); datą wytworzenia jest chwila wystawienia faktury, a nie pobrania.
4. **Dwa poziomy kontroli:** dane faktury (`ISprawdzenieFa`, także dla szkicu) i gotowy plik (kodowanie, BOM, znaki, rozmiar, XSD). Plik z błędami nie jest wydawany. Kontrola nie blokuje
   wystawienia faktury — ta decyzja należy do wysyłki (06b).
5. **Korekta** pokazuje wiersze przed zmianą i po niej (`StanPrzed`), tylko zmienione; sumy są różnicą. Zmiany NIP nabywcy KSeF nie przyjmuje: trzeba korekty do zera i nowej faktury.
6. **Odczyt pliku zakupu niczego nie zapisuje.** Program proponuje dane, użytkownik wybiera kategorie i zapisuje szkic zwykłą drogą, z kontrolą duplikatów. Gdy wierszy nie da się bezpiecznie
   przełożyć (korekta, zaliczka, faktura końcowa, różne sumy), powstaje po jednej pozycji na stawkę. Numeru KSeF nie ma w pliku — wpisuje go użytkownik, a program sprawdza sumę kontrolną.
7. **XML z zewnątrz jest niezaufany:** bez DTD i encji, bez sieci, z limitem rozmiaru i głębokości. Ten sam bezpieczny odczyt i walidator obsługują JPK.
8. **Próg sprzedaży poza KSeF** (`ksef.obowiazek`) jest tylko informacją w wyniku sprawdzenia. Program nie sumuje sprzedaży i nie ocenia, czy firma już musi używać KSeF.

## Konsekwencje

Nowa wersja FA to nowy katalog schematów i nowy rekord reguły. Zmiana nazw lub znaczenia pól może wymagać nowej sekcji. Braki: BACKLOG O-06a-*.
