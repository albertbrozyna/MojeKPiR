# RODO — rejestr przetwarzania i procedury

Dokument techniczny (nie porada prawna). Okresy retencji i podstawy prawne to decyzje właściciela (BACKLOG V-16); system nie zgaduje ich wartości.

## Dane osobowe w systemie

| Dane | Gdzie | Ochrona |
|---|---|---|
| Konto użytkownika (e-mail, telefon, hasło, MFA, sesje) | `identity_users`, `sesje_uzytkownikow`, `mfa_konfiguracje` | hasło haszowane, sekret MFA szyfrowany |
| Kontrahent będący osobą fizyczną (nazwa, identyfikator, adres, e-mail, telefon, rachunki, pola własne) | `kontrahenci`, `kontrahent_rachunki` | rachunki i pola wrażliwe szyfrowane kopertowo |
| Dane firmy (JDG) właściciela | `firmy`, `firma_*` | rachunki szyfrowane |
| Ślad działań (aktor) | `audit_entries` (append-only) | łańcuch hashy |

## Procedury

- **Dostęp/przenoszenie (art. 15, 20):** konto `GET /api/v1/rodo/moje-dane`; kontrahent `GET /api/v1/rodo/kontrahenci/{id}/dane` (`rodo.eksport`). Wynik JSON.
- **Usunięcie/ograniczenie (art. 17):** anonimizacja zamiast usunięcia tam, gdzie księgi są append-only: konto `POST /api/v1/rodo/konto/anonimizuj`, kontrahent `POST /api/v1/rodo/kontrahenci/{id}/anonimizuj` (`rodo.anonimizuj`). Okres retencji: `Rodo:RetencjaLat` i rejestr `IPodstawaRetencji`.
- **Usunięcie firmy:** `POST/DELETE/GET /api/v1/rodo/usuniecie-firmy`; konfiguracja `Backup:Usuwanie:*` (ADR-051). Domyślnie brak fizycznego usunięcia do ustawienia retencji.
- **Kopie zapasowe:** `/api/v1/kopie-zapasowe`; hasło archiwum nie jest przechowywane po zakończeniu zadania.

## Do uzupełnienia przez administratora

Podstawa prawna i okres przechowywania ksiąg, treść polityki prywatności, umowy powierzenia, procedura naruszeń (zob. OPERATIONS §6).
