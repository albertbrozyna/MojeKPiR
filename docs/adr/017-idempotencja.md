# ADR-017: Idempotencja komend

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02b

## Decyzja

- Komendy `IIdempotentCommand` przyjmują nagłówek `Idempotency-Key` (przekazywany przez endpoint). `IdempotencyBehavior` [500] działa na zewnątrz transakcji komendy (UoW [600]).
- Rekord „w toku” (tenant, użytkownik, klucz, hash treści żądania) zapisywany **przed** handlerem w osobnej krótkiej transakcji (własny scope z kontekstem tenanta; RLS), wynik (wartość odpowiedzi jako JSON) zapisywany **po** commicie komendy.
- Ten sam klucz w toku (też równoległy wyścig na unikalnym indeksie) → **409**; ten sam klucz z inną treścią → **422**; zakończony → odtworzona zapisana odpowiedź; porażka handlera zwalnia klucz (ponowienie wykonuje komendę od nowa). Rekord „w toku” starszy niż 5 min jest przejmowany (awaria procesu).
- Klucz jest per użytkownik w obrębie tenanta. Tabela `idempotency_records` z RLS.

## Konsekwencje

- Gdy proces padnie między commitem komendy a zapisem wyniku, ponowienie po 5 min wykona komendę ponownie (okno ryzyka znane; efekty komend z natury wymagają własnych niezmienników, np. unikalnej nazwy roli).
- Retencja rekordów (job czyszczący) — BACKLOG.
