# Deployment

The API runs in Docker (Render or any container host), the SPA on any static host, and Supabase provides Postgres, Auth and Storage. The project site and the [try-it demo](demo.md) are published to GitHub Pages. Setting one up for the first time? Follow [Deploy your own](deploy-your-own.md); this page is the reference behind it.

## Reference setup

A reference setup (any equivalent host works):

- **Supabase** — Postgres, Auth and Storage. Create two buckets: a **private** one for documents (`documents`, or set `Supabase__StorageBucket`) and a **public** one for branding assets (`public-assets`, or set `Supabase__PublicBucket`).
  - *Auth → URL Configuration*: set **Site URL** to the SPA's origin (e.g. `https://<your-spa-host>`) and add `https://<your-spa-host>/auth/set-password` to **Redirect URLs** — invitations and password resets land there; a URL missing from the list makes Supabase send people to the Site URL instead. Add `http://localhost:4200/auth/set-password` too if local frontends use the same project.
  - *Upgrading a deployment whose documents bucket is public*: create the public bucket, deploy and apply the `PrivateDocumentStorage` migration, run `dotnet run -- move-branding-assets` once (from `backend/src/HvacErp.Api`, with the same settings as the API; it copies the branding images to the public bucket and relinks them, and can be re-run), then switch the documents bucket to private in the Supabase dashboard. The old public links keep working until that last step.
- **Render** (or any Docker host) — the API from [`backend/src/HvacErp.Api/Dockerfile`](../backend/src/HvacErp.Api/Dockerfile): Root Directory `backend`, Dockerfile Path `src/HvacErp.Api/Dockerfile` (the build context needs all 4 projects). It binds to the injected `$PORT` at container start. Pre-Deploy Command `dotnet HvacErp.Api.dll migrate`. Env vars: `ConnectionStrings__Postgres`, `Supabase__Url`, `Supabase__ServiceRoleKey`, `Cors__AllowedOrigins__0` (the SPA origin), optionally `Supabase__StorageBucket`, `Sentry__Dsn`, `Redis__ConnectionString`. Health-check path `/health/live`. The *Deploy to Render* button sets all this up from [`render.yaml`](../render.yaml); a release's image is also on `ghcr.io/tironiluca/hvac-erp-api` for other Docker hosts.
- **Any static host** — the SPA: from `frontend/`, `npm ci && npm run build` writes `dist/hvac-erp/browser`; serve it with every unknown path rewritten to `index.html` (client-side routes). Set the `HVAC_*` variables ([configuration.md](configuration.md#settings)) in the host's build settings, with `HVAC_REQUIRE_ENV=1` so a missing one fails the build; they are compiled in at build time, so changing one needs a rebuild.

## Migrations

Render deploys the API from the default branch itself. **Migrations** are applied by the API's own `migrate` command, before the new release takes traffic: set Render's **Pre-Deploy Command** to `dotnet HvacErp.Api.dll migrate` (Settings → Build & Deploy; it runs in the new image with the service's environment, and a failing migration stops the deploy). It prints what is applied and pending, applies the pending migrations under EF's lock, and warns when the database has a migration the release does not know (after a rollback). While nobody has signed in yet, it also gives the first company the defaults its quotes need (coded service items, extra types, incentive schemes, PDF templates; no sample data). Postgres 15 or later; use the session pooler or a direct connection, not the transaction pooler. Without a pre-deploy step — or to look first — run it by hand with the API's connection string; the CI summary flags every push that adds a migration:

```bash
cd backend/src/HvacErp.Api
ConnectionStrings__Postgres="<session-pooler connection string>" dotnet run -- migrate --list   # applied / pending only
ConnectionStrings__Postgres="<session-pooler connection string>" dotnet run -- migrate          # apply
```

Because migrations run before the code, a migration must keep the previous release working; drops, renames and retypes take two releases (see *Migrations deploy before the code* in [ARCHITECTURE.md](ARCHITECTURE.md)), and CI's *Migration safety* job flags them in pull requests.

## Observability

`GET /health/live` (process up; use it as the Render health-check path) and `GET /health` (database + Storage readiness, 503 when either is down), both anonymous. Each request gets an `X-Correlation-Id` (taken from the SPA's header or minted). It is echoed on the response, stamped on every log line via a logging scope, and returned as `correlationId` in error responses. Outside Development, logs are one JSON object per line. Errors go to Sentry on both the API and the SPA when a DSN is configured; nothing is sent otherwise, and no PII is included. With `OTEL_EXPORTER_OTLP_ENDPOINT` set, the API also sends OpenTelemetry **traces** (incoming requests except `/health`, outgoing HTTP, SQL statements without their values; query strings redacted) and **metrics** (requests, outgoing HTTP, .NET runtime, and its own: `hvac.jobs.runs` / `hvac.jobs.duration` by `job` and `outcome`, `hvac.erp.outbox.pending`, `hvac.erp.outbox.failed`, `hvac.erp.outbox.oldest_pending_age` in seconds, across every company) to any OTLP collector. Suggested alerts: `hvac.erp.outbox.failed` above 0; `hvac.erp.outbox.oldest_pending_age` above an hour while a connection is on; `hvac.jobs.runs{outcome="failure"}` rising for 15 minutes. The outbox is only queried while a collector reads it. Without a collector, **Settings → Deployment → Background jobs** shows whether each [background job](features.md#background-jobs) last worked, and why not.

## Scale-out

The calendar's SignalR fan-out and presence roster are in-process by default, which is exact for the single Render instance. Setting `Redis:ConnectionString` switches on the SignalR Redis backplane plus a Redis presence store, with heartbeats and crash expiry. Do this before running more than one API instance. Background jobs need nothing extra: each run is claimed with a row lock, so one instance runs a job while the others skip it.

## CI and automation

GitHub Actions (`.github/workflows/ci.yml`) runs on every PR and push to the default branch (`main`):
- backend build and tests, with Postgres and Redis service containers for the integration tests;
- an EF migration-drift check;
- a build of the Render Docker image;
- the Angular production build and Vitest.

A second workflow, `.github/workflows/security.yml`, runs on the same events and every Monday:
- **NuGet advisories** — `dotnet list package --vulnerable --include-transitive`; a high or critical advisory fails it.
- **npm advisories** — `frontend/scripts/audit-check.mjs` over `npm audit`: a high or critical advisory in a production dependency always fails it; one in build or test tooling fails it unless the package is in `frontend/audit-allowlist.json` with a reason and an `until` date (past that date, the entry itself fails the check).
- **Secret scan** — gitleaks (pinned, checksum-verified) over the whole git history; exceptions are single values in `.gitleaks.toml`. Locally: `gitleaks git --config .gitleaks.toml .`.

`.github/workflows/codeql.yml` runs GitHub's CodeQL over the API (built), the SPA and the workflows on the same events and every Wednesday; findings are listed under *Security → Code scanning* and annotated on the pull request that introduces them. Two small bots keep the tracker tidy: `labeler.yml` labels pull requests by the paths they touch (`backend`, `frontend`, `database`, `translations`, `documentation`, `github_actions`) and `welcome.yml` greets a first-time issue or pull request author. Both run from `main` through `workflow_run` after `pr-intake.yml`, which runs on the pull request with no permissions and only records its number; they never check out the pull request's code. (`pull_request_target`, the direct way, never starts in this repository.) A first-time contributor's fork waits for a maintainer to approve its workflows, so their greeting and labels come with that approval. `scorecard.yml` publishes the OpenSSF Scorecard behind the README badge.

`release.yml` publishes a GitHub release for each new dated section of the changelog (see [CONTRIBUTING.md](../CONTRIBUTING.md#releases)) and pushes that release's API image to `ghcr.io/tironiluca/hvac-erp-api` (`:<version>` and `:latest`). `pages.yml` builds the [project site](https://tironiluca.github.io/hvac-erp/) from every push to `main`: the landing page in `docs/site/`, the screenshots, the roadmap dashboard, an API reference rendered from the OpenAPI document (the API is started without a database just to read it) and the [try-it demo](demo.md). It needs GitHub Pages turned on once (Settings → Pages → Source: *GitHub Actions*); until then the deploy step is skipped with a notice.
