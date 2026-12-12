# Biuro rachunkowe (etap 38, ADR-063)

Moduł dla małego biura rachunkowego obsługującego wiele jednoosobowych firm.

## Pojęcia
- **Biuro** — byt nad firmami; członkowie: `wlasciciel`, `operator`, `asystent`; **grupy** członków (role per grupa).
- **Powiązanie** — zgoda obu stron na dostęp biura do firmy. Zaproszenie od klienta (`POST /api/v1/dostep-biura/powiazania`) albo prośba biura (`POST /api/v1/biuro/{id}/powiazania`); druga strona akceptuje (`/akceptuj` albo `/zatwierdz` + sufit ról). Odwołanie przez dowolną stronę działa natychmiast.
- **Macierz dostępu** — `PUT /api/v1/biuro/{id}/klienci/{tenantId}/dostep`: grupa/osoba → rola firmy (w granicach sufitu ustalonego przez klienta; rola Owner nigdy).
- **Przełączenie** — `POST /api/v1/biuro/{id}/klienci/{tenantId}/przelacz` (BFF: `/bff/biuro/...`) zwraca token zawężony do firmy; uprawnienia wyliczane przy każdym żądaniu.
- **Klient zewnętrzny** — rola `Klient` (odczyt) nadawana przez `POST /api/v1/klienci-firmy/zaproszenia`.
- **Dziennik dostępu biura** — `GET /api/v1/dostep-biura/dziennik` (Owner firmy).
- **Dashboard** — `GET /api/v1/biuro/{id}/klienci`: terminy kalendarza, status importów, nieprzeczytane powiadomienia na klienta.

## Bezpieczeństwo
Zob. ADR-063 i docs/THREAT-MODEL.md (B-1…B-8). Skrót: dostęp pochodny bez cache, MFA, step-up, RLS po członkostwie, trigger zgód, audyt `OfficeOperator`.

## Test izolacji
`tests/MojeKpir.Api.IntegrationTests/BiuroTests.cs`, `tests/MojeKpir.Security.Tests/BiuroIsolationScenarios.cs`, `tests/MojeKpir.Infrastructure.IntegrationTests/BiuroRlsTests.cs`.
