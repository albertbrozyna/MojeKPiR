# ADR-073: Faktura sprzedaży VAT (05a-2) — weryfikacja V-25/V-07, reguły i model

- **Status:** Przyjęty
- **Data:** 2026-12-18
- **Etap:** 05a-2
- **Decydujący:** sesja (domyślne rozstrzygnięcia; pytania do właściciela w BACKLOG P-15, P-16)

## Kontekst

Etap 05a-2 był zablokowany weryfikacją V-25 (elementy faktury, terminy, zaokrąglenia) i V-07 (stawki, zwolnienia, limit zwolnienia
podmiotowego). CLAUDE.md: reguły podatkowe to dane z datą obowiązywania i źródłem; nie zgadujemy przepisów.

## Źródła (pobrane 2026-12-18 przez API ELI Sejmu, `docs/zrodla/vat/`, INDEKS.md)

- Ustawa o VAT, **t.j. Dz.U. 2026 poz. 1263** (obwieszczenie z 1.09.2026, w ELI „obowiązujący”).
- Nowelizacje po t.j. wskazane przez ELI i w odnośnikach: **poz. 1270** (od 2027-01-01, wyjątki do 2028), **poz. 1446** (art. 41 ust. 6–11 —
  dowody wywozu w eksporcie), **poz. 1509** (od 2027-01-01 / 2028–2029), **poz. 1556** (art. 43 ust. 1 pkt 23a — asystencja osobista).
  Żadna z nich **nie zmienia** art. 106e, art. 106i, wartości stawek ani kwoty limitu z art. 113 ust. 1 (poz. 1270 dodaje art. 113 ust. 1a —
  zasady wliczania do limitu od 2027, dla roku 2026 przepis przejściowy art. 5).
- Monitor Polski (ELI `MP`): **brak** obwieszczenia MF o końcu okresu stawek 23%/8% z art. 146ef ust. 2 (sprawdzono 2026-12-18).

## Wyniki weryfikacji (w zakresie sprawdzonym)

| Element | Przepis | Wynik → dane |
|---|---|---|
| Elementy faktury | art. 106e ust. 1 pkt 1–15 | data wystawienia, numer z serii, nazwy i adresy stron, NIP sprzedawcy i nabywcy (pkt 5; pkt 26 — nabywca niezarejestrowany: NIP jeśli ma), data sprzedaży gdy różna od daty wystawienia, nazwa, miara i ilość, cena jednostkowa netto, opusty, wartość netto, stawka, suma netto per stawka i zwolnione, kwota podatku per stawka, należność ogółem → model `Faktura` (migawki stron jak w FA(3): kod kraju, AdresL1, AdresL2) |
| Liczenie od brutto | art. 106e ust. 7–9 | KP = WB × SP / (100 + SP) per stawka; cena i wartość brutto zamiast netto; netto = brutto − podatek → `MetodaLiczeniaFaktury.OdBrutto` |
| Kwota podatku | ust. 1 pkt 14 i ust. 10 | domyślnie od sumy wartości per stawka; dozwolona suma jednostkowych kwot podatku pozycji → `vat.zasady_faktury.metodaVatDomyslna/metodyVatDozwolone` |
| Zaokrąglenia | ust. 11 | do pełnych groszy; < 0,5 gr pomija się, ≥ 0,5 gr do 1 gr (`MidpointRounding.AwayFromZero`, symetrycznie dla kwot ujemnych korekt) → `miejscaZaokraglenia: 2` |
| MPP | ust. 1 pkt 18a | wyrazy „mechanizm podzielonej płatności” gdy należność ogółem > 15 000 zł **i** sprzedaż z zał. nr 15 na rzecz podatnika → tylko oznaczenie ręczne + ostrzeżenie przy progu (`progMppNaleznoscOgolem`); zał. 15 nie jest modelowany |
| Zwolnienia | ust. 1 pkt 19 | wskazanie przepisu ustawy/aktu wykonawczego (lit. a), dyrektywy (lit. b) lub innej podstawy (lit. c) dla zwolnień z art. 43 ust. 1, art. 113 ust. 1 i 9, art. 113a ust. 1, art. 82 ust. 3 → `vat.podstawy_zwolnien` (art. 113a — procedura SME — pominięty) |
| Faktura uproszczona | ust. 5 pkt 3, ust. 6 | do 450 zł / 100 euro można pominąć dane nabywcy i pkt 8, 9, 11–14 → **nie modelowana** w 05a-2 (O-05a2-5) |
| Terminy | art. 106i ust. 1, 7 | do 15. dnia miesiąca następującego po sprzedaży; nie wcześniej niż 60. dnia przed sprzedażą (wyjątki ust. 2–9 nie modelowane) → ostrzeżenia, nie blokada |
| Stawki | art. 41 ust. 1, 2, 2a, 3, 4; art. 146ef ust. 1 | 23% i 8% od 2024-01-01 do końca roku ogłoszonego obwieszczeniem MF (brak obwieszczenia), 5% (zał. 10), 0% (WDT, eksport, art. 83), „zw” → `vat.stawki` od 2024-01-01 `Zweryfikowana`; rekord 2011–2023 pozostaje `Niezweryfikowana` (brzmienie historyczne art. 146a/146aa nie sprawdzone). Kwalifikacji towarów/usług do stawek nie modelujemy |
| Limit zwolnienia | art. 113 ust. 1 (brzmienie od 2026-01-01, Dz.U. 2025 poz. 896) | 240 000 zł → `vat.limit_zwolnienia_podmiotowego` od 2026-01-01 (200 000 zł przed 2026 — tylko z przepisu przejściowego, nie wprowadzone) |

Wszystkie nowe rekordy mają `zweryfikowanoDnia: 2026-12-18` i obowiązują od 2026-01-01 (brzmienie sprawdzone w t.j. 2026); dla dat
sprzed 2026 reguły faktury zwracają `regula.brak_wartosci` — świadomie (BACKLOG V-05a2-1).

## Decyzje

1. **Rejestr typów dokumentów** `IDocumentTypeDefinition` (Kod, NazwaKlucz, Kierunek, Agregat, CzyKsef, CzyKsiegowany) + `RejestrTypowDokumentow`;
   w 05a-2 typ `FV`. Pełny kontrakt z PLAN (walidatory, `IPostingRule`, pola per typ, `TEST-NOTA`) — O-05a2-1.
2. **Agregat `Faktura`**: `Szkic → Wystawiona` (PLAN: „Zatwierdzona”; nazwa wg zadania właściciela). Szkic edytowalny i usuwalny,
   wystawiona niezmienna (domena + trigger `faktury_ochrona` + `CHECK` statusu/numeru/sum). Numer z `INumeracjaService` w transakcji komendy —
   najpierw kontrola kompletności, potem numer (błąd nie zużywa numeru, a rollback i tak cofa licznik).
3. **Stawka pozycji = klucz z `vat.stawki`**: klucz liczbowy to procent, klucze z `stawkiZwolnione` (dane) oznaczają sprzedaż zwolnioną
   (wymaga podstawy). Domena nie zna żadnej stawki.
4. **Wyliczenia w domenie** (`Faktura.Przelicz`) parametryzowane `ZasadyFakturyVat` z reguły na **dzień sprzedaży** (gdy brak — dzień wystawienia).
   Wartość pozycji zaokrąglana do grosza; podsumowanie per stawka (kolejność: stawki malejąco, potem zwolnione).
5. **Strony**: sprzedawca z profilu firmy (adres działalności, inaczej siedziby), nabywca z kontrahenta (migawka) lub jawnie; `KontrahentId` referencyjnie.
6. **Waluta tylko PLN**; korekty, zaliczki, waluty, OO — 05b; płatności i `StatusPlatnosci` — O-05a2-3; KSeF — 06a; auto-księgowanie do KPiR (07a-2) — O-05a2-2.
7. Faktura jest **encją rozszerzalną** (pola własne JSONB), z metadanymi UI (nagłówek, pozycja, lista) i układami `faktura.*`, akcjami `edytuj/wystaw/usun`.

## Konsekwencje

- `Reguly:WymagajWeryfikacji=true` (produkcja) dopuszcza teraz stawki od 2024 i reguły faktury od 2026; katalog (ADR-059) też korzysta ze
  zweryfikowanych stawek.
- Zmiana przepisu = nowy rekord JSON z nową datą (procedura OPERATIONS.md); art. 146ef wymaga monitorowania obwieszczenia MF (P-15).
