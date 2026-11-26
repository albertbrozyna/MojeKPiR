# Uprawnienia i mapowanie ról

Format uprawnień: `{modul}.{akcja}` (PLAN §3.3, ADR-001). Deny by default. Role systemowe per tenant:

- **Owner** — wszystko.
- **Accountant** — wszystko poza administracją firmy (członkowie, role, klucze API, usunięcie firmy, RODO-usunięcie, restore).
- **Viewer** — `*.odczyt`.
- **Auditor** — `*.odczyt` + `audyt.przegladaj` + eksporty/raporty.

Od etapu 02b tabela jest generowana testem/snapshotem z implementacji `IPermissionProvider` każdego modułu — nie edytować ręcznie po wprowadzeniu generatora.

| Uprawnienie | Opis | Owner | Accountant | Viewer | Auditor |
|---|---|---|---|---|---|
| — | (brak — pierwsze uprawnienia w etapie 02b) | — | — | — | — |
