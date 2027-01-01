# ADR-112: Automatyczne naliczanie odpisów amortyzacyjnych (etap 10a-3)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 10a-3
- **Decydujący:** sesja (do akceptacji właściciela)

## Kontekst

Odpisy trzeba było naliczać ręcznie co miesiąc. Pominięty miesiąc zawyża dochód i blokuje następne odpisy.

## Decyzje

1. **Domyślnie wyłączony.** Włącza go w firmie osoba z uprawnieniem `srodki-trwale.amortyzacja`, a nie klucz API. Gdy ta osoba straci uprawnienie albo odejdzie z firmy, automat staje i powiadamia pozostałych.
2. **Ta sama operacja co ręcznie.** Zadanie wywołuje handler `NaliczOdpisyAmortyzacyjne`, więc obowiązują te same reguły, kolumny i blokady okresów. Zapis trafia do bufora; księguje go człowiek.
3. **Codziennie, za poprzedni miesiąc.** Środek dodany z opóźnieniem dostanie odpis następnego dnia. Odpis za miesiąc powstaje raz. Gdy nie ma nic nowego, zadanie nic nie robi i nie powiadamia.
4. **Zaległości zostają dla człowieka.** Brak wcześniejszego odpisu, zamknięty okres albo brak karty pojazdu kończy się powiadomieniem, jednym na powód w miesiącu.
5. **Ślad:** wpis audytu `amortyzacja.automat` z aktorem System.

## Konsekwencje

- Tabela `amortyzacja_automat` (RLS, jeden wiersz na firmę). Jest w kopii zapasowej, ale bez osoby włączającej, więc po odtworzeniu do nowej firmy automat trzeba włączyć ponownie.
