# FA (3) — schemat faktury ustrukturyzowanej KSeF

Źródło: Ministerstwo Finansów, repozytorium dokumentacji KSeF 2.0 <https://github.com/CIRFMF/ksef-docs>, katalog `faktury/schemy/FA`,
commit `ac7de0f7e8322fb832c75b37db33003a0e7843d2` (2026-12-22), pobrane 2026-12-23. Wzór CRD: `http://crd.gov.pl/wzor/2025/06/25/13775/` — obowiązuje dla faktur
wystawianych od 2026-02-01 (V-05, ADR-090).

| Plik | Plik w źródle | Rola | SHA-256 |
|---|---|---|---|
| `Schemat_FA3_v1-0E.xsd` | `schemat_FA(3)_v1-0E.xsd` (sama nazwa zmieniona) | schemat główny | `b646b6b525f51adf1bb2545f111fc8ca6e7aa6dd2f98948f1667d3695c06d958` |
| `StrukturyDanych_v10-0E.xsd` | `bazowe/StrukturyDanych_v10-0E.xsd` | typy złożone (import) | `cb08348374598e1e716e086c40d740390fb9e1bfa3aba1f4ec4cba0e1ef6d60f` |
| `ElementarneTypyDanych_v10-0E.xsd` | `bazowe/ElementarneTypyDanych_v10-0E.xsd` | typy elementarne (include) | `8daf4d3771de200b26b697294cc906a2add3de9acfbbd97f4b1bd4fc0e5ecb2f` |
| `KodyKrajow_v10-0E.xsd` | `bazowe/KodyKrajow_v10-0E.xsd` | kody krajów (include) | `48be2a9f181d7ff80f185c62491ba12604c5cacbbe21af8e2aaaf2c585bbd214` |

Sumy liczone z plików źródłowych (git normalizuje końce wierszy). Walidator nie sięga do sieci: adresy `http://crd.gov.pl/…` rozwiązuje do plików
wbudowanych w assembly pod nazwą `schemas/ksef/FA/3/*`. Nowa wersja struktury to nowy katalog i nowy rekord reguły `ksef.fa` z datą obowiązywania.

## Licencja

MIT License

Copyright (c) 2025 Ministerstwo Finansów

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
