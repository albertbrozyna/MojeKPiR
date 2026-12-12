# Szybki start

Cel: uruchomić MojeKPiR lokalnie jedną komendą i zalogować się. Projekt jest we wczesnej fazie (patrz `README.md`, „Status”) — **nie używaj go do prawdziwych rozliczeń**.

## Wymagania

- Docker z `docker compose` v2.
- Do budowy bez kontenerów: .NET SDK z `global.json` i Node 22 (frontend `web/`).

## Uruchomienie

```bash
git clone https://github.com/albertbrozyna/MojeKPiR.git
cd MojeKPiR
cp .env.example .env        # zmień wszystkie hasła i klucze; .env nie trafia do repozytorium
docker compose up -d --build
curl http://127.0.0.1:8080/health/live   # 200 = API działa
```

Aplikacja (API + interfejs) jest pod `http://127.0.0.1:8080`. Poczta wysyłana lokalnie (potwierdzenie rejestracji, reset hasła) trafia do Mailpit: `http://127.0.0.1:8025`.

## Pierwsze kroki

1. Zarejestruj konto i potwierdź adres e-mail linkiem z Mailpit.
2. Zaloguj się, utwórz firmę (wymagany poprawny NIP; do prób użyj danych syntetycznych).
3. Dodaj kontrahenta, przejrzyj ustawienia firmy i numerację dokumentów.
4. W **Ustawienia → Przyciski i akcje** dostosuj przyciski (kolejność, etykiety, ikony, ukrywanie).

## Webhooki akcji własnych (opcjonalnie)

Akcje własne mogą wywoływać podpisany webhook HTTPS. Domyślnie są **wyłączone**: operator instancji musi wskazać dozwolony host w `.env` (i zrestartować API):

```
AKCJE_WEBHOOK_HOST=hooks.twoja-domena.pl
```

(`*.domena` dopuszcza poddomeny, `*` — dowolny host publiczny). Adresy prywatne, lokalne i literały IP są zawsze blokowane. Szczegóły i format podpisu: [ADR-047](adr/047-dostosowanie-akcji-i-akcje-wlasne.md).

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
