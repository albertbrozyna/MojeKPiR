# ADR-094: Wysyłka faktur do KSeF 2.0 (06b)

- **Status:** Zaproponowany (zastępuje część KSeF z zaplanowanego ADR-029: wysyłka)
- **Data:** 2026-12-24
- **Etap:** 06b
- **Decydujący:** sesja (do akceptacji właściciela)

## Źródła

Dokumentacja i OpenAPI KSeF 2.0 z repozytorium CIRFMF/ksef-docs, commit `ac7de0f` (uwierzytelnianie, sesja interaktywna, limity, kody QR, UPO v4-3, wykrywanie duplikatów). Odczyt 2026-12-24, V-06.
Klient był sprawdzany **wyłącznie na symulatorze w programie**. Żadne żądanie nie trafiło do środowisk KSeF.

## Decyzje

1. **Wysyłka jest domyślnie wyłączona** (`Ksef:WysylkaWlaczona=false`). Produkcja wymaga dodatkowo `Ksef:Produkcja:Dozwolone=true`, a firma sama wybiera środowisko.
2. **Wysyłkę zleca człowiek.** Komendy zapisu nie przyjmują klucza API i nie są narzędziami MCP. Wystawienie faktury niczego nie wysyła automatycznie.
3. **Zlecenie i przesłanie to osobne kroki.** Zlecenie zapisuje niezmienny plik XML. Zadanie w tle (co minutę) otwiera sesję, przesyła faktury, sprawdza stan i pobiera UPO; transakcje bazy nie
   obejmują ruchu sieciowego.
4. **Bez podwójnej wysyłki.** Zamiar przesłania jest zapisywany przed żądaniem. Gdy odpowiedź nie dotrze, program czyta listę faktur sesji i szuka własnego skrótu; ponawia dopiero, gdy faktury tam nie ma.
   Duplikat (kod 440) o tym samym skrócie oznacza „już przyjęta” i przejmuje numer, a o innym skrócie kończy się odrzuceniem. Baza dopuszcza jedną aktywną wysyłkę faktury na środowisko.
5. **Błędy:** odrzucenie treści kończy wysyłkę bez ponowień; błąd przejściowy ma rosnący odstęp do `MaksProb` prób, potem stan „Wstrzymana” i decyzja człowieka. Limit żądań (429, `Retry-After`)
   i błędne poświadczenie nie zużywają prób.
6. **Numer KSeF należy do wysyłki, nie do faktury** — jest osobny dla każdego środowiska. Tylko numer produkcyjny trafia do ewidencji VAT i JPK oraz odblokowuje korektę zmniejszającą.
   Korekta i faktura rozliczająca zaliczki biorą numery z tego samego środowiska; bez nich zlecenie jest odrzucane.
7. **Archiwum:** wysłany XML i UPO są w bazie (`ksef_pliki`), nieusuwalne i niezmienne (trigger), w kopii zapasowej. „Pobierz XML” wydaje potem plik wysłany, a nie zbudowany od nowa.
8. **Poświadczenia** (token albo certyfikat z kluczem) są szyfrowane kopertowo, zmiana wymaga ponownego potwierdzenia tożsamości, API ich nie zwraca i nie wchodzą do kopii zapasowej. Tokeny dostępu są tylko w pamięci.
9. **Kryptografia tylko z .NET:** RSA-OAEP, AES-256-CBC, `SignedXml` (XAdES-BES, RSA i ECDSA).
10. **Wizualizacja** to zwykły wydruk faktury z sekcją `ksef`: numer, KOD I i adres weryfikacji. Środowisko inne niż produkcja jest na wydruku wyraźnie oznaczone.
11. **Symulator** (`Ksef:Atrapa=true`) działa w pamięci procesu, nie łączy się z siecią i nie wystartuje w środowisku Production ani razem z produkcją KSeF.

## Konsekwencje

Tryby offline i KOD II oraz pobieranie faktur zakupu to 06c. Przed pierwszą produkcyjną wysyłką potrzebna jest próba na środowisku testowym z fikcyjnymi danymi (O-06b-1). Braki: BACKLOG O-06b-*.
