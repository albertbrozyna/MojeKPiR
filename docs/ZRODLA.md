# Rejestr weryfikacji w źródłach pierwotnych

Zasada: SPEC §14 i PLAN §3.6. Każda wartość przepisu trafia do systemu wyłącznie po weryfikacji w źródle pierwotnym. Lista zadań V-xx: PLAN §5. Wynik weryfikacji wpisuje sesja realizująca dany etap.

Statusy: `Do weryfikacji`, `Zweryfikowane`, `Niejednoznaczne` (→ `docs/BACKLOG.md`).

| ID | Temat | URL źródła | Akt / wersja | Data dostępu | Wynik | Etap | Uwagi |
|---|---|---|---|---|---|---|---|
| V-01 | Wzór KPiR od 2026 r. | — | — | — | Do weryfikacji | 05a, 07a | — |
| V-02 | JPK_PKPIR | — | — | — | Do weryfikacji | 07c | — |
| V-03 | JPK_V7M/V7K | — | — | — | Do weryfikacji | 08b | — |
| V-04 | JPK_ST | — | — | — | Do weryfikacji | 10c | — |
| V-05 | FA(3) | — | — | — | Do weryfikacji | 06a | — |
| V-06 | API KSeF 2.0 | — | — | — | Do weryfikacji | 06b, 06c | — |
| V-07 | VAT: stawki, zwolnienia, MPP, OO, kasowy VAT | https://isap.sejm.gov.pl/ (niedostępne z środowiska wykonawczego — blokada sieciowa) | Ustawa z 11.03.2004 o podatku od towarów i usług | 2026-11-27 | **Niezweryfikowane** — dane `vat.stawki` i `ue.panstwa_czlonkowskie` wprowadzone ze statusem `Niezweryfikowana`; limit zwolnienia podmiotowego nie dodany | 03a, 05b, 08a | Do weryfikacji przez właściciela/sesję z dostępem do ISAP (BACKLOG V-03a-1) |
| V-08 | PIT: skala, liniowy, odliczenia, zaliczki | — | — | — | Do weryfikacji | 09b | — |
| V-09 | ZUS i składka zdrowotna | — | — | — | Do weryfikacji | 09a | — |
| V-10 | Pojazdy: limity, VAT 50%/100%, ewidencja przebiegu | — | — | — | Do weryfikacji | 10b | — |
| V-11 | KŚT, stawki amortyzacyjne, amortyzacja jednorazowa | — | — | — | Do weryfikacji | 10a | — |
| V-12 | Kursy walut (VAT, PIT), API NBP | — | — | — | Do weryfikacji | 05b | — |
| V-13 | Biała Lista VAT, VIES | — | — | — | Do weryfikacji | 04b, 11c | — |
| V-14 | Ryczałt, JPK_EWP | — | — | — | Do weryfikacji | 09c, 16a, 16b | — |
| V-15 | Terminy podatkowe | — | — | — | Do weryfikacji | 12b | — |
| V-16 | Retencja dokumentacji, RODO | — | — | — | Do weryfikacji | 13b | — |
| V-17 | Moment ujęcia przychodu i kosztu | — | — | — | Do weryfikacji | 07b | — |
| V-18 | Spis z natury | — | — | — | Do weryfikacji | 07b | — |
| V-19 | Formaty bankowe (Elixir-O, MT940, CSV, MPP, mikrorachunek) | — | — | — | Do weryfikacji | 11b, 11c | — |
| V-20 | Odsetki, rekompensaty, limit płatności gotówkowych | — | — | — | Do weryfikacji | 11a | — |
| V-21 | Licencje bibliotek | NuGet (`api.nuget.org` nuspec), repozytoria GitHub (pliki LICENSE), https://massient.com/license, https://github.com/QuestPDF/QuestPDF/blob/main/LICENSE.md | stan na dzień dostępu, wersje w ADR-006 | 2026-11-26 | Zweryfikowane (z wyjątkami w BACKLOG L-01…L-05) | 00a | Wyniki: `docs/adr/006-polityka-licencji.md`. Odrzucone: MediatR ≥ 13, AutoMapper ≥ 15, MassTransit ≥ 9, FluentAssertions ≥ 8, PDFsharp ≥ 6.5 (AGPL), gitleaks-action ≥ 2 (EULA). QuestPDF — decyzja właściciela (Q-02). Sesja: etap 00a. |
| V-22 | OWASP ASVS, Password Storage Cheat Sheet, API Top 10 | — | — | — | Do weryfikacji | 02a, 14a | — |
| V-23 | HIBP Pwned Passwords | — | — | — | Do weryfikacji | 02a | — |
| V-24 | VAT-UE | — | — | — | Do weryfikacji | 08b | — |
| V-25 | Elementy faktury, korekty, zaliczkowe | — | — | — | Do weryfikacji | 05a, 05b, 05c | — |
| V-26 | Harmonogram obowiązku KSeF | — | — | — | Do weryfikacji | 06a | — |
| V-27 | Numer KSeF w tytule przelewu | — | — | — | Do weryfikacji | 11c | — |
| V-28 | Wysyłka JPK do MF (bramka e-Dokumenty) | — | — | — | Do weryfikacji | przed 07c | pytanie do właściciela Q-01 |
| V-29 | Frontend: wersje Angular/Material, WCAG/EAA, licencje npm | — | — | — | Do weryfikacji | F0, F13 | — |
