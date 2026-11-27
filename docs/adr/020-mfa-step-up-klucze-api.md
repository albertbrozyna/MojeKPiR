# ADR-020: MFA TOTP, step-up i klucze API

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02d

## Decyzja

- **TOTP (RFC 6238):** własna implementacja (HMAC-SHA1, 30 s, 6 cyfr, okno ±1 krok, porównanie w czasie stałym) zamiast Otp.NET — brak nowej zależności; zgodność potwierdzona wektorami z dodatku B RFC 6238. SHA-1 wymagany przez standard/aplikacje uwierzytelniające (`CA5350` wyciszone z uzasadnieniem).
- **Sekret TOTP** szyfrowany DEK systemowym (`IFieldEncryptor`, cel `mfa-totp`, rekord = id użytkownika); `IReencryptable` (`MfaSecretReencryptor`) re-szyfruje po rotacji.
- **Ochrona przed powtórzeniem:** `KonfiguracjaMfa.OstatniKrok` — kod z już użytego (lub wcześniejszego) kroku jest odrzucany. **Blokada:** 5 błędnych kodów → 15 min; odpowiedź zawsze `mfa.kod_niepoprawny` (bez ujawniania blokady).
- **Kody odzyskiwania:** 10 kodów po potwierdzeniu, jako hashe w kolumnie `text[]` (zamiast osobnej tabeli), jednorazowe; nowe kody (step-up) zastępują poprzednie.
- **Logowanie:** `Zaloguj` zwraca tokeny albo `{mfaRequired, mfaToken}` (token pośredni 5 min, Data Protection time-limited); `POST /auth/login/mfa` → sesja z `amr=pwd,mfa`. `amr` i `auth_time` są zapisane w sesji i przenoszone do kolejnych access tokenów (refresh nie obniża poziomu).
- **Step-up:** `[RequiresStepUp]` (rotacja DEK, wyłączenie MFA, nowe kody odzyskiwania, tworzenie/odwoływanie kluczy API) wymaga `auth_time` w oknie `Security:StepUpWindow` (10 min); `POST /auth/step-up` (kod MFA albo hasło dla kont bez MFA) odświeża `auth_time` sesji. Klucz API nigdy nie spełnia step-upu.
- **Wymuszenie MFA (zamiast tokenu `scope=mfa_setup`):** `MfaEnforcementBehavior` — żądania `ITenantScoped` użytkownika z rolą Owner/Accountant w bieżącej firmie bez `mfa` w `amr` kończą się `403 mfa_wymagane`; endpointy konta/MFA działają (nie są tenantowe). Przełącznik `Security:RequireMfaForPrivilegedRoles` (domyślnie włączony; wyłączony w testach). Wyłączenie MFA zabronione dla użytkowników z rolą uprzywilejowaną w jakiejkolwiek firmie (`IPrivilegedRoleChecker` sprawdza firmy pojedynczo ze względu na RLS).
- **Klucze API:** format `mkp_{tenant:N}_{sekret}` (id tenanta nie jest tajne — pozwala ustawić kontekst przed wyszukaniem po prefiksie), w bazie prefiks + SHA-256 sekretu, porównanie `FixedTimeEquals`; wygasanie obowiązkowe (max `Tenancy:ApiKeyMaxLifetime`, 365 d); sekret pokazywany raz. Uwierzytelnianie: schemat `ApiKey` (`Authorization: ApiKey …` lub `X-Api-Key`) wybierany przez schemat „Smart”; principal = twórca klucza w firmie klucza z `amr=apikey`. **Uprawnienia = zakres klucza ∩ bieżące uprawnienia twórcy** (liczone przy każdym żądaniu). **Deny by default:** klucz API ma dostęp tylko do żądań oznaczonych `[AllowApiKey]` (obecnie: odczyty członków, ról, zaproszeń, katalogu uprawnień) — zarządzanie kluczami, członkami, rolami, MFA, step-up itd. są wykluczone.
- Viewer/Auditor nie dostają uprawnień `TylkoWlasciciel` (np. lista kluczy API).

## Konsekwencje / odstępstwa

- Po włączeniu MFA bieżąca sesja ma jeszcze `amr=pwd` — dla ról uprzywilejowanych trzeba zalogować się ponownie z drugim składnikiem.
- Refresh nie przenosi `tid` (po odświeżeniu trzeba ponownie wybrać firmę).
- Brak Idempotency-Key dla `POST /klucze-api` (odpowiedź z sekretem nie trafia do rekordów idempotencji).
- WebAuthn/passkeys — później (BACKLOG).
