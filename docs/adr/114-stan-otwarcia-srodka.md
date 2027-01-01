# ADR-114: Stan otwarcia środka trwałego i import kart (etap 10a-4)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 10a-4
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Firma przechodząca na MojeKPiR ma środki już częściowo zamortyzowane. Reguły zaczynają się 2026-01-01, więc karty z wcześniejszą datą nie dało się przyjąć. Karta nie miała też miejsca na dotychczasowe odpisy, a program żądałby naliczenia wszystkich zaległych miesięcy.

## Decyzje

1. **Stan otwarcia na karcie:** ostatni miesiąc dotychczasowych odpisów, ich suma, część z roku tego miesiąca i część zaliczona do kosztów (domyślnie całość). To dane wpisane przez człowieka, nie zapisy księgi.
2. **Plan rusza od następnego miesiąca** i kończy się na wartości początkowej. Gdy suma zgadza się z planem, dalsze odpisy są co do grosza takie jak w planie pełnym (test własności dla metody liniowej i degresywnej).
3. **Reguły z pierwszego miesiąca w programie.** Limit jednorazowej amortyzacji de minimis nie jest wtedy sprawdzany, bo odpis zrobiono wcześniej.
4. **Sumy go obejmują:** umorzenie w ewidencji, odpisy roku w raporcie i JPK_ST oraz niezamortyzowana wartość przy zbyciu. Do KPiR nic z niego nie trafia.
5. **Import i eksport kart** to nowa encja wymiany danych (ADR-061), zapisywana przez te same handlery co API. Podgląd sprawdza wiersz tymi samymi regułami na karcie próbnej.

## Konsekwencje

- Cztery kolumny w `srodki_trwale`, istniejące karty bez zmian.
- Ulepszenia sprzed przejścia wchodzą do wartości początkowej; ich historia zostaje w poprzednim programie.
- Gdy numer powtarza się w pliku, wchodzi pierwszy wiersz (ADR-061).
