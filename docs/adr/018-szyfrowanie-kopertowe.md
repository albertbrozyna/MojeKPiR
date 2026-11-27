# ADR-018: Szyfrowanie kopertowe (KEK/DEK)

- **Status:** Zaproponowany (do akceptacji właściciela)
- **Data:** 2026-11-27
- **Etap:** 02c

## Decyzja

- **KEK** (`IKeyProvider`, adapter `LocalKeyProvider`): 256-bitowy klucz w pliku (`Keys:Local:Path`, wolumen trwały), wersjonowany, generowany przy pierwszym użyciu; zawartość pliku chroniona ASP.NET Data Protection (klucze DP w bazie). Port pozwala podmienić adapter na Key Vault (15a).
- **DEK** per tenant i systemowy w `encryption_keys` (`tenant_id` NULL dla systemowego, `wersja`, `zaszyfrowany_dek` = nonce‖ciphertext‖tag z AES-256-GCM pod KEK, `kek_wersja`, `status` Aktywny/Wycofywany). RLS: tenant widzi swoje DEK i systemowy (owinięty).
- **Szyfrowanie pól — jawne** (`IFieldEncryptor`), nie przez `ValueConverter` (konwerter nie zna tenanta i identyfikatora rekordu): AES-256-GCM, losowy nonce 96 bit, **AAD = tenant|cel|rekord**. Format: `v1.{wersjaDek}.{nonce}.{ciphertext‖tag}` (base64url). Zmiana tenanta/celu/rekordu lub modyfikacja → `CryptographicException`.
- **Rotacja DEK** (`IDekRotation`, admin): nowa wersja Aktywna, poprzednie Wycofywany (tylko do odczytu); `NeedsReencryptionAsync` + rejestr `IReencryptable` + `ReencryptionRunner` re-szyfrują dane modułów (pierwszy konsument: sekrety TOTP w 02d).
- **Blind index** (`IBlindIndexer`): HMAC-SHA256 z kluczem HKDF wyprowadzonym z DEK wersji 1 tenanta i celu (stabilny mimo rotacji, żeby indeks pozostał porównywalny).
- Cache odszyfrowanych DEK w pamięci (TTL 5 min).

## Konsekwencje / ryzyka

- **Utrata KEK = utrata danych** — backup pliku KEK obowiązkowy (OPERATIONS §4). Rotacja KEK: dopisanie wersji do pliku (stare wersje zostają do odwijania DEK) + re-wrap DEK (procedura w OPERATIONS; narzędzie — BACKLOG).
- Zerowanie odszyfrowanych DEK w cache przy wygaśnięciu nie jest zaimplementowane (ryzyko wyścigu z użyciem klucza) — BACKLOG.
