# ADR-120: Informacja VAT-UE firmy zwolnionej z VAT (08g)

- **Status:** Zaproponowany
- **Data:** 2027-01-01
- **Etap:** 08g
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

Ustawa o VAT, t.j. Dz.U. 2026 poz. 1263 (odczyt 2026-12-23):

- art. 97 ust. 2 i ust. 3 pkt 2: do VAT-UE rejestruje się też podatnik inny niż czynny, który dokonuje nabyć wewnątrzwspólnotowych ponad limit (lub wybrał ich opodatkowanie) albo świadczy usługi dla podatników z UE;
- art. 100 ust. 1 pkt 2 i 4, ust. 3 i 11: informację składa każdy zarejestrowany do VAT-UE, a o miesiącu usługi decyduje jej wykonanie;
- art. 13 ust. 6: u zwolnionego na podstawie art. 113 dostawa wewnątrzwspólnotowa nie występuje.

## Kontekst

Informacja powstaje z ewidencji VAT (ADR-087), a zapisy tej ewidencji ma tylko czynny podatnik. Zwolniony miał więc pustą informację i żadnego terminu w kalendarzu, choć musiał ją złożyć.

## Decyzje

1. **Zwolniony nadal nie ma zapisów w ewidencji VAT.** Dla dni, w których firma miała ustawiony status inny niż czynny, informacja bierze faktury i zakupy wprost z dokumentów. Miesiąc ustalają te same zasady ujęcia co w ewidencji, także dla korekt.
2. **Zakres jest daną:** reguła `vat.informacja_ue_zwolnieni` wymienia nabycia i usługi. Faktury ze stawką WDT wystawionej przez zwolnionego informacja nie wykazuje.
3. **Brak ustawionego statusu VAT niczego nie dodaje.** Program nie zgaduje, czy firma jest zwolniona.
4. **Zmiana statusu nie liczy dokumentu dwa razy:** dokument z zapisem w ewidencji jest pomijany.
5. **Uwaga w informacji** przypomina o rejestracji do VAT-UE przed pierwszą taką transakcją.

## Konsekwencje

- O tym, że zakup jest nabyciem wewnątrzwspólnotowym, decyduje rodzaj wybrany na dokumencie. Limitu z art. 10 ust. 1 pkt 2 program nie liczy, a deklaracje VAT-8 i VAT-9M są poza zakresem (O-05b5-2).
