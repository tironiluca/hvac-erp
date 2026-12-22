# HVAC ERP — Documentation

HVAC ERP is an open-source management portal for HVAC installers: clients, priced quotes, repairs
and revisions, a real-time installation calendar, F-Gas records and generated PDFs, for several
companies on one installation. This folder holds the topic docs behind the root
[README](../README.md) quick start.

| Doc | Covers |
|---|---|
| [concepts.md](concepts.md) | The ideas and the words: roles, how a sale moves from quote to installation, a worked price with incentives, a glossary |
| [features.md](features.md) | Every screen and what it does: quotes and incentive schemes, the calendar, lists, search, settings, documents, audit log, accessibility |
| [tenancy-and-access.md](tenancy-and-access.md) | Companies (tenants), stores and members, roles, sign-in and two-step sign-in, the authorization matrix |
| [erp-integration.md](erp-integration.md) | Sending confirmed quotes to a company's main ERP: connection, outbox and retries, status read-back, the mock ERP |
| [configuration.md](configuration.md) | Every setting of the API and the SPA, company identity as data, languages |
| [development.md](development.md) | Running the API and SPA locally, seed data, tests and guard rails, repository layout |
| [import.md](import.md) | Importing clients, the catalogue and open quotes and repairs from a previous system's CSV |
| [deploy-your-own.md](deploy-your-own.md) | Step by step from nothing to a first quote: Supabase, the API on Render, the SPA on a static host, the first administrator, a checklist |
| [deployment.md](deployment.md) | Supabase, the API on Render or any Docker host, the SPA on any static host, migrations, observability, scale-out, CI |
| [troubleshooting.md](troubleshooting.md) | What you see, why, and how to fix it: sign-in, missing rows, slow starts, invitations, documents |
| [demo.md](demo.md) | The try-it demo on GitHub Pages: how it works and how to record its data again |
| [ARCHITECTURE.md](ARCHITECTURE.md) | The rules every change follows (tenancy, RLS, dates, lookups, migrations) and the data-model decisions |
| [ROADMAP.md](ROADMAP.md) | Status, plans and open questions; as a [dashboard](dashboard/index.html) |

## At a glance

```
Angular SPA (static host)  ──HTTPS──►  .NET API (Docker)  ──────►  Supabase Postgres
        │                                                              │
        └──────────────────────HTTPS (Auth + Storage)──────────────────┘
```

- **Frontend** (`frontend/`) — Angular 22, standalone components, Angular Material 3,
  [Transloco](https://jsverse.gitbook.io/transloco) i18n (English and Italian). It talks to the API
  for business data and to Supabase for sign-in. See [frontend/README.md](../frontend/README.md).
- **Backend** (`backend/`) — .NET 10, Clean Architecture in four projects: `HvacErp.Domain`
  (entities), `HvacErp.Application` (DTOs, services, pricing, workflows), `HvacErp.Infrastructure`
  (EF Core on Postgres, Supabase Storage, QuestPDF, ERP connectors) and `HvacErp.Api` (controllers,
  JWT auth, role policies, SignalR, health checks).
- **Supabase** — Postgres with row-level security, Auth, and Storage: a private bucket for documents
  and a public one for branding images.
