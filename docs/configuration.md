# Configuration

Every deployment value is a setting or a database row; nothing customer-specific is committed.

## Settings

| Setting | Where | Purpose |
|---|---|---|
| `ConnectionStrings:Postgres` | .NET user-secrets locally / env var in deployment | Supabase Postgres connection string (use the **session pooler** host, e.g. `aws-1-<region>.pooler.supabase.com:5432` — the direct `db.*.supabase.co` host is IPv6-only) |
| `Supabase:Url` | .NET user-secrets / env var | Supabase project URL, e.g. `https://<project-ref>.supabase.co` — also used to derive the JWT issuer/JWKS endpoint for auth |
| `Supabase:ServiceRoleKey` | .NET user-secrets / env var | The server's key to Supabase Storage and to the invitations of Supabase Auth: a **secret key** (`sb_secret_…`, Supabase *Settings → API Keys*). A legacy `service_role` key works too, but Supabase retires those keys at the end of 2026. It bypasses row-level security: server only, never in the SPA |
| `Supabase:StorageBucket` | `appsettings.json` | **Private** bucket for generated PDFs and attachments (default `documents`; override per deployment with `Supabase__StorageBucket`) |
| `Supabase:PublicBucket` | `appsettings.json` | **Public** bucket for branding assets — logo, favicon, login background (default `public-assets`; override with `Supabase__PublicBucket`) |
| `Cors:AllowedOrigins` | `appsettings.json` / env var | Origins allowed to call the API (the deployed frontend URL in production) |
| `Bootstrap:AdminEmail` | env var (`Bootstrap__AdminEmail`) | Optional. The e-mail that becomes platform administrator and Admin of the first tenant on its first sign-in. Honoured only while no platform administrator exists, so it is inert on a database migrated from a single-company deployment (its Admins were carried over) and after first use. Keep Supabase sign-ups off so nobody else can register that address |
| `Sentry:Dsn` | env var (`Sentry__Dsn`) | Optional. Enables API error reporting to Sentry; empty = off |
| `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_HEADERS`, `OTEL_EXPORTER_OTLP_PROTOCOL`, `OTEL_SERVICE_NAME` | env vars | Optional. The standard OpenTelemetry variables: the collector's address (unset = telemetry off), its auth header (e.g. `Authorization=Basic …`, a secret), `grpc` (default) or `http/protobuf`, and the service name (default `hvac-erp-api`) |
| `Telemetry:TraceSampleRatio` | env var (`Telemetry__TraceSampleRatio`) | Optional, 0–1, default 1: share of traces kept when the caller did not decide. Metrics are not sampled |
| `Auth:RequireMfaForAdmins` | `appsettings.json` / env var (`Auth__RequireMfaForAdmins`) | Optional, default `false`. When `true`, tenant Admins and platform administrators must sign in with an authenticator code (TOTP); without one set up they are asked to enrol before anything else works. Others may enrol by choice either way |
| `Auth:AccessCacheSeconds` | `appsettings.json` / env var (`Auth__AccessCacheSeconds`) | Optional, default 5, 0–60. How long a user's resolved access (tenant, role, stores) is reused before the memberships are read again; 0 turns the cache off. A change made through one API instance applies there at once; with several instances, the others see it within this many seconds |
| `Secrets:EncryptionKey` | .NET user-secrets / env var (`Secrets__EncryptionKey`) | The server's key for secrets stored in the database (the companies' ERP API keys): a random string of at least 32 characters, e.g. `openssl rand -base64 32`. Unset, no API key can be saved (the ERP connection screen says so). Changing it makes the stored keys unreadable: each company's Admin enters theirs again. Keep it out of the database and its backups |
| `Erp:AllowInsecureHttp`, `Erp:AllowPrivateNetworks` | `appsettings.Development.json` / env vars (`Erp__…`) | Development only (default off): accept `http://` ERP addresses, and addresses on loopback or private networks — the mock ERP on `localhost`. Never in deployment: a company could point the server at its own network |
| `Erp:StatusPollMinutes`, `Erp:StatusPollDays` | env vars (`Erp__…`) | How often a sent order's state and invoice number are read back from the ERP (default 15 minutes; 0 = never), and for how many days after sending (default 180) |
| `MockErp:Enabled`, `MockErp:ApiKey`, `MockErp:FailureRate`, `MockErp:AdvanceMinutes`, `MockErp:AllowInProduction` | env vars (`MockErp__…`) | Optional mock ERP at `/mock-erp` for development and demos; point a company's ERP connection at `<api>/mock-erp/api` with the same key (locally, `http://localhost:5299/mock-erp/api` also needs `Erp:AllowInsecureHttp` and `Erp:AllowPrivateNetworks`). `AdvanceMinutes` moves its orders one state on per interval (0 = only by its buttons). In the Production environment the mock answers 404 unless `AllowInProduction` is also `true` — set it only for an end-to-end check, then remove it |
| `Modules:Disabled` | env var (`Modules__Disabled`) | Optional. Modules this deployment does not use, comma-separated: `Erp`, `FGas` (any case). Empty = every module on. An unknown name stops the API at start. See *Module switches* |
| `Edge:ForwardedHops` | env var (`Edge__ForwardedHops`) | Number of proxies in front of the API that append to `X-Forwarded-For` — `1` on Render. Set, the client address and scheme come from those headers (the last *n* hops only, so a client cannot spoof its address), anonymous requests are rate limited per address, and HSTS reaches `https` requests. `0` means clients connect directly. Unset, the headers are ignored, anonymous requests are not limited (they would all share the proxy's address) and a startup warning says so |
| `Edge:RateLimit:Enabled`, `Edge:RateLimit:PerUserPerMinute`, `Edge:RateLimit:AnonymousPerIpPerMinute`, `Edge:Hsts` | env vars (`Edge__…`) | Optional. Requests per one-minute window: 600 per signed-in user (all their tabs and devices), 120 per address without a sign-in; past it the API answers 429 with `Retry-After`. `/health` is never limited. `Hsts` (default on) sends `Strict-Transport-Security` (180 days, no subdomains) outside Development |
| `Redis:ConnectionString` | env var (`Redis__ConnectionString`) | Optional. Enables the SignalR Redis backplane + shared presence; required before scaling the API beyond one instance |
| `HVAC_API_URL`, `HVAC_SUPABASE_URL`, `HVAC_SUPABASE_PUBLISHABLE_KEY`, `HVAC_SENTRY_DSN`, `HVAC_DEFAULT_LANGUAGE` | frontend build env vars (the static host's build settings) | The SPA's API base URL, Supabase project URL + publishable key, optional Sentry DSN and the UI language for users who have not picked one (`en` default, or any language with a file in `public/i18n`, e.g. `it`). `npm run build` runs `scripts/write-env.mjs`, which compiles them into `environment.ts`; with `HVAC_REQUIRE_ENV=1` a missing one fails the build. Locally, fill in `environment.development.ts` (or run `node scripts/write-env.mjs --dev`) and keep real values out of commits |

.NET config keys use `:` locally (user-secrets/`appsettings.json`) and `__` (double underscore) as environment variables in deployment, e.g. `ConnectionStrings__Postgres`.

No secrets or deployment values are committed: `appsettings.Development.json` / `appsettings.Local.json` are gitignored, and the committed frontend environment files hold placeholders only.

## Company identity

The deployment's portal title, colour seeds, logo, favicon and login background are edited by a platform administrator at `/settings/deployment/look` (`portal_brandings`), each company's own at `/settings/company/look` (`tenant_brandings`), and the PDF header/footer lines in the template editor at `/settings/company/pdf-templates` (`pdf_templates`). A fresh database starts with neutral "HVAC ERP" defaults.

## Language

The product defaults are English: seed data, PDF templates and the UI. Italian is built in: set `HVAC_DEFAULT_LANGUAGE=it` for the UI, and pick *PDF language* per template in the editor (it switches the fixed captions such as table headers and totals; *Restore defaults* keeps the template's language). Adding a third language is data, no code: a
`public/i18n/<code>.json` and its code in `UI_LANGUAGES` (`frontend/src/app/core/i18n/languages.ts`)
for the UI; a label set in `PdfLabels` plus section text in `PdfTemplateDefaults` and the code in
`PDF_LANGUAGES` for the PDFs. `npm run check:i18n` and `PdfLanguageTests` say what is still missing ([development.md](development.md#guard-rail-tests)). Seeded catalogue rows are ordinary data an admin can rename. The pricing engine finds its service items by `code` (`BASE_SYSTEM_1`…`BASE_SYSTEM_5`, `DUCTED_*`), never by name.
