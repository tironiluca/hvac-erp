# Development

Run the API and the SPA locally, seed data, run the tests. The rules every change follows are in [CLAUDE.md](../CLAUDE.md#rules-of-thumb) and [ARCHITECTURE.md](ARCHITECTURE.md).

## Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js](https://nodejs.org/) 22.22+ or 24.15+, and npm
- A Supabase project (Postgres + Auth + Storage) — see [configuration.md](configuration.md)

## Backend

```bash
cd backend/src/HvacErp.Api
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=...;Database=...;Username=...;Password=..."
dotnet user-secrets set "Supabase:Url" "https://<project-ref>.supabase.co"
dotnet user-secrets set "Supabase:ServiceRoleKey" "<secret key, sb_secret_…>"
dotnet user-secrets set "Secrets:EncryptionKey" "<32+ random characters>"   # optional: to save ERP API keys
dotnet run
```

The API listens on `http://localhost:5299` (Swagger UI at `/swagger` in Development). In Development `Supabase:Url` may be an `http` address, such as a local Supabase's. To seed lookup data needed to exercise the UI (installers — eight crews — operators, product types, price lists, sample products), run:

## Seed data

```bash
dotnet run -- seed
```

For a large, interlinked demo dataset to exercise the UI at volume — ~130 clients, an expanded product catalogue, ~220 quotes across every status (with line items, extras, ducted systems and status history), ~160 repairs/revisions across all states, a dense installation calendar (whole-crew assignments plus a packed band of ~400 appointments spanning ±6 weeks around today, to fill the week/month views), and F-Gas records — run:

```bash
dotnet run -- seed-demo
```

`seed-demo --scale N` (1–20) multiplies clients, quotes, repairs, F-Gas records and the catalogue (numbered copies of each model) for a load test; `--scale 10` is the dataset of the performance budget below.

Both write to one tenant and its first store: the first tenant (the one the migrations create) unless `--tenant <id>` names another, e.g. `dotnet run -- seed --tenant 2` to give a new tenant its catalogue. Both are idempotent — safe to re-run against a partially-seeded database. `seed-demo` runs the lookup seed first, then skips itself if it has already run (every generated client's code is `DEMO####`; remove them with `DELETE FROM clients WHERE code LIKE 'DEMO%'`, dropping the `appointments` rows that name their quotes first).

## Frontend

```bash
cd frontend
npm install
ng serve
```

Serves on `http://localhost:4200` using `frontend/src/environments/environment.development.ts`, which points `apiUrl` at the local API and already holds the shared dev Supabase project's URL and publishable (anon) key. That key is public by design, so it is only safe once row-level security is on: apply the `EnableRowLevelSecurity` migration to every database the key can reach.

## Testing

```bash
# Backend: unit + API tests (in-memory DB, test auth scheme — no external services needed)
dotnet test backend/HvacErp.sln

# Optional integration tests, skipped unless pointed at real servers (CI provides both):
#   POSTGRES_TEST_CONNECTION="Host=localhost;Username=postgres;Password=postgres"  (applies every migration to a scratch DB)
#   REDIS_TEST_CONNECTION="localhost:6379"                                        (Redis presence store)

# Migration drift: fails when the EF model changed without a migration
cd backend && dotnet tool restore && dotnet tool run dotnet-ef migrations has-pending-model-changes \
  --project src/HvacErp.Infrastructure --startup-project src/HvacErp.Api

# Frontend unit tests (Vitest)
cd frontend && npx ng test --watch=false

# Translations: every key, placeholder and language name in every language file
cd frontend && npm run check:i18n

# The SPA's API types are those of backend/openapi.json (see "API types" below)
cd frontend && npm run check:api

# End-to-end smoke suite: real API and Postgres, Chromium (see "End-to-end suite" below)
cd frontend && npm run e2e

# Screenshots of the key screens against the committed ones (see "Screenshot tests" below)
cd frontend && npm run visual

# An upgrade from the previous release, on a local Postgres (see "Release-upgrade test" below)
node backend/tests/upgrade/release-upgrade.mjs

# Accessible names in templates (icon buttons, toggles, spinners, images)
cd frontend && npm run check:a11y

# Accessibility audit (axe-core, WCAG 2.1 AA) of the main screens, with `npm start` running;
# the API is stubbed. Needs Playwright's Chromium (`npx playwright install chromium`)
cd frontend && node scripts/a11y-audit.mjs [--dark] [--phone]

# The screenshots in docs/screenshots/, from invented data with the API stubbed, with `npm start` running
cd frontend && node scripts/screenshots.mjs [--out ../docs/screenshots]
```

## API types

The SPA does not write the API's types a second time. `backend/openapi.json` is the API's OpenAPI
document, committed; `frontend/src/app/core/api/schema.ts` is generated from it with
[openapi-typescript](https://openapi-ts.dev), and the names the SPA uses (`Client`, `QuoteDetail`…,
in `core/models/`) are aliases of those types. After a change to a DTO, a request, a route or their
XML docs, write both files again and commit them:

```bash
cd backend/src/HvacErp.Api && dotnet run -- openapi ../../openapi.json   # needs no database or secrets
cd frontend && npm run generate:api
```

The compiler then points at every place in the SPA, demo and specs that the change breaks.

- **`null` and optional** follow the C# type. A response carries every property, so a nullable one is
  `string | null`, never absent. In a request, what is nullable or has a default may be left out.
- **Lookup codes** are plain text in the document. Where the SPA knows the values, `Narrow` replaces
  that property with a union of literals (`Narrow<ApiSchemas['RepairListItemDto'], { status: RepairStatus }>`)
  and refuses a property or a type the API does not have.
- **List filters** come from the endpoint: `ApiQuery<'/api/clients'>`.
- **Specs** build rows with `src/app/testing/api-fixtures.ts`, so a new field is added in one place.

CI fails when either file is stale: `ApiDocumentTests` compares the first with the running API, and
`npm run check:api` the second with the first. The API reference on the project site is made from the
same document.

## End-to-end suite

`frontend/e2e/smoke.spec.ts` follows one sale through every layer in Chromium: sign in, add a client,
create a quote in the wizard, generate its PDF, confirm it, schedule the installation and drag it to
another day, then make the work order on a phone. CI runs it on every pull request.

```bash
cd frontend
npx playwright install chromium   # once
npm run e2e                       # starts everything itself; -- --ui to watch and step through
```

It runs the real API on a real Postgres, in a database of its own (`hvac_e2e`, created and seeded on
the first run; another server: `E2E_POSTGRES_CONNECTION`), and the SPA's `e2e` build, on ports 5399
and 4300. Only Supabase is replaced: `e2e/supabase-stub.mjs` signs one user in and keeps the generated
files in memory. Servers already listening on those ports are used as they are, which makes writing a
test quicker; stop them after changing the API.

Keep it short: it proves that the layers fit together. A rule or a corner case belongs in the
Application, API or component tests.

## Screenshot tests

`frontend/visual/screens.spec.ts` opens the key screens and compares each with its picture in
`frontend/visual/baseline/`: on a desktop and a phone, light and dark, in English and Italian. It catches what the
other tests cannot see: a lost margin, a cut-off label, a colour that is wrong in the dark theme. CI's *Screenshots* job
runs it on every change.

```bash
cd frontend
npx playwright install chromium       # once
npm run visual                        # about half a minute; no backend needed
npx playwright show-report visual-report
npm run visual -- --update-snapshots  # the new look is meant: take the pictures that differ again
```

The app is the [try-it demo](demo.md)'s build, so all data is invented. It reads `visual/data.json`, a copy of
the demo's data, and the clock starts when that was recorded. Recording the demo again therefore changes no picture. When
a screen needs a field the copy lacks, run `cp demo/data.json visual/data.json` and take the pictures again.

**When the job fails**, open the `visual-report` artifact of the run: it shows the expected picture, the new one and
the difference. Either it is a mistake, or the change is meant and its pictures belong in the same pull request. Whoever
changes a screen updates its pictures; the reviewer looks at them in the pull request, where GitHub shows
both side by side. Do not update them just to get a green check.

**The pictures are taken on Linux.** macOS and Windows draw letters differently, so there `npm run visual` only checks that
the screens open. Take the pictures from the `visual-baseline` artifact of the failed run instead: it replaces
`frontend/visual/baseline/`. A new Playwright version can bring a browser that draws slightly differently, and then
its pull request needs new pictures too.

Add a screen when it is one people use every day, with the few looks that say something about it. The rest is for
component tests and `scripts/a11y-audit.mjs`.

## Release-upgrade test

`backend/tests/upgrade/release-upgrade.mjs` upgrades a deployment that is in use, on a Postgres of its own:

1. The previous release, built from its tag or commit, makes a database and fills it: two companies with the demo's data, and in each a client, a quote, an installation and a repair saved through its API.
2. This checkout's `migrate` command upgrades the database while the previous release is still running, and is run a second time.
3. Every row is compared with what it was, and the schema with that of a new installation.
4. The previous release has to answer every read as it did before, and to save the same jobs. Then this checkout's API starts next to it, and each reads what the other saved.
5. Each company sees its own data only, through both APIs and through the row-level-security policies.

```bash
node backend/tests/upgrade/release-upgrade.mjs                       # from the newest dated release; about a minute
node backend/tests/upgrade/release-upgrade.mjs --from origin/main    # from what main deploys now
```

CI runs it on every change from the newest dated release (the last `v*` tag), which is what other installations upgrade from. A pull request that adds a migration is also tested from `main`, which is what the live deployment upgrades from. Both have to pass, so what a dated release still uses can only be dropped once a newer dated release no longer does.

It needs a Postgres on the same machine (`postgres` / `postgres`, or `PGUSER` and `PGPASSWORD`) and refuses any other host, because it creates databases and roles. The data is invented, and it deletes its databases at the end (`--keep` leaves them for a look). It listens on ports 5410 to 5412.

A migration that means to change existing rows is named in `MEANT_TO_CHANGE` at the top of the script, with the column and the reason. Keep `sell()` to what both releases accept.

## Guard-rail tests

- `AuthorizationMatrixTests` fails when a mutating endpoint ships without a role policy.
- `ApiDocumentTests` fails when `backend/openapi.json` is not the API's current document, and
  `npm run check:api` (CI) when the SPA's types are not generated from it (see [API types](#api-types)).
- `XmlDocumentationCoverageTests` fails when a public type or method has no `<summary>`.
- `RowLevelSecurityCoverageTests` fails when a table exists without RLS.
- `npm run check:i18n` (CI) fails when a language file lacks a key `en.json` has, carries one it
  does not, or changes a `{{ placeholder }}`; `PdfLanguageTests` fails when a PDF language lacks a
  caption or a default heading English has.
- `npm run check:a11y` (CI) fails when an icon-only button or toggle, a spinner or progress bar has no `aria-label`, or an image has no `alt` (see [Accessibility](features.md#accessibility)).
- `TenancyCoverageTests` fails when a tenant-owned table, or a reference between two of them, is missing from a migration's lists — and so from its tenant key, composite foreign key or policies.
- `LoadBudgetPostgresTests` (with `POSTGRES_TEST_CONNECTION`) is the **performance budget**: it seeds `seed-demo --scale 10` (about 1 300 clients, 2 200 quotes, 1 600 repairs, 1 200 installations, 500 catalogue units) and fails when a list's first page, a filtered or searched page, the product picker or the toolbar search takes more than 300 ms (median of five runs after a warm-up). Each takes 2–6 ms on CI's Postgres today; the timings are in the test output.
- `MultiTenancyPostgresTests` (with `POSTGRES_TEST_CONNECTION`) runs the row-level-security policies as the Data API would, as members of different tenants and stores, and checks the data move and rollback of the migration.

## Repository layout

```
backend/                         .NET 10 solution (HvacErp.sln)
  src/HvacErp.Api
  src/HvacErp.Application
  src/HvacErp.Domain
  src/HvacErp.Infrastructure
  tests/HvacErp.Application.Tests   xUnit: pricing, numbering, workflows, validators, tenant isolation, Postgres integration
  tests/HvacErp.Api.Tests           xUnit + WebApplicationFactory: role matrix, tenancy over HTTP, health, presence, doc coverage
  tests/upgrade/release-upgrade.mjs  CI: upgrades a filled database from the previous release
  dotnet-tools.json              pins dotnet-ef (run `dotnet tool restore`)
frontend/                        Angular 22 app (see frontend/README.md)
.github/workflows/ci.yml         CI: build, tests, migration drift, Docker image, Angular build + tests, docs checks
.github/workflows/security.yml   NuGet / npm advisories and a gitleaks secret scan (also weekly)
.github/workflows/release.yml    after CI on main: the newest dated CHANGELOG section becomes a GitHub release
.github/workflows/codeql.yml     CodeQL static analysis of the C#, the TypeScript and the workflows (also weekly)
.github/workflows/branch-name.yml  a pull request's branch is named type/short-description (CONTRIBUTING.md)
.github/workflows/labeler.yml    path labels on pull requests (rules in .github/labeler.yml)
.github/workflows/welcome.yml    a welcome comment on someone's first issue or pull request
.github/workflows/pr-intake.yml  starts labeler.yml and welcome.yml for a pull request (no permissions, passes no files)
.github/workflows/pages.yml      the project site on GitHub Pages: docs/site/, the roadmap dashboard, the API reference, the demo
.github/workflows/scorecard.yml  OpenSSF Scorecard (the README badge; also weekly)
.github/pull_request_template.md the layout of every pull request (see CLAUDE.md, Pull requests)
.github/scripts/check-links.mjs  CI: every relative link and #anchor in the Markdown files resolves
docs/dashboard/                  roadmap dashboard, generated from docs/ROADMAP.md (build.mjs)
.github/ISSUE_TEMPLATE/          the bug report and feature request forms
.github/dependabot.yml           weekly, grouped dependency updates (NuGet, npm, GitHub Actions, Docker base images)
docs/site/                       the project site's landing page (published by pages.yml)
docs/*.md                        the documentation (index: docs/README.md)
render.yaml                      Render Blueprint for the API (the README's Deploy to Render button)
docs/screenshots/                the screenshots in the docs, from invented data (frontend/scripts/screenshots.mjs)
CONTRIBUTING.md, SECURITY.md, CHANGELOG.md  workflow, vulnerability reporting, what changed
CODE_OF_CONDUCT.md, SUPPORT.md   how we treat each other, where to ask
frontend/scripts/write-env.mjs   writes the SPA's deployment settings from HVAC_* env vars at build time
frontend/src/app/demo/           the try-it demo's in-browser API (the `demo` build only); its data in frontend/demo/
```
