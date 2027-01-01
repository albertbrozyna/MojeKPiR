# ADR-093: Wygląd interfejsu — palety, tryb ciemny, powłoka i pulpit

- **Status:** Zaproponowany
- **Data:** 2026-12-24
- **Etap:** 25 (część: wygląd), na prośbę właściciela
- **Decydujący:** sesja (do akceptacji właściciela)

## Decyzje

1. **Kolory są w tokenach Material 3 i zmiennych `--mkp-*`** (`web/src/styles.scss`). Komponenty nie mają własnych kolorów. Cztery palety (Las, Granat, Śliwka, Miedź) działają w trybie jasnym, ciemnym i systemowym. Nowa paleta to plik `style/_paleta-*.scss`, wpis w `styles.scss` i w `PALETY`.
2. **Wybór wyglądu** zapisuje przeglądarka (`localStorage`, klucz `mkp.wyglad`), nie konto. Nie zawiera danych użytkownika. *(Zmienione w ADR-118: wybór jest też na koncie.)*
3. **Panel boczny** grupuje menu z serwera, otwiera grupę bieżącego ekranu i ma wyszukiwarkę. Poniżej 1024 px jest wysuwany, zatrzymuje fokus i zamyka się klawiszem Esc.
4. **Kolejność grup** wynika z pola `kolejnosc` pozycji menu: najpierw codzienna praca (dokumenty, księgowość, VAT, ZUS, PIT), dalej dane, kalendarz, raporty, ustawienia, biuro i agent.
5. **Pulpit** pokazuje najbliższe terminy i skróty do modułów, wyłącznie z menu użytkownika, więc nie omija uprawnień.
6. **Formularz bez zapisanego układu** ma dwie kolumny, na wąskim ekranie jedną. Zapisane układy (ADR-062) działają bez zmian.
7. **Ruch** (przejścia między ekranami, zwijanie grup) jest krótki i wyłącza się przy `prefers-reduced-motion`.
8. **Kontrast** każdej palety w obu trybach sprawdza axe (WCAG 2.x AA) w `web/e2e/stack-wyglad.spec.ts`.

## Zależności (V-21, licencja odczytana z pakietu 2026-12-24)

| Pakiet | Wersja | Licencja | Po co |
|---|---|---|---|
| `@fontsource-variable/figtree` | 5.3.1 | OFL-1.1 | czcionka serwowana z własnego serwera (CSP bez zmian) |
| `@mdi/js` | 7.4.47 | Apache-2.0 | ikony; do paczki trafiają tylko użyte |

## Konsekwencje

- Limit ostrzeżenia dla paczki startowej wzrósł z 750 do 800 kB.
- Luki: O-25-w-1, O-25-w-2 w BACKLOG.
