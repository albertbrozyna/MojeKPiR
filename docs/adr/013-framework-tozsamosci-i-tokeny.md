# ADR-013: Framework tożsamości i tokeny

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02a

## Kontekst

Potrzebujemy uwierzytelniania zgodnego z ASVS L2 (V2/V3) dla klientów API i, w 02f, dla przeglądarki (BFF z cookie) — z natychmiastowym odwoływaniem dostępu i anty-enumeracją.

## Decyzja

- **ASP.NET Core Identity Core** (`UserManager`, hasher, lockout, tokeny jednorazowe) z własnymi tabelami `identity_*` i **własnymi endpointami** (`/api/v1/auth`, `/api/v1/account`). Konto (`AppUser`) żyje w Infrastructure; Application widzi je wyłącznie przez port `IIdentityGateway`.
- **Access token:** JWT podpisany **ES256**, nagłówek `kid`, krótkożyjący (domyślnie 10 min, `Identity:AccessTokenLifetime`). Walidacja: `iss`, `aud`, `exp`, `nbf`, algorytm na białej liście (`ValidAlgorithms = [ES256]`, `RequireSignedTokens`), `ClockSkew` 30 s. Brak uprawnień w tokenie.
- **Klucze podpisu:** tabela `identity_signing_keys`; klucz prywatny (PKCS#8) chroniony ASP.NET Data Protection (klucze DP w tabeli `data_protection_keys`, wspólne dla instancji). Rotacja co `Identity:Jwt:KeyRotationInterval` (30 dni); poprzednie klucze zostają w zbiorze weryfikacyjnym przez dwa okresy rotacji. Szyfrowanie kluczy DP przez KEK — 02c.
- **Refresh token:** nieprzezroczysty (256 bitów), w bazie wyłącznie hash SHA-256, **jednorazowy** i rotowany; rodzina tokenów = agregat `SesjaUzytkownika` (absolutny limit życia 90 dni, token 14 dni, nieprzedłużany ponad limit sesji). Ponowne użycie wykorzystanego tokenu odwołuje całą sesję i zgłasza `WykrytoPonowneUzycieTokenu` (e-mail-alarm przez outbox).
- **Natychmiastowe odwołanie:** po walidacji JWT middleware sprawdza status sesji (`sid`) w bazie; krótki cache `Identity:SessionStatusCacheSeconds` (domyślnie 5 s, 0 = wyłączony). Cache nie jest unieważniany przy odwołaniu — okno do 5 s to świadomy kompromis wydajność/natychmiastowość.
- **Porażka z zapisem (`[CommitOnFailure]`):** logowanie (licznik lockoutu) i refresh (odwołanie sesji po reuse) zwracają błąd, ale muszą zachować zmiany stanu; `UnitOfWorkBehavior` domyślnie robi rollback przy porażce, więc te komendy oznaczone są atrybutem `CommitOnFailureAttribute`.
- **Anty-enumeracja:** rejestracja, forgot, resend — zawsze 202 z identyczną treścią i nagłówkami; informację o istniejącym koncie dostaje właściciel e-mailem. Logowanie: zły login, zła hasło, konto zablokowane → jednakowe 401; „e-mail niepotwierdzony” (403) ujawniane dopiero po poprawnym haśle. Dla nieistniejącego konta liczony jest hash „atrapy” (wyrównanie czasu).
- **E-maile przez outbox:** zdarzenie `ZazadanoWyslaniaEmaila` (token jednorazowy w ładunku outboxa) → konsument renderuje `IEmailTemplate` i wysyła przez `IEmailSender` (SMTP/MailKit; TLS wymagany poza Development przez `Email:Smtp:UseTls`).
- **Limity żądań:** polityka `auth-strict` (per IP) na `auth/*` oraz limit per konto (hash e-maila) na login/register/forgot/resend/reset (`RateLimiting:*`); globalny limit per użytkownik/IP.
- **Rdzeń zawsze włączony:** rejestracja usług tożsamości nie jest `IModule` (nie wyłączana przez `Modules:Enabled`).
- **Administrator instancji:** flaga `IsInstanceAdmin`; nadawana przy potwierdzeniu e-maila wyłącznie gdy e-mail równa się `Identity:BootstrapAdminEmail`.

## Odrzucone alternatywy

OpenIddict (złożoność OIDC), Keycloak (zewnętrzny serwer, gorsza przenośność), Duende (licencja komercyjna), `MapIdentityApi` (tokeny nieprzezroczyste, mała kontrola nad rotacją i anty-enumeracją).

## Konsekwencje

- Odwołanie sesji kosztuje jedno zapytanie na żądanie (z krótkim cache).
- Tabele sesji/refresh rosną: wygasłe tokeny nie są ładowane przy rotacji; job sprzątający wygasłe sesje/tokeny — BACKLOG.
- Do zweryfikowania w V-22: aktualna numeracja ASVS i potwierdzenie parametrów PBKDF2 (ADR-014).
