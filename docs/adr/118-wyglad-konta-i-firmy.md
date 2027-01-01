# ADR-118: Wygląd zapisany na koncie i paleta firmy (etap 25d)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 25d
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Tryb jasny/ciemny i paletę (ADR-093) zapamiętywała tylko przeglądarka. Na drugim komputerze trzeba było wybierać od nowa, a firma nie mogła ustawić swojej palety.

## Decyzje

1. **Wybór użytkownika należy do konta** (`wyglad_uzytkownika`), nie do firmy. Tabela nie ma `tenant_id` ani RLS po firmie, tak jak język konta (ADR-064); każde zapytanie filtruje po użytkowniku sesji.
2. **Paleta firmy** (`wyglad_firmy`, RLS, w kopii zapasowej) jest domyślna dla osób bez własnego wyboru. Zmienia ją osoba z istniejącym uprawnieniem `uklady.firma`; nowego uprawnienia nie ma.
3. **Kolejność:** wybór z konta, paleta firmy, ostatni wygląd z przeglądarki, paleta „Las”. Zmiana samego trybu nie utrwala palety, więc użytkownik dalej widzi paletę firmy.
4. **Przeglądarka nadal pamięta ostatni wygląd**, żeby ekran logowania i start aplikacji nie migały domyślnymi kolorami.
5. **Serwer sprawdza tylko postać kodu palety.** Palety są w arkuszach SPA, więc nowa paleta nie wymaga zmian w backendzie. Nieznanej palety SPA nie stosuje.

## Konsekwencje

- Gdy zapis na koncie się nie uda, wybór zostaje w tej przeglądarce do następnego wczytania.
- Tryb jasny/ciemny nie ma domyślnej wartości firmy: to sprawa wzroku i otoczenia konkretnej osoby.
