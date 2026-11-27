# ADR-016: Model uprawnień i role

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02b (decyzja Q-05: role własne w v1)

## Decyzja

- **Uprawnienie = zasób + akcja:** `{zasob}.{akcja}` (małe litery, cyfry, myślnik; regex `^[a-z][a-z0-9-]*\.[a-z][a-z0-9-]*$`), np. `faktury.zatwierdz`. Akcja odczytu to zawsze `odczyt`. Deny by default.
- **Katalog:** każdy moduł rejestruje `IPermissionProvider` (skanowanie assembly modułów — bez edycji rdzenia); `PermissionCatalog` waliduje format, unikalność kodów i to, że zasób należy do jednego modułu (błąd startu przy konflikcie). Znaczniki: `TylkoWlasciciel`, `DlaAudytora`.
- **Role systemowe (szablony `IRoleTemplate`)**, seedowane przy `UtworzFirme` i synchronizowane z katalogiem przy starcie (`SystemRoleSynchronizer`): Owner = cały katalog; Accountant = wszystko poza `TylkoWlasciciel`; Viewer = `*.odczyt` bez `TylkoWlasciciel` (np. lista kluczy API); Auditor = to samo + `DlaAudytora`. Nowe uprawnienia modułów trafiają do ról systemowych wg konwencji, **nigdy** automatycznie do ról własnych.
- **Role własne:** tworzone przez uprawnionych; zbiór uprawnień ⊆ uprawnienia wykonującego (zapobiega eskalacji; dotyczy też przypisywania ról i zaproszeń); role systemowe nieusuwalne i niezmienialne; rola przypisana do członka nie może być usunięta.
- **Egzekwowanie:** `[RequiresPermission]` obowiązkowy dla `ITenantScoped` (test architektury, kody muszą istnieć w katalogu); `AuthorizationBehavior` [200] + metadane endpointu `RequirePermission` (manifest bezpieczeństwa); uprawnienia liczone per żądanie z krótkiego cache (30 s, wersjonowany per tenant i unieważniany zapisem członkostw/ról w tym procesie; inne instancje — do TTL).
- **Niezmienniki:** ostatni aktywny Owner nie może odejść, zostać zawieszony, usunięty ani zdegradowany.
- **Dokumentacja:** `docs/PERMISSIONS.md` generowany testem snapshotu.

## Odrzucone

`HybridCache` (cache w pamięci procesu wystarcza w v1; unieważnianie między instancjami przez TTL), uprawnienia w tokenie (brak natychmiastowego odebrania dostępu).
