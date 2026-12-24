# Rejestr weryfikacji w źródłach pierwotnych

Zasada: SPEC §14 i PLAN §3.6. Każda wartość przepisu trafia do systemu wyłącznie po weryfikacji w źródle pierwotnym. Lista zadań V-xx: PLAN §5. Wynik weryfikacji wpisuje sesja realizująca dany etap.

Statusy: `Do weryfikacji`, `Zweryfikowane`, `Niejednoznaczne` (→ `docs/BACKLOG.md`).

| ID | Temat | URL źródła | Akt / wersja | Data dostępu | Wynik | Etap | Uwagi |
|---|---|---|---|---|---|---|---|
| V-01 | Wzór KPiR od 2026 r. | https://api.sejm.gov.pl/eli/acts/DU/2025/1299/text.pdf (+ DU/2019/2544, DU/2024/1744 dla roku 2025) | Rozp. MFiG z 6.09.2025, Dz.U. 2025 poz. 1299 (od 2026-01-01) | 2026-12-15 | **Zweryfikowane** | 05a, 07a | Wymagania i 19 kolumn: `docs/ANALIZA-KPIR-2026.md` §2–3; pliki w `docs/zrodla/kpir/` |
| V-02 | JPK_PKPIR | https://www.gov.pl/attachment/70b78fa0-9183-400d-a967-eeacdcb87e57 ; broszura https://www.gov.pl/attachment/f1ce0a4a-7295-4b74-bed1-888e43a556ee ; art. 24a ust. 1e PIT (Dz.U. 2026 poz. 592), art. 66 Polskiego Ładu (Dz.U. 2023 poz. 1059) | JPK_PKPIR (3), wzór 2024/10/30/10302 | 2026-12-15 | **Zweryfikowane** (niejednoznaczne: BACKLOG P-04, P-05; wdrożone w 07c: ADR-067, `schemas/jpk/PKPIR/3`) | 07c | Plik **roczny** do 30.04 + na żądanie; start: za 2026 (JPK_V7M), za 2027 (pozostali). `docs/zrodla/jpk/PKPIR-3/` |
| V-03 | JPK_V7M (3) i JPK_V7K (3): schemy, GTU, procedury, typy dokumentów, oznaczenia KSeF, pola deklaracji | XSD i broszura MF (`docs/zrodla/jpk/V7M-3`, `V7K-3`; URL i sha256 w INDEKS) | od 2026-02-01 | 2026-12-23 | Zweryfikowane; pominięte świadomie: FP, MR_T, MR_UZ (O-08b-1, O-08b-2) | 08b | ADR-079 |
| V-04 | JPK_ST | — | — | — | Do weryfikacji | 10c | — |
| V-05 | FA(3) | — | — | — | Do weryfikacji | 06a | — |
| V-06 | API KSeF 2.0 | — | — | — | Do weryfikacji | 06b, 06c | — |
| V-07 | VAT: stawki, zwolnienia, limit zwolnienia podmiotowego (MPP, OO, kasowy VAT — otwarte) | https://api.sejm.gov.pl/eli/acts/DU/2026/1263/text.pdf (+ poz. 1270, 1446, 1509, 1556; `docs/zrodla/vat/`) | Ustawa z 11.03.2004 o podatku od towarów i usług, t.j. Dz.U. 2026 poz. 1263 | 2026-12-18 | **Zweryfikowane w zakresie ADR-073**: `vat.stawki` od 2024-01-01 (art. 41, 146ef), `vat.podstawy_zwolnien`, `vat.limit_zwolnienia_podmiotowego` 240 000 zł od 2026; reszta otwarta (BACKLOG „Luki etapu 05a-2”) | 03a, 05a, 05b, 08a | Monitorować obwieszczenie MF z art. 146ef ust. 2 (P-15) |
| V-08 | PIT: skala, liniowy, odliczenia, zaliczki | Ustawa o PIT, t.j. Dz.U. 2026 poz. 592: art. 9 ust. 3, 26, 27 ust. 1, 30c, 44, 45; M.P. 2025 poz. 1274 i M.P. 2026 poz. 1163 (limit zdrowotnej); nowelizacje do Dz.U. 2026 poz. 1733 sprawdzone — nie zmieniają skali, stawki liniowej ani zaliczek | 2026-12-23 | 2026-12-23 | Zweryfikowane | 09b | reguły `pit.*`, ADR-082 |
| V-09 | ZUS i składka zdrowotna | https://api.sejm.gov.pl/eli/acts/DU/2026/1474/text.pdf ; https://api.sejm.gov.pl/eli/acts/DU/2025/1461/text.pdf | ustawa o s.u.s. art. 17a–17b, 18, 18a, 18c, 19, 20, 22, 47; ustawa zdrowotna art. 79, 79a, 81, 82; kwoty roczne wg obwieszczeń (`docs/zrodla/zus/`) | 2026-12-23 | **Zweryfikowane** (ADR-081) → `zus.*`; otwarte: stopy FP/FS na 2027 (ustawa budżetowa) i podstawa ryczałtu 2027 (O-09a-1, O-09a-2) | 09a | — |
| V-10 | Pojazdy: limity, VAT 50%/100%, ewidencja przebiegu | https://api.sejm.gov.pl/eli/acts/DU/2026/592/text.pdf ; https://api.sejm.gov.pl/eli/acts/DU/2026/1263/text.pdf (+ DU/2021/2269, DU/2025/163, DU/2026/1585) | ustawa o PIT art. 5a pkt 19a, 23 ust. 1 pkt 4, 46–47a, ust. 5b–5g; ustawa o VAT art. 2 pkt 34, 86a | 2026-12-23 | **Zweryfikowane** (ADR-091) → `pojazdy.*`; do potwierdzenia: O-10b-1, O-10b-2, O-10b-4 | 10b | — |
| V-11 | KŚT, stawki amortyzacyjne, amortyzacja jednorazowa | — | — | — | Do weryfikacji | 10a | — |
| V-12 | Kursy walut (VAT, PIT), API NBP | https://api.sejm.gov.pl/eli/acts/DU/2026/1263/text.pdf ; https://api.sejm.gov.pl/eli/acts/DU/2026/592/text.pdf | ustawa o VAT art. 31a; ustawa o PIT art. 11a | 2026-12-23 | **Zweryfikowane** (ADR-075, ADR-076) → `vat.kurs_faktury` | 05b | — |
| V-13 | Biała Lista VAT, VIES | — | — | — | Do weryfikacji | 04b, 11c | — |
| V-14 | Ryczałt, JPK_EWP | https://api.sejm.gov.pl/eli/acts/DU/2025/1294/text.pdf | Rozp. Dz.U. 2025 poz. 1294 (od 2026-01-01) | 2026-12-15 | Częściowo — stawki, odliczenia i limit z ustawy (t.j. Dz.U. 2025 poz. 843 ze zm.) sprawdzone 2026-12-23 do symulatora (ADR-084); rozporządzenie o ewidencji nieprzeanalizowane; JPK_EWP(4) XSD nie pobrany | 09c, 16a, 16b | — |
| V-15 | Dni ustawowo wolne, przesunięcie terminu, terminy VAT/JPK_V7, ZUS, PIT | Dz.U. 2025 poz. 296 art. 1; Ordynacja art. 12 § 5; VAT art. 99, 103, 109 ust. 3b–3c | święta od 2025-02-01 | 2026-12-23 | Zweryfikowane; VAT-UE — ADR-087; otwarte: JPK_PKPIR (O-07c-6) | 12b | ADR-083 |
| V-16 | Retencja dokumentacji, RODO | — | — | — | Do weryfikacji | 13b | — |
| V-17 | Moment ujęcia przychodu i kosztu | https://api.sejm.gov.pl/eli/acts/DU/2026/592/text.pdf (+ DU/2025/1858, DU/2026/1371, DU/2024/1593) | ustawa o PIT t.j. Dz.U. 2026 poz. 592: art. 14, 14c, 22 ust. 4–6b, 22p | 2026-12-15 | Częściowo — tezy w `docs/zrodla/pit/2026-12-15_przeglad-pit-e-kpir.md`; limit metody kasowej 2 000 000 zł (od 2026) i 1 000 000 zł (2025, Dz.U. 2024 poz. 1593 — zweryfikowano 2026-12-17) zweryfikowany | 07b | Pełne przykłady do testów przy 07b |
| V-18 | Spis z natury | https://api.sejm.gov.pl/eli/acts/DU/2025/1299/text.pdf | Dz.U. 2025 poz. 1299 §20–22, obj. 21–24 | 2026-12-15 | **Zweryfikowane** | 07b | `docs/ANALIZA-KPIR-2026.md` §2 |
| V-19 | Formaty bankowe (Elixir-O, MT940, CSV, MPP, mikrorachunek) | — | — | — | Do weryfikacji | 11b, 11c | — |
| V-20 | Odsetki, rekompensaty, limit płatności gotówkowych | api.sejm.gov.pl (adresy przy każdym rekordzie w `Reguly/Dane/windykacja/`) | t.j. Dz.U. 2023 poz. 1790 (transakcje handlowe), Dz.U. 2026 poz. 795 (KC), poz. 1484 (Prawo przedsiębiorców), poz. 592 (PIT); obwieszczenia w M.P. | 2026-12-23 | **Zweryfikowane** (ADR-089) | 11a | Nowe stopy: co pół roku (handlowe) i po zmianie stopy NBP (ustawowe) |
| V-21 | Licencje bibliotek | NuGet (`api.nuget.org` nuspec), repozytoria GitHub (pliki LICENSE), https://massient.com/license, https://github.com/QuestPDF/QuestPDF/blob/main/LICENSE.md | stan na dzień dostępu, wersje w ADR-006 | 2026-11-26 | Zweryfikowane (z wyjątkami w BACKLOG L-01…L-05) | 00a | Wyniki: `docs/adr/006-polityka-licencji.md`. Odrzucone: MediatR ≥ 13, AutoMapper ≥ 15, MassTransit ≥ 9, FluentAssertions ≥ 8, PDFsharp ≥ 6.5 (AGPL), gitleaks-action ≥ 2 (EULA). QuestPDF — decyzja właściciela (Q-02). Sesja: etap 00a. |
| V-22 | OWASP ASVS, Password Storage Cheat Sheet, API Top 10 | — | — | — | Do weryfikacji | 02a, 14a | — |
| V-23 | HIBP Pwned Passwords | — | — | — | Do weryfikacji | 02a | — |
| V-24 | VAT-UE | https://api.sejm.gov.pl/eli/acts/DU/2026/1263/text.pdf ; https://podatki.gov.pl/media/3a1pbjzq/pobrane-3.htm | ustawa o VAT art. 100–102; wykaz struktur MF: VAT-UE(5)_v2-0E, VAT-UEK(5)_v2-1E | 2026-12-23 | **Zweryfikowane** (termin, zakres, wersje struktur) → `vat.informacja_ue`; treść XSD z lustra CRD, do porównania z oryginałem (O-08c-1) | 08c | ADR-087 |
| V-25 | Elementy faktury, terminy, zaokrąglenia (korekty, zaliczkowe — otwarte) | https://api.sejm.gov.pl/eli/acts/DU/2026/1263/text.pdf | ustawa o VAT art. 106e, 106i (t.j. Dz.U. 2026 poz. 1263) | 2026-12-18 | **Zweryfikowane w zakresie ADR-073** (106e ust. 1 pkt 1–15, 18a, 19, ust. 4–11; 106i ust. 1, 7) → `vat.zasady_faktury`; 106j, 106f zweryfikowane 2026-12-23 (ADR-075) → `vat.przyczyny_korekt`; duplikaty, uproszczona — otwarte | 05a, 05b, 05c | — |
| V-26 | Harmonogram obowiązku KSeF | — | — | — | Do weryfikacji | 06a | — |
| V-27 | Numer KSeF w tytule przelewu | — | — | — | Do weryfikacji | 11c | — |
| V-28 | Wysyłka JPK do MF (bramka e-Dokumenty) | — | — | — | Do weryfikacji | przed 07c | pytanie do właściciela Q-01 |
| V-29 | Frontend: wersje Angular/Material, WCAG/EAA, licencje npm | — | — | — | Do weryfikacji | F0, F13 | — |
| V-31 | Wzory i XSD zeznań PIT-36, PIT-36L, PIT-28 (+ załączniki) | — | — | — | Do weryfikacji | 40 | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
| V-32 | Należności z tytułu podróży służbowych (diety, ryczałty, stawki zagraniczne) | — | — | — | Do weryfikacji | 42 | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
| V-33 | Kasy rejestrujące — raporty fiskalne | — | — | — | Do weryfikacji | 44 | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
| V-34 | Ulga na złe długi VAT (art. 89a–89b), VAT-ZD | — | — | — | Do weryfikacji | 47 | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
| V-35 | OSS/IOSS, VIU-DO | — | — | — | Do weryfikacji | 48 | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
| V-36 | Import usług i WNT u zwolnionego z VAT, VAT-9M, VAT-8 | — | — | — | Do weryfikacji | 49 | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
| V-37 | Płace: zaliczki PIT, składki, PIT-11/PIT-4R, PPK | — | — | — | Do weryfikacji | 50 | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
| V-38 | Specyfikacja KEDU (DRA, RCA), zgłoszenia ZUS | — | — | — | Do weryfikacji | 09a | z `docs/PLAN-FUNKCJE-JDG.md` §4 |
