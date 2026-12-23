# HVAC ERP

**Open-source management portal for HVAC installers: quotes, repairs, installations and F-Gas, for many companies on one installation.**

[![CI](https://github.com/tironiluca/hvac-erp/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/tironiluca/hvac-erp/actions/workflows/ci.yml)
[![Security](https://github.com/tironiluca/hvac-erp/actions/workflows/security.yml/badge.svg?branch=main)](https://github.com/tironiluca/hvac-erp/actions/workflows/security.yml)
[![Release](https://img.shields.io/github/v/release/tironiluca/hvac-erp?sort=date&display_name=release)](https://github.com/tironiluca/hvac-erp/releases)
[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/tironiluca/hvac-erp/badge)](https://scorecard.dev/viewer/?uri=github.com/tironiluca/hvac-erp)
[![MIT license](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

HVAC ERP covers the daily work of an installer: a client registry, quotes priced by a pricing
engine, repairs and yearly revisions, a real-time calendar for crews, F-Gas records
and generated PDFs, with confirmed orders sent to the company's main ERP. One installation serves
several companies, each with its own stores, and the database keeps them apart. Names, colours,
logos and hosts are configuration and data, never code.

**[Website](https://tironiluca.github.io/hvac-erp/)** · **[Try interactive demo](https://tironiluca.github.io/hvac-erp/demo/)** ·
[Get started](#quick-start) · [Documentation](docs/README.md) · [API reference](https://tironiluca.github.io/hvac-erp/api/) ·
[Roadmap](docs/ROADMAP.md) · [Contribute](CONTRIBUTING.md)

![The calendar: crews as rows, days as columns, installations in morning, afternoon and full-day bands with the repair visits below](docs/screenshots/installation-calendar.png)

*Actual application UI with invented demo data. More in the [screenshot gallery](docs/features.md#screenshots).*

## What you can do

| Area | Features |
| --- | --- |
| Quotes | Catalogue units, price lists with discount ladders, ducted systems, extras, VAT and [incentive schemes](docs/features.md#incentive-schemes); a live price preview; PDF |
| Repairs and revisions | Status workflow with history, service items, urgent flags, bulk status changes, work-order PDFs |
| Calendar | Installations, repair visits and reserved time, crews × days in morning, afternoon and full-day bands; drag to reschedule, a warning before a double booking or a day off, how far each job is, live for every viewer ([details](docs/features.md#calendar)) |
| Clients and lists | Global search (`Ctrl+K`), server-side paging and filters, saved views, column chooser, CSV / Excel export, bulk actions, phone layout ([details](docs/features.md#lists)) |
| Companies and access | Tenants and stores, roles per company (Admin, Sales, Warehouse), row-level security, two-step sign-in, audit log ([details](docs/tenancy-and-access.md)) |
| Integration | Confirmed orders to the company's ERP through an outbox with retries and status read-back ([details](docs/erp-integration.md)) |
| White-label | Colours, logos, titles and PDF texts edited in the app; UI in English and Italian ([details](docs/configuration.md#company-identity)) |

Read the [feature reference](docs/features.md) for each screen.

## Quick start

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download), [Node.js](https://nodejs.org/) 22.22+
or 24.15+, and a [Supabase](https://supabase.com/) project (Postgres, Auth, Storage).

```bash
git clone https://github.com/tironiluca/hvac-erp.git && cd hvac-erp

# API: set the connection string and Supabase keys first (docs/development.md#backend)
cd backend/src/HvacErp.Api
dotnet run -- migrate      # create the schema
dotnet run -- seed-demo    # optional: a large, invented demo dataset
dotnet run                 # http://localhost:5299, Swagger at /swagger

# SPA, in another terminal
cd frontend && npm install && npm start    # http://localhost:4200
```

[Development](docs/development.md) has the secrets to set and the tests; the first sign-in with
`Bootstrap:AdminEmail` becomes the administrator ([configuration](docs/configuration.md#settings)).
To bring clients, a catalogue and open quotes and repairs from another system, see [importing](docs/import.md).

### Deploy your own

1. Create a Supabase project with a private `documents` and a public `public-assets` bucket.
2. Deploy the API: [![Deploy to Render](https://render.com/images/deploy-to-render-button.svg)](https://render.com/deploy?repo=https://github.com/tironiluca/hvac-erp)
   or run `ghcr.io/tironiluca/hvac-erp-api:<version>` on any Docker host.
3. Build the SPA from `frontend/` with its `HVAC_*` settings and put it on any static host.

**[Deploy your own](docs/deploy-your-own.md)** walks through each step, from the Supabase project to the
first quote. [Deployment](docs/deployment.md) covers migrations, monitoring and scaling;
[configuration](docs/configuration.md) lists every setting.

## Learn and contribute

- [Concepts](docs/concepts.md) — roles, the life of a quote, a worked price, a glossary. Start here if you are new.
- [Troubleshooting](docs/troubleshooting.md) — from what you see to the fix.
- [Documentation index](docs/README.md) — features, tenancy, ERP integration, configuration, deployment.
- [Architecture and conventions](docs/ARCHITECTURE.md) — the rules every change follows.
- [Roadmap](docs/ROADMAP.md) ([dashboard](https://tironiluca.github.io/hvac-erp/roadmap/)) — what is planned and what is undecided.
- [Contribution guide](CONTRIBUTING.md) — workflow, tests and the [rules of thumb](CLAUDE.md#rules-of-thumb).
- [Changelog](CHANGELOG.md) · [Support](SUPPORT.md) · [Code of conduct](CODE_OF_CONDUCT.md)

Questions go to [Discussions](https://github.com/tironiluca/hvac-erp/discussions); bugs and ideas to
[issues](https://github.com/tironiluca/hvac-erp/issues/new/choose). Report vulnerabilities privately
as described in [SECURITY.md](SECURITY.md).

## Technology

.NET 10 (ASP.NET Core, EF Core on Npgsql, SignalR, QuestPDF), Angular 22 with Angular Material 3 and
Transloco, Supabase (Postgres with row-level security, Auth, Storage). CI runs about 1,200 backend tests
with live Postgres and Redis, an upgrade from the previous release, a migration safety check, Vitest,
screenshots of the key screens, translation and accessibility checks, CodeQL, dependency advisories and a secret scan.

## License

[MIT](LICENSE). Contributions are welcome.
