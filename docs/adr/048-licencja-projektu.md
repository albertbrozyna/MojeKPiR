# ADR-048: Licencja projektu (source-available, bez zysku dla dużych firm)

- **Status:** Zaakceptowany w części licencji (2026-12-12: PolyForm Small Business 1.0.0; posiadacz praw: właściciel jako osoba; zgoda współtwórców: CLA — wymaga konsultacji prawnej i narzędzia, BACKLOG Q-OSS-3) — plik `LICENSE` jest wprowadzony **tymczasowo** zgodnie z rekomendacją
- **Data:** 2026-12-12
- **Etap:** 28c
- **Decydujący:** właściciel projektu
- **To nie jest porada prawna** — przed publikacją warto skonsultować wybór z prawnikiem (zwłaszcza CLA i prawo polskie).

## Kontekst

Właściciel chce, aby inni mogli używać programu (jednoosobowe i małe firmy), ale aby **korporacje nie mogły na nim zarabiać**. CLAUDE.md wymaga gotowości do publikacji (licencja, README, CONTRIBUTING, SECURITY, brak danych właściciela). Tego celu **nie spełnia żadna licencja otwartego oprogramowania w rozumieniu OSI** (definicja OSI zabrania ograniczania pola zastosowań i dyskryminacji osób/grup/zastosowań). Trzeba więc wybrać między „otwarte, ale bez gwarancji celu” a „source-available, ale z celem”.

## Opcje

| Opcja | Co dozwolone | Czy realizuje cel | OSI open source | Uwagi |
|---|---|---|---|---|
| **PolyForm Small Business 1.0.0** | Dowolne użycie, zmiany i redystrybucja przez firmy z **< 100 osób** (pracownicy + kontraktorzy) i **< 1 000 000 USD (2019, waloryzowane CPI) przychodu** w poprzednim roku podatkowym; osoby prywatne i fair use zawsze | **Tak**: JDG i małe firmy używają za darmo, duża firma potrzebuje osobnej licencji komercyjnej od właściciela (dual licensing) | **Nie** (source-available) | Próg dotyczy „Twojej firmy” wraz z podmiotami powiązanymi kontrolą. Mała firma **może** zarabiać z użyciem programu (to cel produktu — księgowość własnej firmy). |
| PolyForm Noncommercial 1.0.0 | Wyłącznie cele niekomercyjne (osobiste, badania, organizacje non-profit) | **Nie** — wyklucza główny scenariusz: JDG prowadzący księgowość swojej działalności zarobkowej to użycie komercyjne | Nie | Nie nadaje się do tego produktu. |
| AGPL-3.0 | Dowolne użycie, także komercyjne; modyfikacje (także udostępniane przez sieć) muszą być publikowane na AGPL | **Nie wprost** — korporacja może używać i zarabiać (np. SaaS), o ile publikuje swoje zmiany; część firm po prostu unika AGPL | **Tak** | Zgodna z celem „otwartość”, ale nie z celem „bez zysku dla korporacji”. Zależności muszą być zgodne z AGPL (nasze permisywne są). |
| (do rozważenia, nie weryfikowano w tej sesji) licencje typu BSL / FSL — zakaz konkurencyjnego użycia przez N lat, potem otwarcie | patrz tekst licencji | częściowo | Nie | BACKLOG Q-OSS-3. |

## Decyzja (rekomendacja)

1. **Licencja: PolyForm Small Business License 1.0.0** (SPDX: `PolyForm-Small-Business-1.0.0`). Tekst w pliku `LICENSE` jest **dosłowną kopią** oficjalnego tekstu z repozytorium `polyformproject/polyform-licenses` (tag `1.0.0`, plik `PolyForm-Small-Business-1.0.0.md`, SHA-256 `03eea824bff13316b767424b3e8f49538b46e52d897aecc87d6344343364aa56`, pobrano 2026-12-12). Plik `NOTICE` zawiera linię `Required Notice:` wymaganą przez licencję — **nazwę posiadacza praw uzupełnia właściciel** (Q-OSS-1).
2. **Komunikacja:** projekt jest „**source-available**”, nie „open source”. README i dokumentacja nie używają określenia „open source” (CLAUDE.md używa go jako celu — doprecyzować po akceptacji ADR). Licencja ogranicza zakres zastosowań, więc nie spełnia Open Source Definition OSI; GitHub może pokazywać ją jako „Other”/niestandardową.
3. **Duże firmy:** licencja komercyjna udzielana indywidualnie przez właściciela (poza zakresem repozytorium). Wymaga to, by właściciel miał prawa do całego kodu — patrz pkt 4.
4. **Wkład zewnętrzny:** zasada „licencja wejściowa = wyjściowa” (PolyForm SB) **nie wystarcza**, jeśli właściciel ma sprzedawać licencje komercyjne, bo musi móc relicencjonować cudzy kod. Rekomendacja: **CLA** (zgoda na relicencjonowanie, np. przez CLA Assistant) **oraz** sygnowanie commitów **DCO** (`git commit -s`, https://developercertificate.org — tekst DCO nie jest tu powielany). Sam DCO potwierdza prawo do wniesienia kodu, ale **nie** daje prawa do sprzedaży licencji komercyjnych. Do czasu wyboru CLA (Q-OSS-1/BACKLOG) CONTRIBUTING wymaga DCO i informuje, że pull requesty od osób trzecich mogą zostać przyjęte dopiero po CLA.
5. **Zależności (ADR-006):** muszą pozostać **permisywne** (MIT, Apache-2.0, BSD, MS-PL, PostgreSQL, ISC…). Zakaz GPL/AGPL/LGPL w komponentach linkowanych staje się dodatkowo wymogiem zgodności z PolyForm (dołączenie kodu copyleft narzuciłoby warunki sprzeczne z PolyForm). **Uwaga QuestPDF (Q-02):** wyjątek Community dla „projektów open source na licencji OSI” **nie obejmuje** PolyForm; obowiązuje próg przychodu < 1 mln USD dla *każdego* użytkownika końcowego, a organizacje powyżej progu potrzebują własnej licencji QuestPDF — to zgodne z progiem PolyForm SB co do rzędu wielkości, ale trzeba to jasno opisać w dokumentacji instalacji i zachować port `IPdfRenderer` (wymienialny renderer).
6. **Dystrybucja:** każda kopia musi zawierać `LICENSE`, `NOTICE` i linie `Required Notice:` (obrazy kontenerów, paczki publish — dodać do etapów 15/27).

## Konsekwencje

- **Pozytywne:** cel właściciela (darmowe dla małych, płatne dla dużych) jest wprost zapisany w licencji z ustaloną, gotową treścią; licencja nie blokuje użycia przez JDG.
- **Negatywne / koszty:** brak statusu OSI (mniejsza widoczność, brak części programów OSS, możliwe opory współtwórców); wymóg CLA zmniejsza liczbę wkładów; egzekwowanie progów leży po stronie właściciela; zmiana licencji w przyszłości wymaga zgody autorów (stąd CLA od początku).
- **Egzekwowanie:** raport licencji w CI (ADR-006 pkt 5) odrzuca licencje spoza listy; DCO — sprawdzenie sygnowania w CI (BACKLOG); `LICENSE` nie jest edytowany ręcznie.

## Źródła i data weryfikacji

| Źródło | URL | Data weryfikacji | Uwagi |
|---|---|---|---|
| Tekst PolyForm Small Business 1.0.0 | https://raw.githubusercontent.com/polyformproject/polyform-licenses/1.0.0/PolyForm-Small-Business-1.0.0.md | 2026-12-12 | pobrano i skopiowano bez zmian; strona `polyformproject.org/licenses/small-business/1.0.0/` zwróciła 404 przy pobraniu (adres z nagłówka tekstu bez końcowego `/` nie testowany) |
| Open Source Definition (kryteria 5–6: brak dyskryminacji osób/grup i zastosowań) | https://opensource.org/osd | nie pobierano w tej sesji — z wiedzy ogólnej | do potwierdzenia |
| Właściwości AGPL-3.0 i PolyForm Noncommercial | — | z wiedzy ogólnej, nie pobierano | do potwierdzenia przed publikacją |
