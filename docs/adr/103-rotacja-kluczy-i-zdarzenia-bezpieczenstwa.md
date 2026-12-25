# ADR-103: Rotacja kluczy, zdarzenia bezpieczeństwa i sprzątanie plików

- **Status:** Zaproponowany
- **Data:** 2026-12-25
- **Etap:** 14a-2

## Kontekst

Rotacja DEK zakładała nowy klucz, ale nic nie przeszyfrowywało danych. KEK nie dało się zmienić, a unieważnienie kluczy Data Protection zablokowałoby logowanie. Nieudane logowania i odmowy ginęły w zwykłych logach. Pliki po wycofanych transakcjach zostawały na dysku.

## Decyzja

1. **Przeszyfrowanie w tle.** Zadanie `klucze-przeszyfrowanie` owija DEK bieżącym KEK i uruchamia wszystkie `IReencryptable`. Stary klucz przechodzi przez stany `Wycofywany` → `Wycofany` i zostaje w bazie, bo czyta nim kopie zapasowe i indeks wyszukiwania.
2. **Każdy szyfrogram ma właściciela.** `IReencryptable.Kolumny` wymienia kolumny. Test wstawia dane do każdej z nich, rotuje klucz i czyta z powrotem; po każdym zestawie testów API kontrola szuka szyfrogramu poza listą. Wyjątek: hasła kopii zapasowych w zadaniach (żyją krótko).
3. **Rotacja KEK** zapisuje nowy klucz obok starych w tym samym pliku (blokada między instancjami, zapis atomowy). Plik otwiera się także kluczem Data Protection, który unieważniono — inaczej unieważnienie niszczyłoby dane.
4. **Unieważnienie kluczy instancji** to osobna operacja administratora. Wymienia klucz JWT i linki z e-maili.
5. **Szyfrogram nie trafia do audytu** — audyt jest niezmienny, więc nie dałoby się go przeszyfrować.
6. **Zdarzenia bezpieczeństwa** powstają w jednym miejscu potoku z kodów błędów, więc obejmują też dodatki. Zamiast id konta zapisujemy skrót z kluczem losowanym przy starcie: wystarcza do grupowania, a osobę ustala się w audycie.
7. **Osierocone pliki** są domyślnie tylko liczone. Kasowanie włącza operator; chronią je karencja, limit na firmę i ta sama blokada co przy zapisie pliku.

## Odrzucone

- Adres IP i id konta w zdarzeniach — dane osobowe w logach technicznych.
- Kasowanie starych DEK po rotacji — kopie zapasowe i indeks przestałyby działać.
- Automatyczne kasowanie plików — pomyłka operatora (baza ze starszej kopii) usunęłaby dokumenty.

## Skutki

- Nowa kolumna z szyfrogramem wymaga `IReencryptable`, inaczej test nie przejdzie.
- Po rotacji KEK trzeba od razu zrobić nową kopię pliku klucza.
- Klucze Data Protection nadal leżą w bazie jawnie (O-14a2-5).
