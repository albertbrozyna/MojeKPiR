# ADR-089: Odsetki, noty, wezwania do zapłaty i limit gotówki (11a-3)

- **Status:** Zaproponowany
- **Data:** 2026-12-23
- **Etap:** 11a, część trzecia (rozszerza ADR-033; zamyka V-20)
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła (odczyt 2026-12-23)

- Ustawa o przeciwdziałaniu nadmiernym opóźnieniom w transakcjach handlowych, t.j. Dz.U. 2023 poz. 1790: art. 4 pkt 3, art. 7 ust. 1, art. 10 (rekompensata, kurs euro), art. 11b–11c; obwieszczenia ze stopami od 2023 r.
- Kodeks cywilny, t.j. Dz.U. 2026 poz. 795: art. 115, 481, 482; obwieszczenia o odsetkach ustawowych za opóźnienie od 2023-09-07.
- Prawo przedsiębiorców, t.j. Dz.U. 2026 poz. 1484: art. 19. Ustawa o PIT, t.j. Dz.U. 2026 poz. 592: art. 22p.

## Decyzje

1. **Jeden agregat `PismoWindykacyjne`** dla not i wezwań. Rodzaje są w rejestrze `RodzajPisma`; różni je tylko to, czy pismo tworzy nowy dług (`NaliczaObciazenie`). Nowy rodzaj, także z pluginu, to jedna rejestracja i tłumaczenia.
2. **Odsetki są proste, dzienne, przy roku 365 dni**, osobno dla każdej stopy i zaległości po częściowych zapłatach. Liczą się od dnia po terminie do dnia zapłaty; termin w dzień wolny przesuwa się na roboczy. Brak ogłoszonej stopy jest błędem, a nie liczeniem po starej.
3. **Rodzaj odsetek** wybiera użytkownik. Domyślnie: kontrahent z NIP — transakcje handlowe, bez NIP — ustawowe. Rekompensatę dolicza się na życzenie i tylko w transakcjach handlowych.
4. **Nota jest należnością** (źródło `Nota`). Okres i rekompensata ujęte w nocie nie wchodzą do następnej, a od noty nie liczy się odsetek.
5. **Pismo jest niezmienne** także w bazie, razem z danymi obu stron z dnia wystawienia. Bez nazwy i adresu firmy pisma nie da się wystawić. Rachunek do wpłaty na wydruku jest zawsze aktualny. Pomyłkę się anuluje; noty z zapłatą albo z nowszą notą do tej samej należności anulować nie wolno.
6. **Numer** daje seria typu `NO` albo `WZ`, którą zakłada użytkownik. Błąd wystawienia nie zużywa numeru.
7. **Limit gotówki to ostrzeżenie, nie blokada**: zapłata formą spoza rachunku, kontrahent z NIP, kwota dokumentu ponad limit z reguł. Czy kilka dokumentów to jedna transakcja, ocenia człowiek.
8. **Wysyłkę e-mail** zleca tylko człowiek (bez klucza API).

## Konsekwencje

- Nota i jej zapłata nie trafiają same do KPiR; koszt ponad limit gotówki trzeba skorygować ręcznie.
- Ograniczenia i pytania: O-11a-16…22 w BACKLOG.
