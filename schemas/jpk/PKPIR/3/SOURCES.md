# JPK_PKPIR (3) — schemat XSD

Źródło: Ministerstwo Finansów (podatki.gov.pl / gov.pl, struktury JPK), schemat „JPK_PKPIR (3)”, wzór z 2024-10-30,
przestrzeń nazw `http://jpk.mf.gov.pl/wzor/2024/10/30/10302/`. Pliki pobrane 2026-12-15 i skopiowane bez zmian z `docs/zrodla/jpk/PKPIR-3/`
(ten sam zestaw co broszura KAS tamże; weryfikacja V-02, ADR-067).

| Plik | Rola | SHA-256 oryginału (przed normalizacją zakończeń wierszy przez git) |
|---|---|---|
| `Schemat_JPK_PKPIR_v3.xsd` | schemat główny | `a09c8f5f0812fa78fb103366d77fd8e31b45e9f9cfdb0bdb33a3950e578a4498` |
| `StrukturyDanych_v10-0E.xsd` | typy złożone e-Deklaracji (import) | `1137ce6e3c11c2b9ef3f05e4e72d6dcd6b4fa94908ea558f2ba15de0259bb2aa` |
| `ElementarneTypyDanych_v10-0E.xsd` | typy elementarne (include) | `8a531cb181d3e298d11b28766655ae91fee2d7851440095932ffc82137ed2be1` |
| `KodyKrajow_v10-0E.xsd` | słownik kodów krajów | `1d41a1b3184188f2d20a51d3afde26204dda182ec5dacf018204dcc9870dc644` |
| `KodyUrzedowSkarbowych_v8-0E.xsd` | słownik kodów urzędów skarbowych (import) | `af27f583ea1ceb44ed37e0ec0d9bfdf2bfda74aadd5841ccbf0fc241175c2e91` |

Schematy odwołują się do siebie adresami `http://crd.gov.pl/...`; aplikacja nigdy nie sięga do sieci — walidator (`XsdJpkSchemaValidator`)
rozwiązuje te adresy do plików wbudowanych w assembly (zasoby `schemas/jpk/PKPIR/3/*`). Aktualizacja schematu: nowy katalog wersji
(`schemas/jpk/PKPIR/4/`), nowy rekord reguły `kpir.jpk_pkpir` i wzoru `kpir.wzor` z datą obowiązywania — bez edycji istniejących plików.
