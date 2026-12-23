# JPK_V7M (3) — schemat XSD

Źródło: Centralne Repozytorium Dokumentów / Ministerstwo Finansów, wzór `http://crd.gov.pl/wzor/2025/12/19/14090/` (lista struktur:
https://www.gov.pl/web/kas/struktury-jpk). Obowiązuje za okresy od lutego 2026 r. Pliki pobrane 2026-12-23, bez zmian; kopia w `docs/zrodla/jpk/V7M-3/`
(weryfikacja V-03, ADR-079).

| Plik | Rola | SHA-256 oryginału (przed normalizacją zakończeń wierszy przez git) |
|---|---|---|
| `Schemat_JPK_V7M_v3.xsd` | schemat główny | `1870324001ba1318f0535841b963571e970b45ef32ba5ca3d433f0dc5da412df` |
| `StrukturyDanych_v12-0E.xsd` | typy e-Deklaracji (import) | `01c45f7515f46cfa9bec843feef1409c126af3bee4d4e25f0325ae6323a9d512` |
| `KodyKrajow_v13-0E.xsd` | słownik kodów krajów (import) | `447efc6e1a84de71d433666c60635856b8e01f090e5eedb3410b1afe545f8117` |
| `KodyUrzedowSkarbowych_v8-0E.xsd` | słownik kodów urzędów skarbowych (import) | `af27f583ea1ceb44ed37e0ec0d9bfdf2bfda74aadd5841ccbf0fc241175c2e91` |

Nowa wersja struktury: nowy katalog wersji, nowy rekord reguły `vat.jpk_v7` i generator wskazujący nowy schemat — bez edycji istniejących plików.
