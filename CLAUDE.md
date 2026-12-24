# Working on HVAC ERP

Company-agnostic ERP for HVAC installers: .NET 10 API (Clean Architecture) + Angular 22 SPA on
Supabase (Postgres, Auth, Storage). This repository is the single place where the product is
developed; `main` is the default branch and deploys automatically.

## Read first

- [`docs/ROADMAP.md`](docs/ROADMAP.md) — status, plans and open questions. Resume from the first
  unchecked box; tick boxes and add notes there as work lands.
- [`docs/dashboard/index.html`](docs/dashboard/index.html) — the roadmap as a progress and gaps
  dashboard, generated from `ROADMAP.md`.
- [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md) — the rules every change follows (dates, lookup
  tables, RLS on every table, role policies, migrations, no customer identity…).
- [`docs/README.md`](docs/README.md) — the documentation index: what each feature does
  (`features.md`, `tenancy-and-access.md`, `erp-integration.md`), `configuration.md`,
  `development.md` (tests), `deployment.md`. The root `README.md` stays a short front page.

## Commands

```bash
# Backend (from backend/)
dotnet build HvacErp.sln
dotnet test HvacErp.sln
# Optional integration tests (CI runs them; skipped otherwise):
#   POSTGRES_TEST_CONNECTION="Host=localhost;Username=postgres;Password=postgres"
#   REDIS_TEST_CONNECTION="localhost:6379"
dotnet tool restore
dotnet tool run dotnet-ef migrations add <Name> --project src/HvacErp.Infrastructure --startup-project src/HvacErp.Api
dotnet tool run dotnet-ef migrations has-pending-model-changes --project src/HvacErp.Infrastructure --startup-project src/HvacErp.Api
# Run the API (from backend/src/HvacErp.Api; secrets via dotnet user-secrets, see docs/development.md)
dotnet run                 # http://localhost:5299, Swagger at /swagger
dotnet run -- seed         # lookup data
dotnet run -- seed-demo    # large demo dataset
dotnet run -- import clients clients.csv [--apply]   # legacy CSV import (docs/import.md); dry run without --apply
dotnet run -- openapi ../../openapi.json   # after a DTO or endpoint change, then npm run generate:api
dotnet run -- migrate      # apply pending EF migrations (--list: show only); the pre-deploy step

# Frontend (from frontend/)
npm install
npm start                  # http://localhost:4200
npx ng test --watch=false  # Vitest
npm run generate:api       # the SPA's API types from backend/openapi.json (check:api: up to date, CI)
npm run check:i18n         # every key in every language file (CI)
npm run e2e                # Playwright smoke suite: real API + Postgres, stand-in for Supabase (CI)
npm run visual             # screenshots of the key screens against visual/baseline (CI); a meant change: -- --update-snapshots
npm run check:a11y         # accessible names in templates (CI); node scripts/a11y-audit.mjs: axe over the screens
npm run build              # production build (needs the HVAC_* variables)
```

## Rules of thumb

- Never commit a customer's name, address, host, project id, key or data. Deployment specifics are
  environment variables and database rows.
- A new table: decide who owns it — a store (`IStoreOwned`), a tenant (`ITenantOwned`) or everyone —
  then migration + tenant reference, composite keys and RLS policies (`TenancySql`) + coverage test
  entries. Never filter or stamp `TenantId` / `StoreId` by hand: `AppDbContext` does both. See
  *Tenancy* in `docs/ARCHITECTURE.md`.
- A changed DTO, request or route: regenerate `backend/openapi.json` and the SPA's types (commands
  above); never write an API type by hand in `core/models/`. See *API types* in `docs/development.md`.
- A new mutating endpoint: a role policy, XML docs, an API test. Reach line tables through their
  parent so the store filter applies.
- A stored file: keep its path on the row, say `HasX` in the DTO, and issue a signed link from an
  endpoint that loads the owning record first. No document URLs in DTOs, logs or the database.
- A pricing change: Application tests plus the frontend preview (`quote-price-estimate.ts`) kept in
  step with `QuotePricingService`.
- Update the matching page under `docs/` (and the root README if its summary changes) and
  `docs/ROADMAP.md` in the same change when behaviour or status changes, then regenerate the
  dashboard: `node docs/dashboard/build.mjs` (CI's `--check` fails on a stale page).
  Add a line under *Unreleased* in [`CHANGELOG.md`](CHANGELOG.md), with what a deployment must do.
  Relative links and `#anchors` in Markdown must resolve (`node .github/scripts/check-links.mjs`).
- Migrations are applied by the deployment's pre-deploy `migrate` command (or by hand), not by CI;
  note in the commit when a deployment needs one. A migration must keep the previous release
  working: drops, renames and retypes take two releases (ARCHITECTURE.md, *Migrations*).

## Pull requests

- Name a branch `type/short-description` for what it does ([CONTRIBUTING.md](CONTRIBUTING.md#making-a-change)),
  also in place of a generated name such as `claude/…`, and before the pull request is opened: renaming the
  branch later closes it.
- Open them against `main` with the body laid out as
  [`.github/pull_request_template.md`](.github/pull_request_template.md) (GitHub pre-fills it in
  the browser; through the API, start the body from that file). Keep its headings, fill every
  section or write "n/a", and tick only what was actually run. When the layout needs to change,
  change the template in its own commit rather than improvising one PR at a time.
- The *Deployment* section lists every migration the PR adds; CI does not apply them.
- Merge only when every check is green: CI (backend, API image, frontend, roadmap dashboard,
  Markdown links) and Security (NuGet, npm, secrets). If `main` moved, merge it into the branch and
  run the checks again first.
- After the merge, when the PR changed `docs/ROADMAP.md`, update the owner's **"HVAC ERP roadmap
  dashboard"** artifact from the merged `main`: find it by that title (`list_artifacts`), then
  replace its `index.html` with `docs/dashboard/index.html` (`publish_files`, `base_version` from
  `get_artifact`, label `main <short sha>`). It is a copy of the generated page that CI cannot reach,
  so it goes stale unless the merging session does this. Without the artifact tools in the session,
  say so in the hand-off instead of skipping it silently.
