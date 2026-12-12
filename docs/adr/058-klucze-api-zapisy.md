# ADR-058: Klucze API — kontrolowane zapisy dla agentów i integracji (dodatek do ADR-020)

- **Status:** Przyjęty (decyzja właściciela, 2026-12-12; zamyka BACKLOG O-17c-1)
- **Data:** 2026-12-12
- **Etap:** 17c-2
- **Decydujący:** właściciel projektu

## Kontekst

ADR-020 dopuszczał dla kluczy API wyłącznie odczyt (`[AllowApiKey]` na zapytaniach). Agent MCP z kluczem nie mógł więc pracować na danych (pola własne, załączniki, raporty, wyciągi, kalendarz). Właściciel zdecydował o rozszerzeniu allowlisty o wybrane zapisy, z zachowaniem ścisłej kontroli.

## Decyzja

1. **Allowlista nadal jawna, per żądanie** (`[AllowApiKey]`; zmiana wymaga zmiany manifestu w `tests/MojeKpir.Security.Tests/ApiKeyAllowlistTests.cs`). Dodane obszary:
   - pola własne: definicje (odczyt, tworzenie, zmiana, archiwizacja/przywrócenie, kolejność), katalog typów; wartości przez zapis kontrahenta;
   - kontrahenci: tworzenie, zmiana, archiwizacja/przywrócenie, rachunki, metadane formularza/listy (bez historii audytu);
   - akcje: katalog i dostosowania (lista/tworzenie/zmiana/usunięcie);
   - załączniki: dodanie, nowa wersja, usunięcie/przywrócenie, odczyt, lista, treść (bez retencji prawnej);
   - raporty: katalog, uruchomienie, eksport;
   - wyciągi: podgląd i zatwierdzenie importu, parsery, lista/odczyt importów, transakcje, profile CSV (odczyt);
   - kalendarz: podgląd, terminy własne (CRUD, ukończenie), lista źródeł (bez zmiany źródeł); powiadomienia własne: lista, licznik, kanały, preferencje (odczyt), oznaczanie, usuwanie;
   - numeracja: odczyt serii i podgląd następnego numeru.
2. **Poza allowlistą (tylko człowiek / step-up):** klucze API; zmiany ról, członków, zaproszeń; kopie zapasowe i przywracanie; RODO (anonimizacja, usunięcie firmy); webhooki; akcje własne (tworzenie, zmiana, rotacja sekretu, uruchomienie); retencja załączników; wycofanie importu wyciągu; profile CSV (zapis); zmiana źródeł terminów i preferencji powiadomień; historia audytu; administracja/rotacja kluczy; konto/MFA/step-up. Odpowiedź: `403 auth.klucz_api_niedozwolony`.
3. **Uprawnienia bez zmian:** efektywne uprawnienia klucza = zakres klucza ∩ uprawnienia twórcy; zapis wymaga uprawnienia endpointu (np. `kontrahenci.edycja`). Obcy tenant: 404 (filtr EF + RLS).
4. **Audyt:** wpis z `actorType=ApiKey` i `actorId` = id klucza (twórca klucza jest znany z rejestru kluczy). Dotyczy sukcesów i porażek; zamyka O-17c-5 w części „kanał w audycie”.
5. **Limit:** zapisy (POST/PUT/PATCH/DELETE) uwierzytelnione kluczem mają osobną partycję limitera per klucz: `RateLimiting:ApiKeyWritePermitPerMinute` (domyślnie 60/min); odczyty kluczem i sesje użytkownika — limit domyślny. Eksport/upload nadal podlegają polityce `heavy`.
6. **Idempotencja:** `Idempotency-Key` działa tak jak dla sesji (komendy oznaczone `IIdempotentCommand`: m.in. kontrahent, definicja pola).

## Konsekwencje

- Wyciek klucza z uprawnieniami zapisu pozwala zmieniać dane w zakresie uprawnień klucza — mitygacja: minimalny zakres, krótka ważność, odwołanie, audyt, limit (THREAT-MODEL T70). Zalecane: osobny klucz „tylko odczyt” dla raportowania.
- Agent MCP nadal domyślnie w trybie odczytu (`Mcp:AllowWrite=false`); zapisy to świadoma konfiguracja.
- Nowy endpoint kluczem API wymaga świadomej zmiany manifestu allowlisty.
