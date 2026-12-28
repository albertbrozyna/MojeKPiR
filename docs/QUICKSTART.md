# Szybki start

Cel: uruchomić MojeKPiR lokalnie jedną komendą i zalogować się. Projekt jest w aktywnym rozwoju (patrz `README.md`, „Status”) — **nie używaj go do prawdziwych rozliczeń**.

## Wymagania

- Docker z `docker compose` v2.
- Do budowy bez kontenerów: .NET SDK z `global.json` i Node 22 (frontend `web/`).

## Uruchomienie

```bash
git clone https://github.com/albertbrozyna/ProjektMojeKPIR.git
cd ProjektMojeKPIR
scripts/bootstrap.sh --up   # generuje .env z losowymi sekretami (chmod 600, poza gitem) i uruchamia stack
# Ręcznie: cp .env.example .env (zmień wszystkie hasła i klucze), potem: docker compose up -d --build
curl http://localhost:8080/health/live   # 200 = API działa
```

Aplikacja (API + interfejs) jest pod `http://localhost:8080`. Poczta wysyłana lokalnie (potwierdzenie rejestracji, reset hasła) trafia do Mailpit: `http://localhost:8025`.

> Używaj `localhost`, nie `127.0.0.1`: ciasteczko sesji `__Host-` przeglądarka zapisuje przez HTTP tylko dla `localhost`. Compose ustawia `Security__TreatRequestsAsHttps` (tylko poza Production), bo bez TLS antiforgery zwracałoby 500.

## Pierwsze kroki

1. Zarejestruj konto i potwierdź adres e-mail linkiem z Mailpit.
2. Zaloguj się, utwórz firmę (wymagany poprawny NIP; do prób użyj danych syntetycznych).
3. Dodaj kontrahenta, przejrzyj ustawienia firmy i numerację dokumentów.
4. W **Ustawienia → Przyciski i akcje** dostosuj przyciski (kolejność, etykiety, ikony, ukrywanie) i dodaj akcje własne (webhook; sekret podpisu widać tylko raz).
5. Na karcie kontrahenta dodaj załącznik (PDF, JPEG, PNG, tekst; przeciągnij plik albo wybierz).

## Tryb demo (dane fikcyjne)

Dane demo pozwalają obejrzeć aplikację bez własnych danych. Powstaje jedna firma `[DEMO] Przykładowa Firma (dane fikcyjne)`:
8 fikcyjnych kontrahentów (NIP-y z poprawną sumą kontrolną i prefiksem `000`, który nie jest przydzielany; nazwy z `[DEMO]`), pola własne kontrahenta
(klasa, limit kredytowy, data umowy, opiekun), faktury, zakupy i zapłaty z ostatnich sześciu miesięcy, samochód, dwa załączniki generowane w kodzie, przykładowe dostosowanie przycisku i działający raport „Lista kontrahentów”.

```bash
# Środowisko Development (domyślne w compose), jednorazowo po migracjach:
docker compose run --rm -e Security__RequireMfaForPrivilegedRoles=false api seed-demo
# albo przy każdym starcie instancji: Demo__Enabled=true (tak samo z Security__RequireMfaForPrivilegedRoles=false)
```

Polecenie wypisuje **jednorazowo** konto i hasło demo (`wlasciciel@demo.mojekpir.example`, hasło losowe albo z `Demo__OwnerPassword`) — to konto
służy wyłącznie do demonstracji; hasła nie da się odczytać ponownie (przy utracie: `docker compose down -v`).

Zasady bezpieczeństwa: polecenie jest idempotentne (drugie uruchomienie nic nie zmienia), **odmawia** w środowisku `Production` (chyba że `Demo__AllowInProduction=true`)
oraz gdy w bazie jest jakiekolwiek konto spoza demo. Własne dane demo dodaje się klasą `IDemoDataContributor` (jeden plik na moduł/plugin) — patrz `docs/EXTENDING.md`
i ADR-054. Przerwane wgranie wymaga czystej bazy.

## Webhooki akcji własnych (opcjonalnie)

Akcje własne mogą wywoływać podpisany webhook HTTPS. Domyślnie są **wyłączone**: operator instancji musi wskazać dozwolony host w `.env` (i zrestartować API):

```
AKCJE_WEBHOOK_HOST=hooks.twoja-domena.pl
```

(`*.domena` dopuszcza poddomeny, `*` — dowolny host publiczny). Adresy prywatne, lokalne i literały IP są zawsze blokowane. Szczegóły i format podpisu: [ADR-047](adr/047-dostosowanie-akcji-i-akcje-wlasne.md).

## Załączniki i pluginy (wolumeny i konfiguracja)

- **Załączniki** (ADR-049): zaszyfrowane pliki trafiają do wolumenu `api-files` (`Zalaczniki__Katalog=/data/zalaczniki`). Limit rozmiaru: `ZALACZNIKI_MAKS_BAJTOW` w `.env` (domyślnie 10 MiB). Kopia zapasowa musi obejmować `api-files` **oraz** `api-keys` (KEK) — bez KEK pliki są nie do odczytania. Skaner antywirusowy jest domyślnie wyłączony (`Zalaczniki__Skaner__Typ=none`); panel pokazuje wtedy ostrzeżenie „Nieprzeskanowany”.
- **Pluginy** (docs/EXTENDING.md): wrzuć katalog `plugins/<id>/` (DLL + `plugin.json`) do `./plugins` (montowany tylko do odczytu) i wpisz `PLUGINS_ALLOWED=<id>` w `.env`; domyślnie nie jest ładowany żaden plugin. Zmiana wymaga `docker compose restart api`.
- **Webhooki**: `AKCJE_WEBHOOK_HOST` (poniżej); akcje własne konfiguruje się w **Ustawienia → Przyciski i akcje**.

## Zatrzymanie i sprzątanie

```bash
docker compose down        # zatrzymanie
docker compose down -v     # także usunięcie danych (baza, magazyn)
```

## Budowa i testy bez kontenerów

```bash
dotnet tool restore
dotnet build -v q --nologo
export MOJEKPIR_TEST_PG="Host=localhost;Username=postgres;Password=postgres"
dotnet test --nologo
cd web && npm ci && npm test
```

## Licencja

PolyForm Small Business 1.0.0 — bezpłatnie dla małych firm i osób prywatnych (patrz `LICENSE`, [ADR-048](adr/048-licencja-projektu.md)).
