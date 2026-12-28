# MojeKPiR

**English** | [Polski](README.pl.md)

A self-hosted accounting system for sole traders in Poland: invoices, the tax ledger (KPiR), VAT, income tax, social insurance (ZUS) and settlements. It supports many companies, so a small accounting office can use it too. Built with .NET 10, PostgreSQL and Angular.

> **Disclaimer:** MojeKPiR is a supporting tool and **does not replace a tax adviser or an accounting office**. Polish tax rules, file formats, rates and deadlines change often. The tax rules in the system have a source and a verification date, but the user is responsible for correct settlements and returns.

| Home and deadlines | Sales invoices |
|---|---|
| ![Home screen with upcoming deadlines](docs/img/start.png) | ![List of sales invoices](docs/img/faktury.png) |
| **VAT settlements** | **Receivables and payables** |
| ![VAT settlements by month](docs/img/vat.png) | ![List of receivables and payables](docs/img/rozrachunki.png) |

The screenshots show a demo company with fictional data. The interface is in Polish.

## Features

- **Sales and purchases:** VAT invoices, corrections, advance and pro forma invoices, foreign currencies with central bank (NBP) rates, recurring invoices, a product catalogue and purchase documents.
- **KSeF, the national e-invoicing system:** FA(3) files, sending, downloading purchases, offline modes and reconciliation. Off by default.
- **Accounting:** tax ledger with automatic posting, flat-rate tax (ryczałt), stocktaking, fixed assets, vehicles, JPK_PKPIR and JPK_ST files.
- **Taxes and contributions:** VAT records and settlements, JPK_V7, EU VAT summaries, income tax advances, a comparison of tax forms, and ZUS.
- **Money:** receivables and payables, payment reminders, bank statement import with payment matching, and transfer packages.
- **Many companies:** roles and permissions, MFA, API keys, accounting office mode and an audit log.
- **Customization without code changes:** custom fields, form layouts, buttons, reports, webhooks and plugins (separate DLLs).

## Technical highlights

The linked documents are in Polish.

| Problem | Solution | Details |
|---|---|---|
| One company's data must never leak to another | three layers: application permissions, EF Core filters, and PostgreSQL row-level security on a role without `BYPASSRLS` | [ADR-015](docs/adr/015-izolacja-tenantow-i-rls.md) |
| An event must not be lost after a database write | outbox and inbox, retries with growing delays, dead-letter queue | [ADR-008](docs/adr/008-outbox-inbox-kontrakty-zdarzen.md) |
| Changes to history must be detectable | append-only audit log with a SHA-256 hash chain for each company | [ADR-019](docs/adr/019-audyt-lancuch-hashy.md) |
| Tax rules change every year | tax rules stored as data with effective dates and sources | [ADR-021](docs/adr/021-reguly-podatkowe-jako-dane.md) |
| The architecture must stay consistent | layer dependency tests and analyzers that fail the build | [ADR-005](docs/adr/005-stos-testowy.md) |

All decisions: [`docs/adr/`](docs/adr/).

## How it was built

AI agents (Claude Code) wrote most of the code. The author set the requirements, scope and architecture rules, and made the decisions an agent could not make alone. The rules the agents followed are in [`CLAUDE.md`](CLAUDE.md), and open questions are in [`docs/BACKLOG.md`](docs/BACKLOG.md).

Automated checks guard correctness: 2272 backend tests (unit, integration on a real PostgreSQL, security and architecture) and 497 frontend tests. All passed on 2026-12-28; 2 backend tests are skipped.

## Status

In active development. The basic workflow of a sole trader works on demo data, but no tax adviser has checked the settlements, and sending to KSeF has not been tried in its test environment yet. **Do not use it for real settlements.**

Planned: JPK_EWP, sending JPK files, performance measurements and tuning. Details: [`docs/PROGRESS.md`](docs/PROGRESS.md) and [`docs/PLAN.md`](docs/PLAN.md).

## Stack

- **Backend:** .NET 10, ASP.NET Core Minimal API, Clean Architecture, DDD, CQRS
- **Database:** PostgreSQL 17 with EF Core and row-level security
- **Frontend:** Angular 22 and TypeScript in `web/`, with an API client generated from OpenAPI
- **Local environment:** Docker Compose with S3 storage (SeaweedFS) and a mail catcher (Mailpit)

## Running it

You need Docker with `docker compose` v2.

```bash
git clone https://github.com/albertbrozyna/ProjektMojeKPIR.git
cd ProjektMojeKPIR
scripts/bootstrap.sh          # creates .env with random secrets
docker compose up -d --build
curl http://127.0.0.1:8080/health/live   # 200 means the API is running
```

Load a fictional company with invoices, costs and payments:

```bash
docker compose run --rm -e Security__RequireMfaForPrivilegedRoles=false api seed-demo
```

| Service | Address |
|---|---|
| API | http://127.0.0.1:8080 |
| PostgreSQL | `127.0.0.1:5432`, database `mojekpir` |
| S3 storage | http://127.0.0.1:8333 |
| Mailpit | http://127.0.0.1:8025 |

Stop everything with `docker compose down`; add `-v` to delete the data too.

To build and test without containers, install the .NET SDK from `global.json` and run `dotnet build` and `dotnet test`. Integration tests need PostgreSQL and the `MOJEKPIR_TEST_PG` variable. First login, demo mode and test setup are described in the [quick start](docs/QUICKSTART.md) (in Polish).

## Documentation

The documentation is in Polish. Good starting points:

- [Architecture](docs/ARCHITECTURE.md): C4 diagrams, layers and modules
- [Threat model](docs/THREAT-MODEL.md): STRIDE analysis
- [Operations](docs/OPERATIONS.md): configuration, migrations, backups and key rotation
- [Glossary](docs/GLOSSARY.md): Polish accounting terms in English
- [Contributing](CONTRIBUTING.md) and [code of conduct](CODE_OF_CONDUCT.md)

The full list is in the [Polish README](README.pl.md#dokumentacja).

Report security vulnerabilities privately, as described in [`SECURITY.md`](SECURITY.md), not in public issues.

## License

[PolyForm Small Business 1.0.0](LICENSE): free for individuals and for companies with fewer than 100 people and less than 1 million USD in yearly revenue (adjusted for inflation; see the license text). Larger companies need a separate commercial license from the owner. The project is **source-available, not open source** as defined by the OSI.
