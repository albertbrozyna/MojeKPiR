# ADR-054: Tryb demo z danymi syntetycznymi

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-12-12
- **Etap:** 23
- **Decydujący:** właściciel projektu

## Kontekst

Publikacja jako open source wymaga, by nowy użytkownik mógł obejrzeć aplikację bez własnych danych i bez źródeł przepisów podatkowych. Dane demo nie mogą trafić do instalacji produkcyjnej ani zmieszać się z danymi rzeczywistymi, nie wolno omijać authz, izolacji tenantów, RLS i audytu.

## Decyzja

1. **Dane tworzone wyłącznie przez publiczne API.** `DemoSeeder` (Application) rejestruje konto właściciela demo przez `IIdentityGateway` (pomija pocztę), loguje się przez `/api/v1/auth/login`, tworzy firmę i przełącza kontekst; dalej dostawcy wołają to samo API co klient. Dzięki temu obowiązują uprawnienia, walidacja, filtry/RLS i audyt, a nie powstaje drugi, równoległy model zapisu.
2. **Uruchamianie.** Komenda `seed-demo` (jak `seed-rules`): host na losowym porcie pętli zwrotnej, wgranie, zakończenie (kod 0 = utworzono/już istnieje, 1 = odmowa/błąd). Opcjonalnie `Demo:Enabled=true` wgrywa dane po starcie instancji. Hasło właściciela: losowe (drukowane raz na stdout, nie do logów) albo `Demo:OwnerPassword`; konto jest jawnie jednorazowe.
3. **Zabezpieczenia.** (a) `Production` odrzucane bez `Demo:AllowInProduction=true`; (b) odmowa, gdy istnieje jakiekolwiek konto spoza demo (konta użytkowników są tabelą globalną, więc wykrycie nie zależy od RLS); (c) idempotencja: po udanym wgraniu konto demo dostaje claim `mojekpir:demo`, kolejne uruchomienia nic nie zmieniają i nie zwracają hasła; przerwane wgranie (konto bez znacznika) jest odrzucane z instrukcją czyszczenia bazy.
4. **Rozszerzalność (OCP).** `IDemoDataContributor` (`Name`, `Order`, `ContributeAsync(DemoContext)`) wykrywany skanem assembly modułów i pluginów (jak `IFieldType`); nowy moduł = nowy plik. Dostawcy startowi: kontrahenci z polami własnymi, załączniki, dostosowanie akcji, raport. Generator deterministyczny (`Demo:Seed`).
5. **Dane fikcyjne.** Nazwy z `[DEMO]`, NIP-y z poprawną sumą kontrolną i prefiksem `000` (nieprzydzielany urzędom skarbowym — wniosek z konstrukcji numeru; do potwierdzenia w źródle przy weryfikacji NIP, BACKLOG), załączniki (PDF zbudowany w kodzie, tekst) bez rzeczywistej treści.

## Konsekwencje

Wymaga wyłączenia MFA dla ról uprzywilejowanych na instancji demo (`Security:RequireMfaForPrivilegedRoles=false`) — właściciel demo nie ma TOTP. Reset cykliczny, baner i dane księgowe odłożone (BACKLOG O-23-*). Wgranie jest atomowe tylko logicznie (znacznik na końcu), nie transakcyjnie.

## Alternatywy

| Alternatywa | Powód odrzucenia |
|---|---|
| Zapis przez repozytoria/EF z pominięciem handlerów | Omija walidację, audyt i uprawnienia; drugi model zapisu do utrzymania. |
| Dane demo w migracjach | Trafiałyby do produkcji. |
| Reset przez usunięcie firmy demo | Sprzeczne z append-only i łańcuchem audytu; reset = czysta baza. |
