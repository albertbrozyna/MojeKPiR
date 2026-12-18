# ADR-071: Dane podatnika w profilu firmy i ich użycie w nagłówku JPK_PKPIR

- **Status:** Przyjęty
- **Data:** 2026-12-17
- **Etap:** 07c-2
- **Decydujący:** właściciel projektu (domyślne rozstrzygnięcia sesji; P-13 — decyzja właściciela)

## Kontekst

Nagłówek JPK_PKPIR (`Podmiot1/OsobaFizyczna`, `KodUrzedu`, `Kasowy_PIT`) wymagał podawania imienia, nazwiska, daty urodzenia, kodu urzędu
skarbowego i znacznika metody kasowej przy każdym generowaniu (O-07c-1, O-07b1-5). Dane osobowe muszą być szyfrowane (envelope encryption, ADR-018).

## Decyzja

1. **Osobny agregat `DanePodatnika`** (tabela `firma_dane_podatnika`, 1:1 z tenantem, RLS) zamiast rozszerzania `Firma`: imię, nazwisko i data
   urodzenia jako jeden szyfrogram (tekst `data\nimię\nnazwisko` — Application nie używa System.Text.Json) (`IFieldEncryptor`, cel `firma-podatnik`, re-szyfrowanie po rotacji DEK, backup jawny w szyfrowanym
   archiwum). Odczyt wymaga uprawnienia `firma-podatnik.wglad` (nie kończy się na `.odczyt`, więc role Viewer/Auditor go nie dostają),
   zapis — `firma-podatnik.edycja`; DTO i zlecenie JPK mają pola `[Wrazliwe]` (maskowane w logach i audycie); bez `[AllowApiKey]`.
2. **Kod urzędu — własna oś czasu w agregacie** (jsonb `kody_urzedu`, append-only, `KodUrzeduNaDzien`), nie oś `RodzajUstawienia` firmy:
   tamta ma zamknięte listy wartości (`UstawieniaWartosci`, wybór z listy w SPA) i strażników okresów zamkniętych KPiR, a kod urzędu jest
   kodem z ~400-elementowego słownika MF (walidowanego przez XSD przy generowaniu) i nie wpływa na wyliczenia księgi. Semantyka ta sama:
   zmiana od dnia późniejszego niż ostatnia, historia zostaje; pierwszy wpis obowiązuje także wstecz (brak wcześniejszej wiedzy).
3. **Generowanie JPK_PKPIR:** `podatnik` w zleceniu jest opcjonalny (zgodność wstecz — stare zlecenia z kompletem danych działają bez zmian).
   Pierwszeństwo: niepuste pole zlecenia → profil firmy (kod urzędu na **ostatni dzień okresu** pliku); `kasowyPit` podany jawnie (`true`/`false`)
   → wartość ze zlecenia, `null`/brak → znacznik metody kasowej z ewidencji (etap 07b-1) za rok okresu. Zmiana zachowania: brak `kasowyPit`
   oznaczał wcześniej `false`. Brak pola w obu źródłach → 400 `kpir.jpk_podatnik_brak` z listą pól `podatnik.*`.
4. **SPA:** sekcja „Dane podatnika” na stronie firmy z metadanych (`firma/podatnik/metadane-formularza`, nowy dostawca pól i zasób układu
   `firma.podatnik.formularz` z edytorem układu); formularz generowania JPK pomija pola `podatnik.*`, gdy profil jest kompletny
   (`danePodatnikaZProfilu`), a pola `podatnik.kasowyPit` nie ma (zawsze z ewidencji; API nadal przyjmuje nadpisanie).

## Konsekwencje

- Biuro rachunkowe: operator z rolą Accountant widzi i zmienia dane podatnika klienta (dostęp w ramach macierzy biuro→klient, audyt).
- Spółki/`OsobaNiefizyczna` i słownik kodów US w SPA (zamiast pola tekstowego) — luki O-07c2-1, O-07c2-2.
