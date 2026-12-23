# ADR-057: Kalendarz terminów i powiadomienia (rdzeń bez przepisów)

- **Status:** Zaproponowany (do akceptacji właściciela); pkt 4 i 5 uzupełnia ADR-083
- **Data:** 2026-12-12
- **Etap:** 12b (część niewymagająca zweryfikowanych źródeł prawnych)
- **Decydujący:** właściciel projektu

## Kontekst

PLAN etap 12b łączy dwie rzeczy: (a) kalendarz terminów podatkowych generowanych z reguł (wymaga weryfikacji przepisów, V-15 — niedostępnej w tym środowisku) oraz (b) powiadomienia z kanałami. Reguły podatkowe są danymi z datą obowiązywania i źródłem (ADR-021) i nie wolno ich zgadywać. Jednocześnie wymagania właściciela (CLAUDE.md) żądają rozszerzalności bez edycji istniejących plików (OCP) i pluginów. Część bez przepisów — terminy definiowane przez użytkownika, przypomnienia, skrzynka powiadomień, kanały — można dostarczyć w pełni teraz i tak, aby katalog terminów podatkowych dołożyć później jako dane lub plugin.

## Decyzja

1. **Moduł `Kalendarz`** (Domain/Application/Infrastructure/Api). Nie ma w nim żadnych terminów z przepisów. Termin podatkowy to wyłącznie element rejestru `IDeadlineSource`.
2. **Terminy własne** (`TerminWlasny`, tabela `kalendarz_terminy`, RLS): tytuł, opis, data (`DateOnly`), powtarzanie, przesunięcie na dzień roboczy, przypomnienia „N dni wcześniej” (≤ 5, 0–365), adresat (opcjonalny aktywny członek firmy; domyślnie wszyscy aktywni członkowie), stan (aktywny/wykonany). Termin jednorazowy można oznaczyć jako wykonany; cykliczny kończy się datą końca/liczbą wystąpień lub wyłączeniem.
3. **Powtarzanie** — własna, mała implementacja podzbioru RRULE (`Powtarzanie`: Dziennie/Tygodniowo/Miesięcznie/Rocznie, interwał 1–366, koniec: data lub liczba ≤ 5000). N-te wystąpienie liczone od początku serii (bez dryfu: 31.01 → 28.02 → 31.03). Czyste funkcje na `DateOnly`, bez zegara; „dziś” pochodzi z `IBusinessCalendar` (Europe/Warsaw), czas z `TimeProvider`.
4. **Przesunięcie na dzień roboczy** (`DzienRoboczy`): Brak/Następny/Poprzedni; dniem wolnym jest sobota, niedziela oraz dzień zgłoszony przez `IDniWolneZrodlo` (rejestr, skan assembly). Wbudowane źródło dni wolnych jest **puste** — święta (ustawowe, ruchome) i zasady przesunięcia terminów podatkowych wymagają weryfikacji (BACKLOG V-12b-1); do tego czasu święta dokłada się danymi/pluginem. Przesunięcie ograniczone do 31 dni (ochrona przed pętlą).
5. **Rejestr źródeł terminów** `IDeadlineSource` (kod, nazwa, `Status` Zweryfikowane/Niezweryfikowane, `WlaczoneDomyslnie`, uwagi, `Terminy(od, do, czyWolny)`), skan assembly rdzenia i pluginów. Dostarczone: `podatkowe` — **puste** (oznaczone jako niezweryfikowane), oraz `przyklad-niezweryfikowany` — ilustracja cyklicznego terminu, wyłączona domyślnie, w tytule i w UI wyraźnie „PRZYKŁAD, niezweryfikowane”. Włączenie źródła jest per firma (`kalendarz_zrodla_ustawienia`, unikalne `(tenant, kod)`), nieznany kod → 404. Widok kalendarza zwraca `status` wpisu (`Wlasny`/`Zweryfikowane`/`Niezweryfikowane`), by UI i agent nie przedstawiali niezweryfikowanych dat jako przepisów.
6. **Skrzynka powiadomień** (`Powiadomienie`, tabela `powiadomienia`, RLS po tenancie): odbiorca (użytkownik w firmie), typ, tytuł, treść, poziom (Info/Ostrzeżenie/Pilne), link, klucz deduplikacji (unikalny `(tenant, user, klucz)` → idempotentna materializacja), znaczniki przeczytania i wysłania e-mail. **Zakres użytkownika egzekwuje repozytorium** (każde zapytanie filtruje po `ICurrentUser.UserId`, cudze powiadomienie = 404), a RLS izoluje firmy. Link to wyłącznie ścieżka względna SPA (`/…`, bez `//`, schematu i `\`), co blokuje open redirect/XSS przez link. Klucz API bez użytkownika dostaje 403 na skrzynce.
7. **Kanały** `INotificationChannel` (kod, nazwa, `Obowiazkowy`, `DeliverAsync`), rejestr przez skan assembly. `in-app` jest obowiązkowy (zapis skrzynki jest źródłem prawdy, kanał niczego nie wysyła dodatkowo). `email` publikuje `ZazadanoWyslaniaEmaila` (outbox → istniejący `IEmailSender`) z szablonami `powiadomienie` i `powiadomienia-zestawienie` w rejestrze szablonów; treść użytkownika jest oczyszczona ze znaków sterujących. Kanał webhook/SMS = nowa klasa (plugin); webhooki zdarzeń integracyjnych to osobny moduł (ADR-055), nie kanał skrzynki.
8. **Preferencje** per użytkownik i firma (`powiadomienia_preferencje`): kanały dodatkowe (domyślnie tylko skrzynka), tryb e-mail `Natychmiast`/`Zestawienie` (digest), wyciszone typy. Brak wiersza = domyślne. Skrzynka nie może być wyłączona.
9. **Joby Quartz** (`IRecurringJob`, klaster, kontekst tenanta, transakcja per firma, błąd jednej firmy nie zatrzymuje innych): `kalendarz-przypomnienia` (domyślnie co 15 min; dla terminów w oknie 365 dni wybiera **najbliższy aktualny próg** — najmniejszy próg ≥ liczby dni do terminu — więc opóźnienie nie zalewa starymi progami; klucz `kal:{termin|źródło:klucz}:{data}:{próg}`) oraz `powiadomienia-zestawienie` (codziennie: jedno zbiorcze e-mail dla użytkowników w trybie zestawienia, retencja: najstarsze przeczytane ponad `Kalendarz:MaksPowiadomienNaUzytkownika`). Przypomnienia dla źródeł używają progów `Kalendarz:PrzypomnieniaZrodelDni` (domyślnie 7 i 1).
10. **API:** `/api/v1/kalendarz` (widok `dataOd`/`dataDo` ≤ 400 dni, `zrodla`, `terminy`), `/api/v1/powiadomienia` (lista, licznik, `kanaly`, `preferencje`, oznaczanie, usuwanie). Parametry zakresu nazywają się `dataOd`/`dataDo`, bo `do` jest słowem zastrzeżonym w generowanym kliencie TypeScript. Uprawnienia: `kalendarz.odczyt`, `kalendarz.zarzadzanie`, `powiadomienia.odczyt` (dotyczy wyłącznie własnej skrzynki i preferencji, dlatego jedno uprawnienie, także dla Viewer/Auditor).
11. **Backup:** `KalendarzBackup` odtwarza terminy (adresat zerowany — konto nie przechodzi do innej firmy) i ustawienia źródeł; skrzynki i preferencje są wyłączone z powodem (identyfikatory kont, dane krótkotrwałe).
12. **SPA:** lista kalendarza z oznaczeniem „niezweryfikowane”, ekran terminów własnych, źródła z przełącznikami, dzwonek z licznikiem w nagłówku (widoczny tylko, gdy menu zawiera `powiadomienia`), skrzynka i preferencje; pola modelu i klucze i18n bez zmian w istniejących plikach poza `shell.ts`/`app.routes.ts`.

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Wbudować terminy podatkowe „na oko” | Niezgodne z zasadą „nie zgaduj przepisów” (ADR-021); błędny termin = realna szkoda. |
| Biblioteka RRULE (iCal) | Ciężka zależność i zakres większy niż potrzebny; własny podzbiór z testami jest wystarczający i deterministyczny na `DateOnly`. |
| Osobna tabela wysyłek zamiast klucza deduplikacji | Dodatkowy stan; unikalny indeks `(tenant, user, klucz)` daje idempotencję i jest prostszy. |
| RLS po użytkowniku (`app.current_user`) | Joby tworzą powiadomienia dla wielu użytkowników w jednym kontekście tenanta; zakres użytkownika w repozytorium + RLS po tenancie jest wystarczający i przetestowany. |
| Webhook jako kanał skrzynki | Webhooki zdarzeń (ADR-055) mają własną ochronę SSRF, podpis i dziennik dostaw; powielanie byłoby drugą ścieżką do utrzymania. |

## Konsekwencje

- **Pozytywne:** dołożenie katalogu terminów podatkowych, dni wolnych, nowego kanału lub źródła z pluginu = nowa klasa (skan assembly), bez edycji rdzenia; powiadomienia są dostępne dla innych modułów przez `INotificationService`.
- **Negatywne / koszty:** (1) bez zweryfikowanych danych kalendarz podatkowy jest pusty — to celowe (V-12b-1); (2) adresaci przypomnień to wszyscy aktywni członkowie bez filtra uprawnień (treść = tytuł terminu własnego) — filtr po `kalendarz.odczyt` w BACKLOG O-12b-1; (3) „dzisiaj” i cron jobów są w czasie serwera/UTC dla Quartz, a data biznesowa w Europe/Warsaw — przypomnienie może wyjść ± kilka godzin względem polskiej północy; (4) zmiana terminu po wysłaniu przypomnienia tworzy nowe powiadomienia (inny klucz dla innej daty), stare zostają w skrzynce.
- **Egzekwowanie:** `KalendarzDomainTests` (powtarzanie, przesunięcie, walidacja, link), `KalendarzTests` (authz: brak tokena/zła rola/obcy tenant; walidacja; cykl życia; źródła; przypomnienia idempotentne i adresowane; e-mail natychmiast/zestawienie/wyciszenie), scenariusze izolacji `KalendarzTerminIsolation` i `PowiadomieniaIsolation`, testy kompletności backupu, MCP, uprawnień i migawki OpenAPI.

## Źródła i data weryfikacji

Brak źródeł prawnych — ta część nie zawiera przepisów. Reguła przesunięcia terminu na dzień roboczy i lista dni wolnych (Ordynacja podatkowa art. 12 i ustawa o dniach wolnych) **nie zostały zweryfikowane** (V-15 → BACKLOG V-12b-1); sobota/niedziela jako dni nieroboczne w `DzienRoboczy` to definicja techniczna dnia roboczego dla terminów użytkownika, nie interpretacja przepisów.
