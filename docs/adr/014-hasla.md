# ADR-014: Hasła

- **Status:** Zaproponowany (do akceptacji właściciela; parametry do potwierdzenia w V-22)
- **Data:** 2026-11-27
- **Etap:** 02a

## Decyzja

- **Hasher:** hasher ASP.NET Core Identity (format V3, PBKDF2-HMAC-SHA512) z `IterationCount = 210 000` (`Identity:PasswordHashIterations`) — wartość zgodna z OWASP Password Storage Cheat Sheet dla PBKDF2-HMAC-SHA512 według stanu wiedzy z ostatniej weryfikacji; **V-22: potwierdzić aktualną wartość w źródle** (nie udało się pobrać strony w środowisku wykonawczym). Migracja hashy: `SuccessRehashNeeded` obsługiwany przez `UserManager.CheckPasswordAsync` przy logowaniu.
- **Polityka (`PolitykaHasla` w Domain):** minimalna długość 12 (konfigurowalna), maksymalna 128 (≥ 64), **bez reguł kompozycji**, dowolne znaki Unicode, długość liczona w elementach tekstu.
- **HIBP:** port `IBreachedPasswordChecker`; adapter `HibpBreachedPasswordChecker` (k-anonymity: do usługi trafia prefiks 5 znaków SHA-1, nagłówek `Add-Padding: true`, timeout 3 s). Domyślnie **wyłączony** (`Identity:BreachCheck:Enabled`); przy awarii usługi fail-open z ostrzeżeniem w logu (`FailOpen`). SHA-1 wymusza protokół HIBP (`CA5350` wyciszone z uzasadnieniem). **V-23:** zweryfikować warunki użycia API (atrybucja).
- **Lockout:** 5 nieudanych prób → blokada 15 min (konfiguracja); zablokowane konto nie weryfikuje hasła i odpowiada jak zły login.
- **Tokeny e-mail:** `DataProtectorTokenProvider`; potwierdzenie/zmiana e-maila 24 h, reset hasła 1 h (osobny dostawca); potwierdzenie i reset zmieniają stempel bezpieczeństwa (jednorazowość).

## Odrzucone alternatywy

Argon2id (biblioteka zewnętrzna — weryfikacja licencji/utrzymania, możliwy późniejszy upgrade dzięki migracji hashy).
