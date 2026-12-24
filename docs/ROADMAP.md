# HVAC ERP — Roadmap and status

**This file is the source of truth for progress.** Checkboxes track outstanding work; resume from the
first unchecked box of the next item in §1's *Suggested order*. What was delivered is summarised
here; the detail lives in git history, the [documentation](README.md) and
[ARCHITECTURE.md](ARCHITECTURE.md), not duplicated back into this file.

**Dashboard**: [`docs/dashboard/index.html`](dashboard/index.html) shows this file as progress bars,
the suggested order with where to resume, and gaps (status table vs checkboxes, open §22 questions,
items waiting on a deployment). It is generated: after editing this file run
`node docs/dashboard/build.mjs`; CI fails while the page is stale. Keep the formats it reads — the
§1 table, `## N. Title` headings, `- [ ]` / `- [x]` items, `§N` references and `~~struck~~` or
**decided** questions in §22.

**Issues**: every open step in §5–§20 and every open question in §22 links its GitHub issue. Issues
carry `roadmap`, an `area: …` label per section and `needs decision` while a §22 question blocks
them. A new step gets its issue in the same change; ticking a box closes its issue (`Closes #N` in the
pull request).

**Ground rules**

- Everything in the codebase — entities, services, endpoints, Angular symbols, seeds, defaults — is
  written in **English**. Other languages are translations (Transloco, PDF captions), chosen per
  deployment.
- **The product carries no customer identity.** A company's name, colours, logo, PDF footer, storage
  bucket, hosts and business labels are configuration and data, never code. Do not add a brand name,
  a customer address, a live host or a project id to this repository.
- Business rules that change with the market (VAT blends, incentives, price lists, lookups) are
  **data**, edited without a release.

---

## 1. Status at a glance

✅ done · 🟡 partly done, the section says what is left · ❌ not started

| Capability | Code | Notes |
|---|:---:|---|
| Auth & app shell | ✅ | Supabase Auth, roles, Material 3 shell, English / Italian UI |
| Clients | ✅ | List + create / edit, Admin delete and data export |
| Quotes — wizard, pricing engine, PDF, attachments | ✅ | |
| Repairs & revisions | ✅ | |
| Installations — form + barcode PDF | ✅ | |
| F-Gas records | ✅ | |
| Schema normalisation, lookup tables, data-driven VAT | ✅ | |
| White-label portal branding | ✅ | |
| Real-time installation calendar (SignalR) | ✅ | |
| In-app PDF template editor | ✅ | |
| Free-hand floor-plan sketch | ✅ | |
| Engineering hardening — tests, CI, authz, RLS, docs, observability, backplane, dashboard | ✅ | |
| Company-agnostic product, English defaults | ✅ | §3 |
| Incentive schemes as data | ✅ | §4 — edited in Settings (§12) |
| Main-ERP integration + mock ERP | ✅ | §5 — real adapter open |
| Multi-tenant and multi-store | 🟡 | §6 — model, isolation, switcher, admin screens (company, stores, members, companies, set password) as a deployment → company → store settings tree, per-tenant look and ERP connection done; store column and filter in lists done; installers and crews per store done; per-store overrides, a second tenant open |
| Statistics | 🟡 | §7 — period sales reports done; additional metrics and management cockpit open |
| Proper data tables (server paging, sort, filters, export), global search | 🟡 | §8 — API paging contract, `hvac-data-table`, clients, quotes, repairs and installations, toolbar search, column chooser, saved views, CSV / Excel export and bulk actions done; search over unit serials waits for §16; customer deduplication open |
| Proper README, quick start and docs | 🟡 | §9 — CONTRIBUTING, SECURITY, CHANGELOG, link check, README front page, screenshots, badges, community files, concepts and troubleshooting done; docker quick start open |
| Offers / staff planning / customer portal / smaller modules, in-app manual (low priority) | ❌ | §10 |
| Security and access hardening | 🟡 | §11 — access model, invitations, private storage, upload and delete guards, race-free quote numbering, rate limiting, optional TOTP, CI dependency and secret scanning, audit trail, client data export done; anonymising a client open |
| Administration: users, catalogue, reference data | 🟡 | §12 — members, stores, companies, installers, operators, client sources, product types, service items, extra types, incentive schemes, price lists, products with their price history and the structural lookups done, and so is what each outdoor unit takes, entered by hand or from a file; price-list import and reading the compatibility matrix from a PDF open |
| Quote lifecycle: state machine, follow-ups, acceptance, payments | 🟡 | §13 — revisions, versions, duplicates, comparison and follow-ups done; the rest open |
| One field calendar: installations, repairs, surveys, conflicts | 🟡 | §14 — one appointments table, double-booking warning, repair visits, unscheduled jobs panel and longer jobs done, with reserved time, status, holidays, leave, the duration estimate, a feed for each installer's phone and the jobs to schedule by city; travel times and route optimisation open |
| Technician mobile app (PWA) | 🟡 | §15 — installable online shell |
| Installed equipment, warranty, maintenance contracts | 🟡 | §16 — client page done; sites, units, warranty and contracts open |
| F-Gas compliance register | 🟡 | §17 — records with refrigerant, operation, technician and certificates, register page with totals and exports, void entries done; installed units, leak-check schedule and cylinders open; Italian Banca Dati F-gas integration planned |
| Notifications and document archive | ❌ | §18 |
| Warehouse and purchasing | ❌ | §19 |
| Platform and quality | 🟡 | §20 — telemetry, migrations on deploy, generated API types, end-to-end suite, concurrent edits, upgrade and screenshot tests done; backups and a formatting check open |
| Operations checklist for a deployment | — | §21 |
| Open product questions | — | §22 |

**Suggested order** (why this order, not just what)

1. **§11 Security and access hardening** — closes exposures that exist on a live deployment today.
   *Access model, private storage, audit trail and client export done; what is left needs
   deployment input or a §22 decision (erasing a client).*
2. ~~**§5** end-to-end check~~ — done: the outbox works on a real deployment.
3. **§6 multi-tenancy** — decided yes; the model, the switcher, the administration screens and the
   per-tenant look and ERP connection are done, so §13–§19 create their tables with `tenant_id` and
   a tenant policy from the start. *Next: onboard a second tenant.*
4. **§8 paging contract + §12 administration** — every later module needs real grids and in-app
   reference data; this also ends the "edit it in SQL" steps.
5. **§18 notification outbox** — §13, §14, §16 and §17 all send reminders through it.
6. **§13 quote lifecycle** → **§14 one calendar** → **§15 technician app** — sell, plan,
   execute.
7. **§16 equipment and maintenance** → **§17 F-Gas register** — the after-sales loop and
   recurring revenue; §17 hangs its records on §16's units. The Italian Banca Dati F-gas
   integration comes with §17: it needs §16's serials and circuit charges, and its prerequisites
   (the portal's current XSD, the legal basis) can be gathered now.
8. **§7 statistics** — worth more once §13 records lost reasons, payments and job completion.
9. **§19 warehouse and purchasing**, then §10.

§9 (docs) and §20 (platform) are not on the critical path: take a step from them alongside any
item.

---

## 2. Delivered

Condensed, in delivery order.

- **Foundation & auth** — 4-project solution, EF Core + Npgsql snake_case, Supabase JWT validation
  + `AppUser` upsert, `authGuard` / `adminGuard`, Bearer interceptor scoped to `apiUrl`, Material
  toolbar / sidenav shell, i18n.
- **Clients** — searchable list + create / edit dialog; duplicate `Code` → 409.
- **Quotes** — routed wizard (client → external unit → internal units → ducted → extras → floor plan
  → summary), status-coloured list, QuestPDF customer document, Storage attachments, live client-side
  price + compatibility preview mirroring the server engine. Confirmed quotes lock.
- **Repairs & revisions** — single-page form, 10-state status, appointment scheduling, QuestPDF work
  order. A revision forces urgent = false / prepared = true.
- **Installations** — scheduling form (client → that client's confirmed quotes → date → morning /
  afternoon / full day → crew), QuestPDF field work order with a Code128 barcode and signature
  placeholders. The list survives at `/installations/list`.
- **F-Gas** — reusable `hvac-fgas-records-section` in the quote and repair views; append-only API.
- **Schema normalisation** — fixed-slot columns became child / lookup tables (ducted outlets with
  per-outlet pricing, `ExtraType` + `QuoteExtra`, price-list discount tiers applied at quote time,
  append-only status events + denormalised current status); business enums became lookup tables;
  VAT fully data-driven; DB CHECK / UNIQUE constraints.
- **White-label branding** — one-row `PortalBranding` (3 M3 seeds + title + logo / favicon /
  login background), `GET /api/branding` (anonymous, first paint), editor at
  `/settings/deployment/look` with live preview; seeds → 51 `--mat-sys-*` tokens at bootstrap and
  into the PDF headers.
- **Real-time installation calendar** — drag-and-drop week (crew resource grid) / month calendar,
  live-synced over SignalR (`/hubs/calendar`) with presence avatars;
  `PATCH /api/installations/{id}/schedule` with optimistic concurrency (stale row version → 409 →
  refetch).
- **PDF template editor** — admins edit sections, table columns, ordering, page setup, header /
  footer and free-text blocks of the three PDFs, with a server-rendered preview (`PdfTemplate`,
  `jsonb` definition, one active per type, per-template language).
- **Floor-plan sketch** — HTML5-canvas `hvac-floor-plan-sketch` (`ControlValueAccessor`) in the
  quote / repair / installation forms; multiple sheets, zoom + pan; stored as vector JSON, validated,
  rendered into the PDFs as SVG.
- **Engineering hardening** — xUnit suites (Application incl. a Postgres migration / query
  integration test, API with `WebApplicationFactory`) + Vitest; GitHub Actions CI with Postgres /
  Redis service containers, migration-drift check and Docker build; role policies on every
  mutation; RLS on every table; XML docs in Swagger; `/health` + `/health/live`, correlated JSON
  logs, opt-in Sentry; client / repair deletes; opt-in Redis backplane + presence; dashboard
  (`GET /api/dashboard`).
- **Multi-tenancy foundation** (§6) — tenants, stores, memberships; `tenant_id` / `store_id` on
  every business table; isolation enforced by the database context (query filters, write guard),
  by composite foreign keys and by membership-based RLS; access granted only by a membership;
  tenant / store switcher; calendar fan-out per store.

---

## 3. Company-agnostic product — done

- [x] Company data out of code: empty default PDF footer, neutral default title "HVAC ERP" and
  colour seeds, `@example.com` seed e-mails, storage bucket from configuration (default
  `documents`), `hvac-erp*` Redis prefixes.
- [x] Code identifiers: projects / namespaces `HvacErp.*`, Angular project `hvac-erp`, component
  prefix `hvac-`, localStorage keys `hvac-*` (old keys migrated by `migrateLegacyPrefs()` before
  bootstrap).
- [x] Frontend deployment settings from `HVAC_*` build variables (`scripts/write-env.mjs`); a
  production build fails when one is missing.
- [x] English business defaults: seeds, PDF text and captions, UI default language. Italian stays
  available (`HVAC_DEFAULT_LANGUAGE=it`, per-template PDF language). Values the code matched by text
  became codes: `service_items.code`, `products.is_hydronic`, categories `Outdoor` / `Indoor`
  (migration `EnglishDefaultsAndStableCodes`, tested against Italian-shaped data).

- [x] Leftover from the rename: the scaffold `.http` file in `backend/src/HvacErp.Api/` carried a
  pre-rename project name as its **file name** (text searches miss file names) — deleted. The name
  stays in git history; rewrite history only if that matters to the deployment's owner. When
  reviewing for identity, list file names too (`git ls-files`), not only contents.
- [x] Generated PDFs were stored under Italian file names (`preventivo-…`, `riparazione-…`,
  `installazione-…`); now `quote-…`, `repair-…` / `revision-…`, `installation-…`. A file stored
  under an old name is replaced the next time its PDF is generated.
- [x] The README's calendar paragraph quoted Italian slot labels; it now names the slots as the
  English UI shows them (Morning, Afternoon, Full day), and so do the two code comments that did.

**Done when** a fresh deployment with only the default seeds shows no customer identity. Keep it
that way: review every change for brand names, hosts and project ids.

## 4. Incentive schemes as data — done

Tax incentives, fees, invoice discounts and options (an energy-efficiency deduction, equipment
take-back, a 50% invoice discount, an extended warranty) are `incentive_schemes` rows with a
calculation `kind` and its parameters (see the README's *Incentive schemes*).

- [x] Domain + migration `IncentiveSchemes` (data moved from the old columns), RLS, PDF options
  `showIncentives` / `showInvoiceDiscount`.
- [x] Pricing engine, quote service (validation, confirmation kept across saves), API, PDF, quote
  wizard card with live preview.
- [x] Every quote amount is a fixed € or a % of the equipment list total, chosen per quote; the
  warranty covers the whole quote and is charged with the equipment before VAT (`charge_before_vat`,
  migration `QuoteLevelWarranty`).
- Admin screen to edit `incentive_schemes`: done in §12.

## 5. Main-ERP integration — push confirmed orders

Goal: when a quote is confirmed, its order reaches the company's main ERP without anyone retyping it,
and the connection is a deployment setting, not code.

**Design**
- **Contract** `ErpOrder` (Application): one versioned, ERP-neutral document per confirmed quote —
  header (number, revision, dates, agent, department, VAT option, currency), customer, installation
  site, lines (`Product` units with list / net price, `Service` items, `Extra` work, `Incentive`
  amounts, ducted outlets) and totals.
- **Port** `IErpConnector` (`Name`, `PushOrderAsync(connection, ErpOrder) → ErpPushResult{Success,
  ErpOrderNumber, Error, Retryable}`), picked by the provider of the company's own connection
  (`tenant_erp_connections`, §6): `Http` today (JSON over HTTPS to the company's address, API-key
  header); later dedicated adapters (e.g. SAP Business One, Odoo, Danea, TeamSystem) behind the
  same port. Field mapping that differs per ERP lives in the adapter, never in the domain.
- **Outbox** `erp_order_exports`: confirming a quote enqueues it in the same transaction; a
  background worker sends due rows with back-off (1, 2, 4… minutes, capped at an hour) and gives up
  to `Failed` after 8 attempts. One export per quote; `externalReference = quote-{id}` lets the ERP
  deduplicate a retried push.
- **API / UI**: `GET/POST /api/quotes/{id}/erp-export`; the quote page shows status and order number
  with *Send to ERP* / *Retry*.
- **Mock ERP** at `/mock-erp` (`MockErp:Enabled`, API key): numbers orders `ERP-yyyy-nnnnnn`,
  deduplicates, optional `FailureRate`, lists received orders, moves them through the order states
  (buttons, or `AdvanceMinutes`) and answers status reads.

**Steps**
- [x] Contract + mapper, port, connector registry, `Http` connector.
- [x] Outbox (RLS), enqueue on confirm, worker with back-off, endpoints, quote UI.
- [x] Mock ERP endpoints + page (migration `ErpIntegration`; `mock_erp_orders` has RLS and no
  policies).
- [x] End-to-end check on a deployment: a confirmed quote reaches the mock ERP on its own. Done on
  the demo (Render + Supabase): exported 17 s after the confirmation on the first attempt, then its
  state read back each step to the invoice number; the mock is off again there.
  ([#61](https://github.com/tironiluca/hvac-erp/issues/61))
- [ ] Real ERP adapter once the target ERP and its API are known (§22: which ERP, which objects —
  order vs. offer vs. delivery note — and who owns customer / article codes). ([#62](https://github.com/tironiluca/hvac-erp/issues/62))
- [x] Safe on several API instances: every push is claimed first (`IErpExportClaims`, one
  transaction per export holding a `FOR UPDATE SKIP LOCKED` row lock for the push), so two workers
  share the due rows and never push the same order, and *Send to ERP* answers 409 while the worker
  is pushing that quote. A manual send saves a new export before pushing it. A process that dies
  mid-push rolls back and the row is due again, so the ERP may still see an order twice —
  `externalReference` stays its deduplication key. Postgres test with two concurrent senders.
- [x] Failed exports surface and can be retried in bulk: **Settings → ERP exports** (Admin;
  `GET /api/erp-exports`, `POST /api/erp-exports/retry`) lists Failed / Queued / Sent with counts
  and puts ticked failed orders back in the queue from the first attempt (each claimed, so a manual
  send is never overwritten). The dashboard shows Admins an alert tile while any order failed, and
  an export that ends `Failed` is logged as an error (ids only), so Sentry raises it when
  configured. An e-mail / in-app notification waits for §18 ("ERP export failed" staff event);
  server paging for the list waits for §8 (capped at 200 today).
- [x] Inbound order status / invoice number, polled through the same port
  (`IErpConnector.GetOrderStatusAsync`; migration `ErpOrderStatus`). ERP-neutral states
  (Open / InProgress / Fulfilled / Invoiced / Cancelled) plus the ERP's label and invoice number on
  `erp_order_exports`; read right after the push, then every `Erp:StatusPollMinutes` (15) for
  `Erp:StatusPollDays` (180) until invoiced or cancelled, each read claimed like a push. Shown on the
  quote with *Check ERP status*, and in Settings → ERP exports. Polling rather than a webhook: it
  works with any ERP that can be asked about an order and needs no public inbound endpoint (a
  webhook would need per-tenant secrets and mapping the caller to a tenant). A webhook adapter can
  feed the same columns later if an ERP only pushes. A cancellation is shown, not acted on.
- [ ] Customer and article code mapping tables, once §22 decides who owns customer / article codes. ([#63](https://github.com/tironiluca/hvac-erp/issues/63))

## 6. Multi-tenant and multi-store

Goal: one installation serves several companies (tenants), each with one or more stores (branches /
shops). Users work in one or more stores of a tenant, see nothing of other tenants, and admins edit
tenants, stores and access in-app.

**Model**
- `tenants` (company identity: legal name, VAT number, branding, PDF templates, incentive schemes,
  price lists, numbering) and `stores` (belong to a tenant: name, address, contacts, optional
  branding / PDF-template overrides, own quote numbering series).
- Every business row carries `tenant_id`; rows that live in a store (quotes, repairs, installations,
  calendar crews, F-Gas records, ERP exports) also carry `store_id`. Clients and the catalogue are
  per tenant, shared by its stores (a store-level price list override is possible later).
- Access: `tenant_memberships` (user, tenant, role Admin / Sales / Warehouse) and `store_access`
  (user, store); a tenant Admin can be granted all stores. A platform super-admin manages tenants.

**Security (defence in depth)**
- The SPA sends the active tenant / store (switcher in the toolbar, remembered per user); the API
  checks it against the user's memberships on every request (`ICurrentUser.TenantId / StoreIds`).
- EF Core global query filters on `tenant_id` (and the allowed `store_id` set); a `SaveChanges`
  interceptor stamps tenant / store on inserts and rejects writes into another tenant.
- Postgres RLS: policies on every table compare `tenant_id` / `store_id` with the caller's
  memberships via `app_private` SECURITY DEFINER functions (same pattern as `current_app_role()`).
- Composite foreign keys `(tenant_id, id)` so a row can never reference another tenant's row;
  unique keys per tenant (`(tenant_id, code)`), quote numbers per store.
- Tests: an isolation suite calling every endpoint as a user of tenant A with tenant B's ids
  (expect 404), and the RLS coverage test extended to "every table has a tenant policy".

**Editing (in-app)** — super-admin: create / suspend tenants. Tenant admin: company data, stores,
users, roles and store access, per-store numbering and overrides.

**As built** (the rules are in [ARCHITECTURE.md](ARCHITECTURE.md), *Tenancy*)
- **Ownership**: `ITenantOwned` / `IStoreOwned` on the entities. Store-level: quotes, repairs,
  installations, F-Gas records, ERP exports. Their lines carry `tenant_id` and follow the parent.
  Clients, catalogue, incentive schemes and PDF templates are per tenant.
- **Shared on purpose**: the six structural lookups the code branches on (statuses, VAT options,
  day slots, departments, duct types), the portal branding, the mock ERP. Members read them, a
  platform administrator writes them.
- **Access**: a `tenant_memberships` row is the only grant (role per tenant; every store or a
  list). The role left the user profile. An identity seen for the first time gets a profile and
  nothing else. `X-Tenant-Id` / `X-Store-Id` select where a request works; a selection the user may
  not use grants nothing rather than falling back. `Bootstrap:AdminEmail` names the first
  administrator of a fresh deployment and is inert once one exists.
- **Enforcement, three layers**: `AppDbContext` (global query filters, a save guard that stamps
  and refuses, an explicit `AsSystem()` scope for workers and seeding — no tenant means nothing is
  read and nothing can be inserted); composite foreign keys `(tenant_id, …)` mirroring every
  reference between tenant-owned tables; RLS rewritten around memberships, tenant and store.
- **Numbering**: client codes and the like are unique per tenant; quote numbers run per store.
- **Platform administrator**: creates tenants and edits shared settings; it is not a pass into a
  tenant's data — that still takes a membership.
- **Migration `MultiTenancy`**: existing data → tenant 1 / store 1 (named after the portal
  title); each user's role → a membership there with every store; existing Admins → platform
  administrators. `Down` restores the old schema and policies and refuses once a second tenant
  exists. Needs Postgres 15+.

**Steps**
- [x] Schema: tenants, stores, memberships, store access; migration creating a default tenant and
  store for existing data and backfilling `tenant_id` / `store_id` (NOT NULL, no default).
- [x] Request context + query filters + write guard + RLS policies + composite FKs.
- [x] Tenant / store switcher (toolbar, remembered per browser), `GET /api/me` listing what the
  user can switch to, a no-access page for a signed-in user with no membership.
- [x] Isolation tests: through the services, through HTTP with real sign-in resolution, and on
  Postgres with the policies run as the Data API runs them; model-vs-migration coverage tests so a
  new table or reference cannot skip its tenant key, composite FK or policy.
- [x] **Administration** (with §12): platform admin creates / suspends tenants; tenant Admin edits
  company data, stores, members, roles and store access.
  - [x] API for a tenant's Admin, `/api/admin`: stores (add, edit, deactivate — never the last
    active one) and members (add by e-mail, role, stores, remove — never the last Admin). Someone
    with no account is invited through Supabase Auth and chooses a password from the link.
  - [x] API for the platform administrator, `/api/platform/tenants`: list, create (the tenant, its
    first store, the defaults its quotes need and its first Admin, as one unit of work), edit,
    suspend / resume — never the tenant being worked in.
  - [x] Set-password page (`/auth/set-password`) for invitation and recovery links; "forgot
    password" on the login page. The form appears only when this tab's session came from such a
    link (a refused link keeps any earlier session, which is someone else's). Ops: the URL must be
    in Supabase Auth's Redirect URLs.
  - [x] Screens for a tenant's Admin: **Stores** (add, edit, deactivate) and **Members** (add by
    e-mail with role, stores and installer link; change; remove). Changing one's own access
    reloads the profile and leaves the admin screens when it is gone.
  - [x] Screen for the platform administrator: **Companies** (list, create with first store and
    first Admin, edit, suspend / resume — not the one being worked in). A platform administrator
    who belongs to no company lands there, with Portal branding, instead of on the no-access page.
  - [x] A tenant's Admin edits its own company data: **Company** screen and
    `GET`/`PUT /api/admin/company` (name, legal name, VAT number of the company being worked in).
    The name rule — required, unique across companies — is shared with Companies; suspending stays
    with the platform administrator. Writes to `tenants` through the Data API stay platform-only.
- [x] **Tenant provisioning**: creating a tenant seeds what the pricing engine and the PDFs need
  (the coded service items, extra types, default incentive schemes, a PDF template per document).
  Its products, price lists and installers start empty: the Admin adds price lists and installers
  under Settings, products come with the products screen of §12 or the CSV import, and
  `dotnet run -- seed --tenant <id>` loads the sample catalogue.
- [x] **Per-tenant look** (migration `TenantSettings`; §22 decided: shared login, own look after
  sign-in). `tenant_brandings` (seeds, title, logo, dark logo, favicon; RLS like the catalogue)
  edited by the company's Admin under **Branding** (`/api/admin/branding`, images by their bytes,
  no SVG); the deployment's look moved to **Portal branding** (platform administrator). The login
  page keeps the deployment's look; after sign-in the SPA loads `GET /api/branding/current` and
  switches to the company's, and back on sign-out. PDFs use the company's title and logo.
- [x] **ERP connection per tenant** (same migration): `tenant_erp_connections` (on/off, address, key
  header, API key encrypted with AES-256-GCM under `Secrets:EncryptionKey`, bound to the tenant;
  server-only table: RLS on, no grants). **ERP connection** screen for the company's Admin
  (`/api/admin/erp-connection`, the key write-only). The worker claims only the orders of
  companies whose connection is on and which are active; the others wait without spending attempts.
  The address must be https and public, checked on save and on every connection after DNS
  (`ErpNetworkGuard`). The deployment-wide `Erp:Provider` / `BaseUrl` / `ApiKey` are gone.
- [x] *Test connection* button on the ERP connection screen: the `Http` contract gains
  `GET {address}/ping` (2xx when the key is accepted, changes nothing; the mock ERP answers it).
  `POST /api/admin/erp-connection/test` checks the saved connection, paused or not, and reports
  ok / unreachable / key refused / no check at that address (404) / ERP error, with the time taken.
  `IErpConnector.CheckConnectionAsync` has a default for connectors without such a call.
- [x] **Settings as a tree** (deployment → company → store): one *Settings* entry in the side menu
  instead of one per screen; `/settings` shows every level the user may open, each level its
  sections, each store its own page (details, who works there, the company settings it uses) with
  a breadcrumb trail. Old `/settings/…` addresses redirect. Per-store overrides, when they come,
  appear on the store page.
- [ ] Per-store overrides of the look and the PDF templates (on request). ([#64](https://github.com/tironiluca/hvac-erp/issues/64))
- [ ] Per-tenant look on the login page by host name, if tenants ever get their own domains (§22). ([#65](https://github.com/tironiluca/hvac-erp/issues/65))
- [x] Store shown as a column / filter in the lists when the user works in several (§8): quote,
  repair and installation rows carry `storeId` / `storeName`, the three lists sort by `store` and
  take `storeId`, which narrows within the caller's stores and never widens them. The SPA shows the
  column and the filter only while several stores are mixed (*All stores* selected);
  `CurrentUserService.listStores`, `withStoreColumn`, `hvac-store-filter`. ([#34](https://github.com/tironiluca/hvac-erp/issues/34))
- [x] Installers and crews assignable to a store. *Done: `installers.store_id`, optional (null = every
  store, as before). The API refuses to newly put an installer of another store on an installation,
  repair visit or F-Gas record and keeps whoever is already there; the pickers offer the same people.
  The calendar has a row per store's crew, so two stores can both have a crew 1. Settings → Installers
  has the field, column and filter once a company has several stores, the crews board keeps the
  stores apart, and a store's page lists its installers. Migration `InstallerStores`.* ([#66](https://github.com/tironiluca/hvac-erp/issues/66))
- [x] Cache sign-in resolution for a few seconds per user: `AccessCache` keyed by user, tenant and
  store (`Auth:AccessCacheSeconds`, default 5, 0 = off); `AccessChangeInterceptor` clears it on any
  save touching users, memberships, store access, stores or tenants, so revoking access is immediate
  on the instance that made the change and takes at most the TTL on the others.
- [ ] Onboard a second tenant on a deployment. ([#67](https://github.com/tironiluca/hvac-erp/issues/67))

## 7. Statistics

Goal: a statistics page per tenant / store and period that tells the business how it sells, plus a
few light-hearted "fun facts" to make it worth opening.

**Core metrics** (filters: period, store, agent, department, client source)
- **Quote → order conversion**: confirmed ÷ issued (count and value), by agent, store, client
  source, department, product brand and price range; trend by month.
- **Time to close**: median days from first draft to confirmation; share closed within 7 / 30 days.
- **Recall effectiveness**: conversion of recalled vs. not recalled quotes; recalls per confirmed
  quote. **Revisions before yes**: average revisions per confirmed quote.
- **Pipeline**: open quotes value, ageing buckets (0–7, 8–30, 31–90, 90+ days), expected value.
- **Average ticket**: average quote and order value, machines vs. installation share.
- **Incentive uptake**: invoice-discount share and acceptance, tax-deduction and warranty attach
  rates.
- **Operations**: confirmation → installation lead time, crew utilisation (booked half-days ÷
  available), repairs opened / closed and mean time to close, by status.
- **Products**: top units and brands by confirmed quantity and value; refrigerant gas mix.
- **Seasonality**: quotes and confirmations per week heatmap.

**Fun facts** (rotating cards) — "BTU installed this year", "busiest weekday", "record day",
"most-haggled quote", "fastest yes", "longest streak of days with a confirmed quote", "CO₂-friendly"
share of R32 / heat-pump units.

**Implementation** — `StatisticsService` with server-side SQL aggregations (window functions; a
nightly-refreshed materialized view if volumes grow), `GET /api/statistics?from&to&storeId…`, CSV
export; an Angular page with KPI tiles, trend and breakdown charts and the fun-facts strip, scoped by
the tenant / store context of §6. "Purchase" = confirmed quote; external ERP acceptance is a separate metric.

**Steps**
- [x] Purchase definition: a confirmed quote (not a deposit or external ERP acceptance).
- [x] Initial Statistics screen: scoped dashboard counts, weekly installations by day and aggregate CSV.
- [x] Dedicated period-based sales service and endpoint, scoped filters, cohort conversion count and value,
  first-confirmation purchases, month trend, tests against Postgres and the demo. Records (including
  revisions and versions) created within the UTC days compose the cohort; confirmations by period end.
  Values are the current recorded final prices, not historical issued values or payments. ([#68](https://github.com/tironiluca/hvac-erp/issues/68))
- [x] Sales report with period, store, agent, department and client source filters, monthly count chart and CSV.
- [x] Additional metrics: time to close, recall and revision effectiveness, ageing, incentives, product and operations breakdowns, and fun facts. ([#69](https://github.com/tironiluca/hvac-erp/issues/69))
  *Done: [How quotes are won](features.md#statistics-and-reports), with time to close, versions and revisions
  before a yes, conversion with and without a recall, and open quotes by age; *Who and what sells*, by agent, store,
  department, source, incentive, price range, brand, unit and refrigerant; *How the work goes*, with the wait for an
  installation, the days to close a repair, the jobs done and crew use; the average order; quotes and confirmations
  week by week; the fun facts, as cards that all stay in view: ones that rotate would have to be waited for, and need a
  way to stop them.*
- [ ] Once their data exists: lost reasons and win rate by reason (§13), margin and discount depth
  (§13), cash collected vs. outstanding (§13), first-time-fix rate and time on site (§15),
  maintenance renewal rate and contract revenue (§16), stock turns (§19). ([#70](https://github.com/tironiluca/hvac-erp/issues/70))
- [ ] **Management cockpit**: scoped, actionable exception counts linked to their filtered lists: ageing
  quotes and overdue follow-ups, overdue appointments (§14), missing required documents (§18), and
  failed or stalled ERP exports (§5). Configurable thresholds; add categories as their data becomes
  available, with role and store access enforced. ([#170](https://github.com/tironiluca/hvac-erp/issues/170))
  *In place: [Needs attention](features.md#needs-attention) on the dashboard, with quotes without news, overdue
  follow-ups, installations and visits past their day, and failed or stalled orders; count and list share
  one rule (`Attention`, `AttentionTests`, also on Postgres). A company sets its own limits under *Settings →
  Company → Needs attention* (table `attention_limits`, migration `AttentionThresholds`); without them the usual ones
  hold (30 days for a quote, 24 hours for an order). Open: missing documents, once a rule says which are required (§18).*

## 8. Proper data tables for every list

Goal: every list screen (clients, quotes, repairs, installations, and later incentive schemes, ERP
exports, tenants / stores) becomes a real data grid that scales with the data.

**Today**
- Clients, quotes, repairs and installations are on the paging contract and `hvac-data-table`
  (below). The column chooser, saved views, toolbar search, filtered exports and row selection
  with bulk actions are done. Incentive schemes, ERP exports and the remaining administration lists join
  with their own work.

**Target behaviour** (one shared component)
- **Server-side paging, sorting and filtering**: page size 25 / 50 / 100 with a total count, sort on
  any sortable column, free-text search, per-column filters (status, department, date range, agent,
  store, amount range).
- **State in the URL** (`?page=2&sort=createdAt:desc&status=Confirmed`); the last view per list is
  remembered per user.
- **Columns**: show / hide and reorder, sticky header and first column, locale-formatted money and
  dates, status chips.
- **Rows**: click to open, a row actions menu (open, PDF, duplicate, delete where allowed), multi-
  select with bulk actions (e.g. send to ERP, export).
- **Export** of the filtered view to CSV / Excel.
- **Empty, loading and error states**, skeleton rows, keyboard navigation and screen-reader labels
  (WCAG AA).
- **Mobile**: below the tablet breakpoint the table becomes a card list with the same filters.

**Implementation**
- Backend: `PageRequest` (page, size ≤ 100, sort, search, filters) and `PagedResult<T>(Items, Total,
  Page, Size)` in Application; an `IQueryable` extension applying a whitelist of sortable /
  filterable fields per list (no dynamic SQL from user input); list endpoints return `PagedResult`.
  Indexes for the default sorts and common filters, checked with `EXPLAIN`.
- Frontend: a generic `hvac-data-table` (column definitions as config) on `mat-table` + `MatSort` +
  `MatPaginator`, with a `ListQuery` service synced with the router query params.
- Tests: paging / sorting / filter whitelists, API contract tests, the component in Vitest, one
  Playwright run per list.

**Steps**
- [x] Backend paging contract + clients (removes the 100-row cap) + tests. `PageRequest` /
  `PagedResult<T>` / `ListSort<T>` / `ToPageAsync` in `Application/Common/Paging.cs`: page from 1,
  size 1–100 (default 25), sort `field[:asc|desc]` against a typed whitelist (400 naming the allowed
  fields otherwise), every order ending with the id so pages never overlap; optional fields
  (`AddOptional`) put rows without a value last both ways, which Postgres and the in-memory
  provider otherwise disagree on. `GET /api/clients` takes `page`, `size`, `sort` (`fullName`,
  `code`, `city`, `source`), `search`, `sourceId`, `city` and returns `{ items, total, page, size }`,
  projected in SQL. Index `(tenant_id, full_name, id)` (migration `ClientListIndex`): the default
  page is an index scan — 0.2 ms against 8 ms for a sort over 25,000 clients of one company. The
  SPA's pickers ask for the first 20 matches (`ClientsService.search`).
- [x] `hvac-data-table` component and the clients list on it. `shared/data-table/`:
  `injectListQuery` (page, size, sort, search and typed filters in the query parameters — defaults
  left out, anything malformed or not allowed falls back to the default, a new sort / search /
  filter goes back to page 1, typing replaces the history entry instead of adding one),
  `injectPagedList` (a newer request cancels the one in flight; the last page stays, dimmed under a
  progress bar, while the next loads; a failed load offers Retry), and the component: columns as
  config with `hvacCell` templates, `MatSort` on the API fields (asc / desc), `MatPaginator` 25 / 50
  / 100 with the total in the UI language, debounced search box, projected filters, compact rows
  below 720 px, rows opened by click or Enter, empty / "nothing matches" / error states, and a page
  past the end (rows deleted, an old link) moves to the last page. `/clients` is on it with the
  source and city filters (`/clients?sort=code:desc&sourceId=3`). Vitest covers the query, the
  loader, the component and the screen; checked in Chromium against a mocked API, wide and phone.
  Sticky header still open. Saved views are covered below.
- [x] Quotes, repairs, installations on the new contract and component; indexes.
  `GET /api/quotes` (sort `createdAt` — the default, newest first — `number`, `client`,
  `department`, `status` in the lookup's order, `finalPrice`; filters `clientId`, `status`,
  `department`; search the number or the client), `GET /api/repairs` (sort `insertedAt`, `type`,
  `client`, `brand`, `status`, `total` — summed in SQL with the rounding; filters `clientId`,
  `status`, `type`, `urgent`; search the number, client, brand or description) and
  `GET /api/installations` (sort `date`, latest first, or `client`; filters `from` / `to` as
  inclusive days and `hasReportPdf`; search the quote number or the client), all projected in SQL.
  The calendar keeps every row of its window through `GET /api/appointments?from&to`,
  both required and at most 93 days apart. Indexes `(tenant_id, created_at | inserted_at | date,
  id)` (migration `ListIndexes`): the default quotes page is an index scan, 0.45 ms against 24 ms
  without it over 100,000 quotes in two companies; repairs and installations likewise. The three
  screens filter quotes by status and department, repairs by status, type and priority, and
  installations by day range and work order; `injectListQuery` gained date, true/false and
  value-set filters and `setFilters`, and the table a summary template (`hvacSummaryCell`).
  Application, API contract, Postgres and Vitest tests; checked in Chromium, wide and phone.
- [x] **Column chooser**: the shared table's *Columns* panel shows / hides and reorders its wide
  columns with keyboard-accessible controls and *Reset columns*. The ordered visible column keys
  live in the URL (`?columns=fullName,code,city`): bookmarks, reload and browser history keep the
  layout. An old or edited URL cannot add unknown, repeated or compact-only keys; at least one
  wide column remains. The compact summary and trailing cells are independent. Changing columns
  neither resets the page nor sends another API request; a hidden sort field keeps its order.
  English / Italian labels; tests in `data-table.component.spec.ts` and `list-query.spec.ts`.
- [x] **Saved views** on every shared table. A member can name, apply and delete views in this
  browser, including the search, filters, page, size, sort and column layout. The last view for
  that user, company, store selection and list returns on a bare visit in the same tab. Links
  with parameters and browser history take precedence. *Reset view* clears the current layout
  and filters without deleting named views.
- [x] **CSV / Excel export** across all pages of a filtered shared table. Downloads keep the
  chosen wide columns in order, even on a phone. They use the normal list permissions, include
  translated headers and support cancellation. A page failure, changed count or duplicate row
  stops the download. Tested in Chromium on desktop and phone with a two-page export.
- [x] **Bulk actions**: `hvac-data-table` takes a `TableSelection` (`shared/data-table/table-selection.ts`)
  and then puts a checkbox before every row (wide and phone), one in the header for the page, and a
  bar with the count, *Export selected* (CSV / Excel of the ticked rows in the chosen columns, no
  request) and *Clear selection*; screens project their actions into the bar (`hvacBulkActions`).
  Ticks are kept by id across pages and sorts, up to 500, and dropped when the search or a filter
  changes. Clients, quotes, repairs and installations take it. Repairs: *Change status* for Sales
  and Admin, `POST /api/repairs/status` (`{ ids, status }`, `SalesOrAdmin`): one save, a history
  event per repair that changes, those already there counted as unchanged; all or nothing — 404
  naming ids the caller cannot see (other stores included), 400 for no ids, more than 500 or an
  unknown or retired status. Application, API and Vitest tests; axe over `/repairs#select`, wide,
  phone and dark. More actions join with their modules (quotes: send to ERP, §13's transitions).
- [x] Compact rows on narrow screens (below 720 px): each list shows a summary cell (name, then
  code / number / date in small type) and a trailing cell (status, amount, or the client's
  number as a tap-to-call link), so it fits a phone without scrolling sideways
  (`core/layout/compact-layout.ts`). `hvac-data-table` does it from a `summary` and `compact`
  columns, or an `hvacSummaryCell` template when the lines need icons or translated labels.
- [x] Accessibility pass: axe-core (WCAG 2.1 A/AA and best practices) over the main screens, light,
  dark and phone (`frontend/scripts/a11y-audit.mjs`, against a stubbed API) found unnamed icon
  buttons, toggles and spinners, a duplicate navigation landmark and the toolbar outside any, a
  dialog without a name, a skipped heading level, unlabelled hex fields, a scroll region out of
  keyboard reach, faded day numbers at 3.2:1 in the month view, and sign-in pages without `main` or
  `h1`; all fixed, none left. A *Skip to content* link leads the Tab order. `npm run check:a11y`
  (CI) fails on an icon-only button or toggle, spinner or progress bar without `aria-label`, or an
  image without `alt`. Screen-reader passes (NVDA, VoiceOver) by a person are still to do.
- [x] **Global search** in the toolbar (`Ctrl+K`, `⌘K`, `/`): `GET /api/search` over clients (name,
  code, phone, mobile, tax code), quotes (number, `12/1.2` included) and repairs (id, description),
  five of each with a "show all" into the list, keyboard driven (`GlobalSearchDialogComponent`).
  Migration `GlobalSearchIndexes` enables `pg_trgm` (in `extensions` where that schema exists) and
  adds GIN indexes on `lower(column)` for the client columns and the repair description, which also
  serve the client list's search. `SearchServiceTests`, `SearchPostgresTests` (the plan uses the
  indexes, with and without an `extensions` schema), `SearchApiTests`.
- [ ] Global search over unit serials once installed units exist (§16). ([#71](https://github.com/tironiluca/hvac-erp/issues/71))
- [x] Projection queries for the lists: `GetListAsync` in the quote and repair services loads full
  entities with `Include` and maps in memory; select the DTO in SQL when the paging contract lands
  (clients done: `ToPageAsync` takes the projection). Done for every list: each list endpoint
  selects its row DTO in SQL; only the calendar window and the detail pages load entities.
- [x] **Customer deduplication**: suggest possible matches on normalized tax code, telephone or e-mail
  when entering a client. An Admin can preview and explicitly merge records in the same tenant, with
  transactional relationship and history preservation, conflict checks, audit trail and access tests.
  Never merge automatically. ([#169](https://github.com/tironiluca/hvac-erp/issues/169))
  Done: the client form names who has the same tax code, number or e-mail and asks before a second client
  with the same tax code; *Clients → Possible duplicates* lists the pairs, remembers those that are not the
  same, and merges two side by side ([features.md](features.md#possible-duplicates)). Migration
  `ClientMerges`. `ClientMatchTests`, `ClientMergeTests` (also on Postgres, with a quote arriving during
  the merge), `ClientsApiTests`. Two clients that share nothing are not proposed.

## 9. A proper README, quick start and docs

Goal: the repository's front page explains what HVAC ERP is, shows it, and gets a newcomer from
clone to a running demo in minutes. Written for three readers: an HVAC business owner evaluating it,
a developer running it, an operator deploying it.

**Target structure**
- **Header**: one-line pitch, CI / licence / .NET / Angular badges, a hero screenshot or GIF.
- **Features** with a screenshot each; planned items from §5–§8 marked "planned".
- **Quick start**: `docker compose up` starting Postgres, Redis, the API (migrations applied, demo
  data seeded) and the SPA, with a demo login per role; then the manual path.
- **Concepts**: roles and what each can do; the quote lifecycle (Draft → SurveyDone → Confirmed /
  Recalled, revisions, ERP export); incentive kinds with a worked pricing example; a glossary
  (F-Gas, WEEE, split / multi-split, ducted…).
- **Deploy your own**: step by step Supabase, Render and a static host, with a checklist and the
  first-admin bootstrap; a note on other hosts.
- **Configuration** grouped (required / optional / integrations) with defaults; **Architecture**
  diagram linking to [ARCHITECTURE.md](ARCHITECTURE.md); **Development** (layout, tests, migrations,
  how to add an ERP connector or an incentive kind); **Troubleshooting / FAQ** (paused Supabase
  project, RLS denials, CORS, missing native libraries in the container, free-tier cold starts).
- **Project**: this roadmap, `CONTRIBUTING.md`, `SECURITY.md`, `CHANGELOG.md`, licence.

**Implementation** — screenshots by a Playwright script on seeded demo data (`docs/screenshots/`),
`docker-compose.yml` + a `Demo:Seed` switch, `frontend/README.md` folded in, a markdown link check
in CI.

**Steps**
- [ ] Demo seed + `docker-compose.yml` quick start, verified from a clean clone. ([#32](https://github.com/tironiluca/hvac-erp/issues/32))
- [x] A deploy-your-own walkthrough. ([#72](https://github.com/tironiluca/hvac-erp/issues/72)) *Done:
  [deploy-your-own.md](deploy-your-own.md), from the Supabase project to a first quote, with a checklist
  and what to look at when a step fails. `migrate` now gives a new deployment's first company the service
  items and extra types its quotes need; before, only `seed`, with its sample data, did.*
- [x] README rewrite with features and concepts. *Done: a short front page
  (pitch, badges, hero screenshot, feature table, quick start, three-step deploy your own, links),
  with the reference split into topic pages indexed by [docs/README.md](README.md). [concepts.md](concepts.md)
  has the roles, the quote lifecycle, a worked price with incentives and a glossary;
  [troubleshooting.md](troubleshooting.md) goes from the symptom to the fix.* ([#31](https://github.com/tironiluca/hvac-erp/issues/31), [#30](https://github.com/tironiluca/hvac-erp/issues/30))
- [x] Screenshot script and images; badges. *`frontend/scripts/screenshots.mjs` takes the docs'
  seven screenshots (`docs/screenshots/`) against `npm start` with the API stubbed by invented data
  (no database or real client needed, nothing identifiable); CI, Security, licence and stack badges.*
- [x] Community health files: issue forms (bug report, feature request; blank issues off, security
  routed to private reporting), `CODE_OF_CONDUCT.md` (Contributor Covenant 2.1), `SUPPORT.md`,
  Dependabot (weekly, grouped minor and patch for NuGet, npm and GitHub Actions), `good first issue`
  / `help wanted` issues drawn from this roadmap (#28–#35), GitHub Discussions for questions and ideas.
- [x] Project site and deploy shortcuts. *`pages.yml` publishes [the site](https://tironiluca.github.io/hvac-erp/)
  from `main`: a landing page (`docs/site/`), the roadmap dashboard and an API reference rendered from
  the OpenAPI document. *Deploy to Render* button (`render.yaml`); each
  release pushes the API image to `ghcr.io`; an OpenSSF Scorecard badge.*
- [x] Try-it demo on the project site: the SPA with an in-browser API over invented data. ([#129](https://github.com/tironiluca/hvac-erp/issues/129))
  *[`/demo/`](https://tironiluca.github.io/hvac-erp/demo/) is the `demo` build: an in-browser API
  (`frontend/src/app/demo/`) over the API's own answers to the demo seed, recorded by
  `DemoDataExport` into `frontend/demo/data.json`; edits last for the visit; PDFs, uploads and the
  ERP need the server. README, *Try-it demo*.*
- [x] Link check in CI: *Markdown links* (`.github/scripts/check-links.mjs`, no dependencies) fails
  on a relative link to a missing file or a `#anchor` with no matching heading; external links are
  not fetched (they fail for reasons outside the repository).
- [x] `CONTRIBUTING.md` (workflow, pointing at `CLAUDE.md` for the rules rather than copying them),
  `SECURITY.md` (private reporting through GitHub, scope, the protection layers) and `CHANGELOG.md`
  (by day, since `main` deploys continuously, with a *Deployment* line per day; a line under
  *Unreleased* in every PR).

## 10. Further modules

Smaller than §11–§19 or dependent on them. Roughly in priority order.

- **Staff planning** — working hours and requests for leave that someone approves. *Leave itself is entered under
  Days off and counts in the field calendar's conflict check (§14).*
- **Incentive paperwork tracking** — schemes are priced today (§4) but the practice behind them is
  not followed: per scheme, a checklist of required documents and a deadline as data; per quote, the
  checklist's state, uploaded documents (§18 archive) and a reminder before the deadline.
- **Customer portal** — a signed-in area for the customer on top of the acceptance link of §13:
  their quotes and documents, appointment dates, unit list and warranty (§16), "book a maintenance
  visit", "report a fault" (creates a repair in `New`). Its own Supabase role and RLS policies.
- **Product offers / promotions** — time-boxed price or bundle rules on catalogue rows; stock-aware
  once §19 exists.
- **Imports and exchanges**: client import (CSV / Excel) with a dry run and duplicate detection,
  price-list import and export (§12), an order-export interchange file for ERPs with no API (§5), a
  hand-off of payments to accounting / e-invoicing when the main ERP does not issue invoices (§22).
- **Sizing helper** — room by room (area, height, exposure, insulation, climate zone → suggested
  capacity) in the quote wizard, filtering units by `products.max_btu`; coefficients are data.
- **Support error report** — a support-facing error report on top of the structured logs and
  Sentry, keyed by the correlation id the SPA already shows.
- **Interactive in-app manual and helpers** — *low priority; after the screens it describes have
  settled (§8, §12–§15), so it is not rewritten twice.* What the user sees, not the developer docs
  of §9:
  - A **help centre** in the shell (a `?` in the toolbar and a `/help` route): one page per feature
    — clients, quote wizard and pricing, repairs, installations and calendar, F-Gas, settings and
    administration — searchable, filtered by the signed-in user's role so nobody reads about
    screens they cannot open.
  - **Contextual helpers** on the screens themselves: a help icon on non-obvious fields (pricing
    tiers, incentive kinds, VAT blends, F-Gas quantities) opening a short explanation in a tooltip
    or side panel, and a "help for this page" link that deep-links to the matching manual section.
  - **Guided tours**: a first-login walkthrough per role and an optional step-by-step tour of the
    quote wizard, highlighting each control in turn; skippable, resumable, "don't show again"
    remembered per user; replayable from the help centre.
  - Useful **empty states** ("no quotes yet — create your first") and a "what's new" panel after a
    release, fed from `CHANGELOG.md` (§9).
  - Content as Markdown per language in the SPA's assets, translated like the rest of the UI
    (Transloco), with screenshots from §9's Playwright script so they stay current; generic and
    company-agnostic — a deployment's own procedures can be added as data later, not in code.
  - Steps: help-centre shell and content format → contextual help icons on the quote wizard →
    tours → remaining features → a CI check that every help key exists in every language.

## 11. Security and access hardening — do first

Found by reading the code against a live-deployment threat model. Each item names where it lives.

**Findings**
- ✅ *Fixed with §6.* **Anyone who could sign in became Sales.** Sign-in inserted an `AppUser`
  with role `Sales` for every valid Supabase token it had not seen, and every RLS read policy was
  `USING (true)` for `authenticated`. With sign-ups enabled on the Supabase project, the
  publishable key in the SPA bundle was enough to register, read every table through the Data API
  and write through the API. Now a new identity gets a profile and no access, and every policy
  asks for a membership.
- ✅ *Fixed — once the bucket is made private (§21).* **Customer documents were public and
  enumerable.** Storage returned `/object/public/…` URLs and the README asked for a public
  bucket: a quote PDF lived at `quotes/{id}/preventivo-{number}-v{version}r{revision}.pdf` —
  sequential ids, no secret — with name, address, tax code and prices on it. Now rows keep a
  path, and a link that works for ten minutes is issued to someone who can read the record.
- ✅ *Fixed.* **Uploads were not checked.** Quote attachments accepted any content type up to
  20 MB and stored the client-supplied type; deleting an attachment removed the row and left the
  file. Now the type is read from the bytes (photos and PDF only) and the file goes with the row.
- ✅ *Fixed.* **A quote could be deleted from under its order.** `QuoteService.DeleteAsync` had no
  guard; the ERP export row cascaded away with the quote, so an order the ERP held lost its trace
  here, and a scheduled installation blocked the delete only as a generic foreign-key 400.
- ✅ *Fixed.* **F-Gas records could be deleted** although they are compliance evidence. Now a wrong
  one is voided with a reason and stays, and a quote or repair that has records is not deleted.
- ~~No rate limiting, HSTS or forwarded-header handling~~ — done, see *Edge* below; anonymous
  requests are limited only once a deployment sets `Edge__ForwardedHops` (§21).
- ✅ *Fixed.* **No audit trail beyond status events**: who changed a price, a client's data or a
  role was not recorded. Now it is (`audit_entries`, Settings → Company → Audit log).
- ✅ *Export fixed; erasure open.* **No way to export or erase one customer's personal data on
  request.** A client's data can now be exported; anonymising waits on what must be kept (§22).
- ✅ *Fixed.* **Quote numbers raced**: `QuoteNumberingService` takes `MAX(number) + 1` in
  application code, so two simultaneous first quotes collided on the unique index and one user got a
  409 for a number they never typed; two quotes for one client at once could collide on the revision
  the same way. Now numbering and the insert run under the store's lock.

**Design**
- **Access is granted, never assumed.** `users.status` (`Invited` / `Active` / `Disabled`); the
  claims transformation adds a role only for `Active` rows and no longer inserts. An unknown or
  disabled identity gets 403 on everything except `GET /api/me` (which says "no access yet"). RLS
  read policies become `current_app_role() IS NOT NULL` and `current_app_role()` returns null unless
  the row is `Active`. The first admin comes from `Bootstrap:AdminEmail`, honoured only while no
  admin exists.
- **Invitations**: an admin invites by e-mail through the Supabase Auth admin API (the API already
  holds the service-role key), choosing the role and the linked installer / operator. Login gains
  "forgot password" and optional TOTP; admins can be required to enrol.
- **Private storage**: bucket private, rows store the object **path**, the API hands out signed
  URLs that expire in minutes (`GET /api/quotes/{id}/pdf-url`, same for repairs, installations,
  attachments). Branding assets stay public under their own prefix or bucket. Migration: strip the
  public base URL from stored values, with a working `Down`.
- **Uploads**: content-type and extension whitelist (images, PDF), size cap, type sniffed from the
  bytes, never trusted from the header; storage object deleted with its row and when the parent is
  deleted.
- **Deletes with consequences become cancellations**: a quote that is confirmed, exported or
  scheduled is cancelled (§13), not deleted; an F-Gas record is voided by a correcting entry (§17).
- **Edge**: ASP.NET rate limiter (per user, tighter per IP on anonymous routes), HSTS, forwarded
  headers for the proxy, `MockErp:Enabled` refused in Production unless explicitly forced.
- **Audit and privacy**: `audit_entries` (who, when, entity, key, changed columns as `jsonb`)
  written by a `SaveChanges` interceptor for a whitelist of entities, append-only, Admin-read;
  `GET /api/clients/{id}/export` (everything held about one person) and an anonymise action that
  blanks identity fields while keeping the fiscal records the law requires.
- **Numbering**: number, version and revision are read and claimed under one per-store lock, a
  Postgres transaction-level advisory lock: a failed insert skips no number (a sequence would) and
  it needs no table or migration.

**Steps**
- [ ] §21 today, no code: sign-ups off; Data API off or `public` removed from its exposed schemas
  (the SPA uses Supabase for Auth and Storage only).
- [x] Access is granted, never assumed (done as part of §6, with memberships in place of a status
  column): no auto-provisioning, `Bootstrap:AdminEmail`, a member-only default policy, `users.is_active`
  to disable a person, RLS policies that give nothing without a membership; tests for the
  unknown-identity path at every layer.
- [x] Invitations by e-mail, "forgot password" and the set-password page (§6).
- [x] Optional TOTP: anyone can set up an authenticator app under **Security** (user menu); from
  then on a password-only (`aal1`) session gets nothing from the API but a 403 `{ "mfa": "verify" }`
  and the SPA asks for the code (`/auth/mfa`). `Auth:RequireMfaForAdmins` makes it compulsory for
  tenant Admins and platform administrators (`{ "mfa": "enrol" }` until they set one up). Whether
  someone has a factor is read from Supabase's `auth.mfa_factors` at sign-in resolution and cached
  with the rest of the access.
- [x] Private documents: rows store the object's path (migration `PrivateDocumentStorage`, which
  strips the public prefix from stored URLs); `GET …/pdf-url` and `GET …/attachments/{id}/url`
  issue a signed link per click; the SPA opens documents through them. Branding assets, public by
  nature, moved to their own public bucket (`Supabase:PublicBucket`). **The bucket itself is
  flipped by the operator — §21.**
- [x] Attachment uploads: the type is read from the file's bytes (photos and PDF only), the
  client's content type is ignored; deleting an attachment deletes its file.
- [x] Quote delete guards: refused while an installation is scheduled or once the order is in the
  ERP. A draft, or a confirmed quote nothing depends on, can still be deleted until §13 brings
  *Cancelled*.
- [x] Deleting a quote, repair or installation deletes its PDF and attachment files.
- [x] F-Gas records are voided, not deleted. ([#73](https://github.com/tironiluca/hvac-erp/issues/73)) *Done:
  `f_gas_record_voids` (migration `FGasVoids`: who, when, why; one per record), `POST
  /api/fgas-records/{id}/void` in place of the delete, totals without the voided records, row-level
  security without update and delete, and no delete of a quote or repair that has records.*
- [x] Rate limiter, HSTS, forwarded headers, mock-ERP production guard (`Edge` section,
  `HvacErp.Api/Edge`). The proxy topology is a setting, `Edge:ForwardedHops`: unset, forwarded
  headers are ignored and anonymous requests are not limited, so a limiter keyed on the proxy's
  address can never throttle everyone at once. Signed-in callers are limited per user (600 / min),
  anonymous ones per client address (120 / min); `/health` never. HSTS outside Development. The
  mock ERP answers 404 in Production unless `MockErp:AllowInProduction` is also set.
- [x] Audit trail: `audit_entries` (migration `AuditTrail`; tenant-owned, RLS shape
  `AdminReadOnly`: the company's Admin reads, nobody writes through the Data API). `AppDbContext`
  records a change only when a person is behind the save (`ICurrentUser.Id`; seeding and workers
  write nothing), for the whitelist in `AuditedEntities`: access, settings, the catalogue and clients
  on every change, quotes, repairs, installations and F-Gas records when deleted. Each entry keeps
  who, when, the record and key, and the changed properties as `jsonb` (old / new, text cut at 500
  characters); a secret (the ERP API key) or a document column is recorded only as changed. The
  entries are written in the same transaction as the change, so neither commits without the other.
  Viewer: **Settings → Company → Audit log** (`GET /api/audit-entries`, Admin; filters by record,
  action and key, search by person or key, newest first). Done in the `SaveChanges` override rather
  than an EF interceptor, because it needs the tenant rules applied first and the generated keys after.
- [x] Client data export: `GET /api/clients/{id}/export` (Admin) returns the registry entry and
  every quote (lines, history, attachment names), order sent to the ERP (payload as sent), repair,
  installation and F-Gas record naming the client. Store-owned records are filtered to the caller's
  stores, so it is refused while some of the company's stores are outside the caller's view; the
  SPA asks without the selected store (`EVERY_STORE`). Each export is logged as an `Exported` entry
  (migration `AuditExportedAction` widens the action's check constraint). Client dialog → *Export
  data* saves it as JSON.
- [x] An audited save of an access row (members, stores…) runs in a transaction that commits after
  its entries: `AccessChangeInterceptor` now clears the access cache again at that commit or
  rollback, so an answer cached in between cannot outlive the change.
- [ ] Anonymise a client: blank identity and contact fields while keeping the fiscal records the
  law requires, and blank that client's values in `audit_entries` (the trail keeps that it changed,
  not what). What to keep, for how long, and what happens to issued PDFs and photos is the §22
  question *Erasing a client*. ([#74](https://github.com/tironiluca/hvac-erp/issues/74))
- [x] Quote numbering per store without races: `QuoteService.CreateAsync` numbers and inserts inside
  `IAppDbContext.BeginExclusiveAsync(ExclusiveScope.QuoteNumbers, storeId)` — a transaction holding
  `pg_advisory_xact_lock`, which waits across API instances and is released by the commit. Pricing
  stays outside the lock. `QuoteNumberingPostgresTests`: eight first quotes at once get 1…8, eight
  quotes for one client and unit get revisions 0…7 (both fail without the lock). Later series (§13
  duplicates, §19 documents) take their own `ExclusiveScope`.
- [x] Dependency and secret scanning in CI (`.github/workflows/security.yml`, also weekly): NuGet
  advisories (`dotnet list package --vulnerable --include-transitive`), npm advisories
  (`frontend/scripts/audit-check.mjs` — production dependencies without exceptions, tooling with
  dated exceptions in `frontend/audit-allowlist.json`) and gitleaks over the whole history
  (`.gitleaks.toml`), each failing on high / critical. To start green the Angular packages moved
  to the latest 21.2 patch (router SSR advisories) and the vulnerable transitive tooling packages
  to their fixed versions. The last exception (`tar`, through `@angular/cli`'s `pacote`) went with
  the Angular 22 upgrade (§20): the list is empty.

## 12. Administration — users, catalogue and reference data in-app

Goal: nothing a business changes in normal operation needs SQL or a release.

**Today** — members, stores, companies, installers, operators, client sources, product types,
service items, extra types, incentive schemes, price lists (with their discount ladder) and the
structural lookups have their screens (below). The API has no write endpoint for products: `seed` and
the CSV import are their only writers. RLS already limits the table to Admin writes, so the screen
adds no new policy shape.

**Screens** (all `AdminOnly`, all on the §8 data table)
- **Members** (§6, §11): the tenant's members — invite, role, stores, linked installer, disable;
  for a platform administrator, tenants and their stores.
- **Catalogue**: products (every field of `Product`, photo, active flag), price lists with their
  discount ladder, service items (engine-read `code` rows are protected from deletion and
  re-coding), extra types.
- **Incentive schemes** (from §4): a form per `kind` showing only that kind's parameters, with a
  worked example recomputed live by the same code as the wizard preview.
- **People**: installers and crews (drag installers between crews), operators.
- **Lookups**: labels, colours, order and active flag of statuses, VAT options, day slots,
  departments, client sources. Codes are immutable; a code the engine branches on cannot be
  deactivated.
- **Price-list import**: Excel / CSV upload → dry run showing added / changed / deactivated rows
  and the price delta → apply in one transaction; export in the same layout.

- **Compatibility matrix**: which indoor units (splits) an outdoor unit accepts, and in which
  combinations. *In place, entered by hand or from a file; an outdoor unit without one is still checked on refrigerant and power
  only.*
  - Manufacturers publish it per outdoor unit, in PDF data books: the indoor models it accepts, how many
    at once, and a table of the size combinations allowed, with the capacity of each.
  - So as data: per outdoor unit, the most indoor units it takes; the indoor units it accepts (outdoor
    row, indoor column); the combinations by size; and where that comes from (document, edition, page).
  - An outdoor unit with a matrix is checked against it, on the server and in the wizard's preview, and
    the wizard offers only what still fits. One without keeps today's two checks, so the matrix can grow
    brand by brand.
  - Filled by hand, from a CSV / Excel file with a dry run like the price lists', or read from the
    manufacturer's PDF (§22). What is read is a draft beside its page: nothing counts until someone in
    the company has confirmed it.

**Rules that come with it**
- **Deactivate, never delete** anything a quote references (the foreign keys already `RESTRICT`).
- **Price history**: `product_prices` (product, valid from, price columns) so a catalogue change is
  dated; a new price list can be loaded ahead of its start date.
- **Reprice policy** (§22): saving a draft re-reads service-item and extra prices from the
  catalogue (`QuoteService.ApplyRequestAsync`), so an old draft silently changes price after a
  catalogue edit. Keep each line's snapshot until the user presses *Reprice*, and show "prices as
  of {date}" on the quote.
- Cached lookups: the SPA re-fetches a lookup when an admin saves it (a SignalR "lookups changed"
  message is enough).

**Steps**
- [x] Tenants, stores and members screens (with §6 and §11). *Done: the settings tree (deployment →
  company → store), with the companies, stores and members screens.*
- [x] Installers, operators and client sources. *Done: Settings → Company → Reference lists, one
  paged screen per list on `/api/admin/{installers,operators,client-sources}` (`AdminOnly`), with an
  `active` flag on each entry (migration `ReferenceListsActive`). Deleting an entry a record names
  is refused (409) — it is retired instead, and pickers offer only active entries plus the one a
  record already names; the API refuses a newly chosen retired entry (400).*
- [x] Generic editor for the structural lookups (labels, colours, order and active flag of
  statuses, VAT options, day slots, departments). They are shared by every company and the SPA
  translates them by code, so this is a platform administrator's screen. *Done: Settings →
  Deployment → Lookups, on `/api/platform/lookups/{kind}` (platform administrator; no migration —
  the RLS already let only a platform administrator write). Codes are fixed; the codes the
  application relies on (`StructuralLookupService.RequiredCodes`) cannot be retired. A retired row
  stays in `/api/lookups/*` with `active` false and on the records that use it, the pickers offer it
  only to them, and the API refuses one newly chosen (400). The label is what PDFs and the ERP
  export print; screens keep naming codes through translations. Lookups are not audited (the audit
  log is per company).*
- [x] Crews board: drag installers between crews or use the keyboard move menu under Settings → Company. ([#33](https://github.com/tironiluca/hvac-erp/issues/33))
- [x] Product types, service items, extra types, price lists and their discount ladder. *Done:
  Settings → Company → Catalogue, on `/api/admin/{product-types,service-items,extra-types,price-lists}`
  (`AdminOnly`, migration `CatalogueAdmin`: `active` on service items, one index per list). Service
  items and extra types are retired, not deleted, once a quote or repair names them, and a quote or
  repair cannot be newly given a retired one (400); a coded service
  item the pricing reads keeps its code and stays active; an extra type's code is fixed once added;
  product types and price lists are deleted only when nothing names them.*
- [x] Products (every field, photo, active flag) on the same screens. ([#75](https://github.com/tironiluca/hvac-erp/issues/75)) *Done:
  Settings → Company → Catalogue → Products, on `/api/admin/products` (`AdminOnly`, no migration),
  filtered by type of unit, price list and status. A product on a quote is retired, not deleted, and
  a quote cannot be newly given a retired one (400). The photo is a private file behind a signed link.*
- [x] Price history of the products. ([#75](https://github.com/tironiluca/hvac-erp/issues/75)) *Done:
  `product_prices` (migration `ProductPriceHistory`) gets a row whenever a product is added or one of
  its prices changes, whoever does it (screen, import, seed), and starts with the prices of the day the
  migration runs; shown at the end of the product's form. The API alone writes it. The same migration
  indexes the products list's default order. Loading a price list ahead of its start date is left to
  the price-list import (#77).*
- [x] Incentive schemes editor. ([#76](https://github.com/tironiluca/hvac-erp/issues/76)) *Done:
  Settings → Company → Catalogue → Incentive schemes, on `/api/admin/incentive-schemes` (`AdminOnly`,
  no migration): a form per calculation with a worked example from the wizard preview's own functions.
  Code and calculation are fixed once added; the customer's share of an invoice discount is fixed once
  a quote carries it, because saved quotes read it from the scheme.*
- [ ] Price-list import / export; reprice policy. ([#77](https://github.com/tironiluca/hvac-erp/issues/77))
- [x] Compatibility matrix: the tables, its screen under Settings → Company → Catalogue, the check on quotes
  and the wizard's choice of units. *Done: Settings → Company → Catalogue → Compatible units, on
  `/api/admin/unit-matrices` (`AdminOnly`, migration `UnitMatrices`). Combinations can be pasted one a line, and an
  outdoor unit can start from another's. A quote that does not fit is neither saved nor confirmed; copies of older
  quotes are still made. No lists are supplied: each company enters those of the units it sells.*
- [ ] The power check of an outdoor unit without a matrix compares the indoor units' `power` with its `max_btu`. Neither
  field says its unit in the form or in the CSV import, and a line's quantity is not counted: with kW in one and BTU
  in the other, as in the demo data, it never refuses anything. Give both a unit, then count the quantity.
- [x] Compatibility matrix from a CSV / Excel file, with a dry run and the document it comes from. *Done: "Import
  from a file" on the same screen (`POST /api/admin/unit-matrices/import`), all or nothing, and "Download" in the same
  layout. `UploadedTable` reads the first sheet of an `.xlsx` or a CSV; the price-list import (#77) can use it.*
- [ ] Compatibility matrix read from a manufacturer's PDF into a draft to confirm (needs the answer in §22).

## 13. Quote lifecycle — from enquiry to money

Goal: the quote list tells the truth about the pipeline, and the steps around a quote (sending it,
chasing it, getting a yes, collecting the deposit) happen in the product.

**Today** — four statuses (`Draft`, `SurveyDone`, `Recalled`, `Confirmed`) and any transition is
accepted; a quote that will never close stays open forever, so the dashboard's pipeline and "oldest
open" only grow. A recall stores a note and, if wanted, a follow-up with the day to call again.
*New revision*, *New version* and *Duplicate* are actions on a quote; one made from scratch is still numbered by "same client, same
outdoor unit" (`QuoteNumberingService`). `ManualDiscount` is unbounded and no cost is stored, so margin is unknown.
Nothing records a payment.

**Design**
- **State machine** (settles a §22 question): `Draft → SurveyDone → Sent → Confirmed`, with
  `Recalled` as a repeatable event rather than a state, and the exits `Lost`, `Expired`,
  `Cancelled`. Allowed transitions are a `quote_status_transitions` table (from, to, required role)
  enforced in `QuoteService`; statuses stay lookup rows. `Lost` requires a reason from a
  `quote_lost_reasons` lookup.
- **Validity**: `valid_until` (default from a setting, printed on the PDF); a daily job moves
  overdue `Sent` quotes to `Expired`; reopening is a new revision at current prices.
- **Follow-ups**: `quote_follow_ups` (due date, note, owner, done at). A recall creates one; "my
  follow-ups today" on the dashboard; a daily digest by e-mail (§18).
- **Explicit versioning**: *Duplicate*, *New revision* (same number / version) and *New version*
  (an alternative for the same client) as actions; a side-by-side comparison of two revisions; the
  PDF can print up to three versions as options on one page.
- **Send and accept**: *Send to customer* e-mails the PDF (§18) with a link to a tokenised public
  page: the quote, *Accept* (typed name + a code sent by e-mail or SMS) or *Ask a question*.
  Acceptance stores who / when / IP / document hash and confirms the quote through the same
  `ConfirmAsync` path (ERP outbox included). The token is single-purpose, expiring and
  rate-limited.
- **Survey as an appointment**: a site survey is scheduled on the calendar (§14) with a surveyor
  (answers "a surveyor distinct from the agent" in §22); completing it sets `SurveyDone`.
- **Payments**: `quote_payment_terms` (deposit % / balance, as data) → `quote_payments` (date,
  amount, method lookup, reference, recorded by); outstanding balance on the quote and the client;
  a receipt PDF. This is collection tracking, not invoicing (§22).
- **Margin and discount control**: `cost` on products and service items; margin per quote visible
  to Admin; a discount above a per-role threshold needs an Admin approval (`quote_approvals`)
  before the quote can be sent. Pricing changes follow the rule: Application tests plus
  `quote-price-estimate.ts` kept in step.
- **Free-text lines**: an ad-hoc priced line and a memo printed on the PDF (two more §22 fields),
  flagged in the ERP order as off-catalogue.

**Steps**
- [ ] Transition table + enforcement + `Sent` / `Lost` / `Expired` / `Cancelled`, lost reasons,
  `valid_until` and the expiry job; delete guard from §11. ([#78](https://github.com/tironiluca/hvac-erp/issues/78))
- [x] Follow-ups + dashboard tile. ([#79](https://github.com/tironiluca/hvac-erp/issues/79)) *Done:
  `quote_follow_ups` (day due, note, owner, done at and by), added by a recall with a day to call
  again or by hand, for oneself or a colleague of the quote's store; *My follow-ups* on the dashboard
  and a *Follow-ups due* filter on the quotes ([features.md](features.md#follow-ups)). The daily
  digest by e-mail comes with the outbox (§18, #111).*
- [x] Duplicate / new revision / new version actions, comparison view. ([#80](https://github.com/tironiluca/hvac-erp/issues/80)) *Done:
  `POST /api/quotes/{id}/revisions`, `/versions` and `/duplicates` make a draft at today's prices in
  the original's store, `GET …/series` lists a number's versions and revisions, and
  `/quotes/{left}/compare/{right}` shows two side by side ([features.md](features.md#versions-revisions-and-duplicates)).
  The design's PDF with up to three versions on one page is not built.*
- [ ] Send by e-mail and the acceptance page (after §18). ([#81](https://github.com/tironiluca/hvac-erp/issues/81))
- [ ] Payment terms, payments, receipt PDF. ([#82](https://github.com/tironiluca/hvac-erp/issues/82))
- [ ] Costs, margin, discount approval. ([#83](https://github.com/tironiluca/hvac-erp/issues/83))
- [ ] Ad-hoc line and memos. ([#84](https://github.com/tironiluca/hvac-erp/issues/84))

## 14. One field calendar — installations, repairs, surveys

Goal: one place answers "who is where, when" and refuses a plan that cannot work.

**Today** — installations and repair visits are one table, `appointments`, and one calendar, which
filters and moves both and books the jobs still to plan from a list beside it; time can also be reserved
without a job. An installation can take several days, and a quote can have several; a repair visit has one
installer, a date and an optional time band. Booking someone twice is a warning the planner confirms, enforced by the API (`ScheduleConflicts`),
and repair visits can be changed and removed. Each says how far it is, from planned to done or not done and why;
what was not done is to plan again. The dashboard has today's jobs.

**Design**
- **`appointments`** replaces the two shapes: type (`Installation` / `Repair` / `Revision` /
  `Survey` / `Block`), parent (quote or repair), start day + slot, **duration in half-days**, crew
  or individual installers, status (`Planned` → `EnRoute` → `InProgress` → `Done` / `NotDone` with
  a reason), notes, concurrency token. *In place with `Installation`, `Repair` and `Block`, the duration and the
  status; the other types come with the steps that use them.*
- **Several appointments per job**; the first estimate of duration comes from the quote (units,
  ducted outlets, extras) through coefficients held as data. *In place; each company enters its own hours.*
- **Conflicts**: overlapping bookings of an installer, leave, and public holidays are a warning the planner must
  confirm, enforced server-side so the SignalR drag path cannot skip it. *In place; the holidays are each company's
  own, not the deployment's, since two companies need not close on the same days.*
- **Views**: the existing crew week grid and month view gain a type filter and colour, a day
  view, a per-installer view, and an "unscheduled" side list (confirmed quotes with no
  appointment, open repairs with none) to drag from.
- **Zones**: group and sort the unscheduled list by city (*in place*; addresses have no postcode of their own); an
  optional map and travel-time hint through a geocoding port (`None` by default, provider by configuration).
- **Feeds**: a private ICS URL per installer (*in place*); customer confirmation and day-before reminder (§18).
- The hub is renamed from installations to calendar; its contract stays versioned for old tabs. *Done; the
  old address and messages go with the next release (step below).*

**Steps**
- [x] Conflict rules on today's tables; repair visits editable. (first part of
  [#85](https://github.com/tironiluca/hvac-erp/issues/85)) *Done: a double booking is refused with what is in the way
  until the planner accepts it, on the calendar, the installation form and repair visits; bookings in the
  company's other stores count; two planners at once cannot both slip through. No migration.*
- [x] `appointments` + migration, installations and repair visits on it, the conflict rules carried over.
  ([#85](https://github.com/tironiluca/hvac-erp/issues/85)) *Done: installations keep their ids, visits get new
  ones; the replaced tables are views for one release, so the previous one works during the deploy and
  after a rollback.*
- [ ] Drop those views (`scheduled_installations`, `installation_installers`, `repair_schedule_entries`) and
  `write_repair_schedule_entry()`, once a dated release has the `Appointments` migration (*v2026.12.20*, the newest,
  still uses the old tables, and CI's *Release upgrade* holds us to it); with them what the
  calendar of that release still used: `GET /api/installations/calendar`,
  `PATCH /api/installations/{id}/schedule`, the hub's `/hubs/installations` address and its
  `InstallationChanged` / `InstallationDeleted` messages.
- [x] Repair visits on the calendar: one feed and one move for every type (`/api/appointments`), a type
  filter and colour, live updates for visits. (first part of
  [#86](https://github.com/tironiluca/hvac-erp/issues/86)) *Done: a visit sits under the time bands of its
  installer's crew; dropped on another crew's row it asks who goes. No migration.*
- [x] The unscheduled list beside the calendar, to drag from: confirmed quotes without an installation, open
  repairs without a visit. (second part of [#86](https://github.com/tironiluca/hvac-erp/issues/86)) *Done: searched,
  sorted by urgency and wait, by date or by city; a* Schedule *button plans without dragging. No migration.*
- [x] Appointments longer than one time band, more than one per quote, a time band for a repair visit. (third
  part of [#86](https://github.com/tironiluca/hvac-erp/issues/86)) *Done: a job lasts up to 14 days and shows on each
  of them; the double-booking warning checks every day; planning a second installation for a quote is a
  choice, not an accident. Migration `AppointmentLength`.*
- [x] `Block`: time reserved without a job. (last part of
  [#86](https://github.com/tironiluca/hvac-erp/issues/86)) *Done:* Reserve time *on the calendar says what for, when
  and whose; it counts for double bookings like an installation. No migration: the database has accepted the
  type, and the previous release ignored it, since `AppointmentLength`.*
- [x] Appointment status and completion; dashboard "today" tile. ([#87](https://github.com/tironiluca/hvac-erp/issues/87))
  *Done: planned, on the way, in progress, done, or not done with the reason, which frees the crew and puts the
  job back among those to schedule; what is over keeps its time and crew. Installers have no accounts yet, so
  Sales and Admin set it. Migration `AppointmentStatus`.*
- [x] Holidays and leave in the conflict check. (first part of
  [#88](https://github.com/tironiluca/hvac-erp/issues/88)) *Done:* Days off *on the calendar holds the company's
  holidays and closures and its installers' leave, which has no reason; the calendar shows them, and planning on
  them asks first. Migration `DaysOff`.*
- [x] Duration estimate from the quote: units, ducted outlets and extras, through coefficients held as data. (last part
  of [#88](https://github.com/tironiluca/hvac-erp/issues/88)) *Done: a company enters its crews' hours under*
  Installation times*, and an extra's on the extra; the jobs to schedule show the estimate and planning starts from
  it. No hours are supplied, so there is no estimate until they are entered. Migration `InstallationDuration`.*
- [x] ICS feeds. (first part of [#89](https://github.com/tironiluca/hvac-erp/issues/89)) *Done: an Admin gives an
  installer a private address, which the calendar of their phone reads; it can be replaced and removed. Whole-day
  events with the time band in the title, without the client's phone or the notes. Migration `CalendarFeeds`.*
- [x] Zones. (second part of [#89](https://github.com/tironiluca/hvac-erp/issues/89)) *Done: ordered by city, the jobs to
  schedule stand under the name of each city with how many it has, the most pressing first. No migration.*
- [ ] Optional geocoding port, for a map and travel times. (last part of
  [#89](https://github.com/tironiluca/hvac-erp/issues/89)) *Waits for the choice of a provider (§22).*
- [ ] **Route optimisation**: after the duration, availability and zones/geocoding steps above (#86,
  #88, #89), suggest a daily multi-stop route for a crew or installer. Respect fixed bookings, appointment
  windows and leave, compare estimated travel, and preview changes for explicit dispatcher confirmation.
  An optional routing provider is disabled by default; recheck conflicts and concurrent edits before
  applying changes. ([#171](https://github.com/tironiluca/hvac-erp/issues/171))

## 15. Technician mobile app (PWA)

Goal: the crew works from a phone — no printed work order to bring back and retype.

**Today** — field staff have no place in the product: the roles are Admin / Sales / Warehouse,
`AppUser.InstallerId` exists but nothing reads it, and the installation PDF prints empty signature
boxes. Photos attach to quotes only.

**Design**
- **Role `Installer`**: sees only appointments assigned to the linked installer (API filter and
  RLS predicate), with the client's contact and address for those jobs and nothing else.
- **My day**: today's and tomorrow's jobs, tap to call or navigate, the work-order content, the
  floor-plan sketch read-only.
- **On the job**: start / stop (time on site), a checklist per job type (commissioning,
  maintenance, repair — templates are data), photos before / after, materials used (issues stock
  in §19), unit serials by camera barcode scan (creates the installed units of §16), an F-Gas entry
  (§17), notes, *could not complete* with a reason.
- **Sign-off**: customer signature on screen (the sketch component's canvas, single stroke set),
  rendered into a completion report PDF (a new `PdfDocumentType`, editable in the template editor)
  and e-mailed to the customer (§18).
- **Offline-tolerant**: service worker, the day's jobs cached, mutations queued with an
  idempotency key and replayed; photos uploaded in the background. Conflicts resolve "server
  wins, show me" — a technician never plans.
- Same Angular app, a `features/field/` area with its own shell, installable; no app store.

**Steps**
- [x] Individual technician sign-in chosen, with assignment-only access in the dedicated role.
- [x] Installable online-first Angular shell (manifest, icons, network-only worker and generic offline page).
  No customer/job data or mutations cached; field routes and role activation wait for authorization.
- [ ] `Installer` role, policies, RLS predicates, authorization matrix entries. ([#90](https://github.com/tironiluca/hvac-erp/issues/90))
- [ ] My day + job detail (online). ([#91](https://github.com/tironiluca/hvac-erp/issues/91))
- [ ] Checklists, photos on appointments, time on site. ([#92](https://github.com/tironiluca/hvac-erp/issues/92))
- [ ] Signature + completion report PDF + e-mail. ([#93](https://github.com/tironiluca/hvac-erp/issues/93))
- [ ] Offline queue and background upload; Playwright run on a phone viewport. ([#94](https://github.com/tironiluca/hvac-erp/issues/94))

## 16. Installed equipment, warranty and maintenance contracts

Goal: the product remembers what was installed where, and turns that into planned, recurring work.

**Today** — after installation the trail ends. A repair names its unit as free text
(`Repair.Brand`) with an optional quote link; there is no serial number, warranty date or service
history. A client has one address plus a per-quote free-text installation address. Revisions exist
as a repair type but each is created by hand.

**Design**
- **Sites**: `client_sites` (address, city, postcode, access notes, contact on site). Quotes,
  repairs and appointments reference a site; the free-text installation address migrates into it.
- **`installed_units`**: site, product (or free text for units installed by others), serial,
  installed on (from the completed appointment, §14), refrigerant and charge, manufacturer warranty
  end, extended-warranty end (from the quote's warranty scheme), status (active / replaced /
  removed), a QR label linking to the unit page.
- **Client page**: one view of a customer — sites, units, quotes, appointments, repairs, payments,
  F-Gas records, documents, messages — replacing the edit dialog as the place to land.
- **Repairs reference a unit**; the form shows warranty state and the unit's history. A warranty
  claim towards the manufacturer is tracked on the repair (reference, sent, answered) — the
  `AssistanceRequested` / `AssistanceContacted` statuses already model the conversation.
- **Maintenance plans**: `maintenance_plans` (name, visits per year, price, what is included, as
  data) and `maintenance_contracts` (client, units covered, start, renewal date, price, status). A
  daily job creates the next `Revision` repair a configurable number of weeks before it is due and
  drops it in the unscheduled list (§14); renewal reminders go to the customer (§18).
- **Campaigns**: "units installed more than N months ago with no visit since" as a saved filter
  that produces a call list or a batch of offers — the pre-season service drive.

**Steps**
- [ ] Sites; address migration from clients and quotes. ([#95](https://github.com/tironiluca/hvac-erp/issues/95))
- [ ] Installed units, created at job completion; QR label PDF; unit page. ([#96](https://github.com/tironiluca/hvac-erp/issues/96))
- [x] Client page. ([#97](https://github.com/tironiluca/hvac-erp/issues/97)) *Done: `/clients/{id}`
  ([features.md](features.md#client-page)) with contact details, appointments, quotes, repairs, F-Gas
  records and documents, reached from the list, the global search, quotes and repairs. The steps that
  add sites, units, payments (§13) and messages (§18) each add their panel to it.*
- [ ] Repairs linked to units; warranty state and claim tracking. ([#98](https://github.com/tironiluca/hvac-erp/issues/98))
- [ ] Plans, contracts, the generator job, renewal reminders. ([#99](https://github.com/tironiluca/hvac-erp/issues/99))
- [ ] Campaign filters. ([#100](https://github.com/tironiluca/hvac-erp/issues/100))

## 17. F-Gas compliance register

Goal: the refrigerant records satisfy an inspection and the product tells the company when a check
is due.

**Today** — `FGasRecord` holds a refrigerant of the shared list, an operation, kilograms, tonnes of
CO₂ equivalent, a leak check's result, the technician and the certificates valid that day, attached
to a quote or a repair. There is no unit. A wrong record is voided with a reason. A register page
lists them all, with kilograms and CO₂ equivalent per gas.

**Design**
- **`refrigerants`** lookup (done; code, label, GWP, flammability class, active) replacing the free
  text; CO₂-equivalent = kilograms × GWP, stored with the record so a later GWP revision does not
  rewrite history.
- **Record types**: initial charge, top-up, recovery, leak check (with result), repair of a leak,
  decommissioning; each against an **installed unit** (§16), with the technician, their personal
  certificate and the company certificate (number + expiry on installers and on the company;
  expiry reminders).
- **Append-only** (done, §11): a wrong record is voided by a correcting entry; RLS drops update and
  delete.
- **Leak-check schedule**: the bands by tonnes of CO₂-equivalent and their intervals are lookup
  rows (the EU regulation sets them, with longer intervals where a leak-detection system is
  fitted); a job computes each unit's next due date and creates the visit like a maintenance
  revision.
- **Cylinders**: `refrigerant_cylinders` (gas, serial, purchased kg) and a movement per record, so
  purchased − charged + recovered reconciles per gas and period.
- **Register page**: filter by period, gas, technician, client, unit; totals in kg and CO₂e;
  export (CSV / PDF) and a per-country national-register adapter behind a port like the ERP
  connector — the format is a deployment setting, not code in the domain. The first adapter is
  Italy's (see *Italy — Banca Dati F-gas integration* below).
- **Documents**: an F-Gas report per intervention for the customer (template type in the editor).

**Italy — Banca Dati F-gas integration**

Italian certified companies must communicate every intervention on equipment containing
fluorinated gases to the national *Banca Dati gas fluorurati*, run by the Chambers of Commerce
(portal `bancadati.fgas.it`, reporting area `interventi.fgas.it`), **within 30 days**:
installation, first leak check, leak checks, maintenance and repair, decommissioning. Today a
technician retypes each intervention on the portal; the goal is that the product prepares the
communication from the records it already holds, the company uploads it in one step, and the
product tracks what is communicated, what is due and what is late.

*How the portal works today* (public sources, 2019–2025; re-check before building — see §22):
- **No public API or web service.** Software integrates through **bulk XML import**
  ("Inserimento Massivo"): a file valid against the portal's **XSD**, which can be downloaded
  only from inside the portal. Validation is all-or-nothing: one error rejects the whole file.
- After an import the portal offers a **summary XML** with the **unique code the Banca Dati
  assigns to each piece of equipment**, meant to be read back into the installer's software.
  Later interventions on the same equipment refer to it.
- A newer XSD version adds **recycled refrigerant** (with the make and model of the recovery
  equipment) and the **maximum charge of the circuit**, mandatory for installations; files made
  with older schema versions stay accepted.
- **Access is personal**: Registro F-gas credentials, SPID or CNS, after an enablement request
  signed digitally by the company's legal representative or a delegate. A server cannot sign in
  on the company's behalf — a person uploads the file.
- A wrong communication is **cancelled ("storno") and re-sent**, not edited.
- Legal basis: DPR 146/2018 (implementing Reg. (EU) 517/2014) still applies pending a national
  decree implementing Reg. (EU) 2024/573; newer sanction rules are reported for 2026 but
  unconfirmed.

*Design*
- **Port `INationalFGasRegister`** (country adapters, picked per tenant): build a submission file
  for a selection or a period, and import the portal's receipt (codes per unit and per
  intervention). The Italian adapter writes and reads the Banca Dati XML; a future adapter for a
  country with an API would push through an outbox like the ERP connector, with the same records
  and states.
- **What it needs from the data model**, most of it planned in §16 and §17:
  - *Operator* (the equipment's owner or holder): name, tax code / VAT number, address — from the
    client, with the installation site (§16 `client_sites`).
  - *Equipment*: type, brand, model, serial, refrigerant, **maximum circuit charge**, installed
    charge, CO₂-equivalent — from the installed unit (§16), created at job completion (§15).
  - *Intervention*: type, date, kg charged / added / recovered / recycled, leak-check result,
    recovery equipment — from the F-Gas record (§17).
  - *Who*: the **company certificate number** (per tenant) and the **technician's personal
    certificate number** (per installer), with expiry (§17).
  - *Back from the portal*: the **Banca Dati equipment code** on the installed unit, and the
    communication status on each record.
- **Communication state per record**: `ToCommunicate` → `InFile` (included in a generated file,
  the file kept in the document archive, §18) → `Communicated` (receipt imported, codes stored)
  → `Cancelled` (storno). A correction is a new record plus a storno of the old one — consistent
  with the append-only register.
- **Deadline tracking**: due date = intervention date + 30 days; a "to communicate" list per
  tenant on the register page and the dashboard, a reminder before the deadline and an overdue
  flag (§18). Generating the file is one click over everything due.
- **Validation before upload**: the generated file is validated against the XSD in the product,
  and a record missing a required field (serial, certificate number, maximum charge…) is listed
  with what to fix, so the all-or-nothing upload does not fail on the portal.
- **The XSD in the repository**: the schema in use is versioned in the repository (a public
  document) and the adapter targets one version at a time; a schema update is a code change with
  tests that validate sample submissions against it.
- **Tenancy**: files, codes and states are per tenant; each tenant uploads with its own SPID / CNS
  access. Roles: Sales / Admin generate files and import receipts.

**Steps**
- [x] Refrigerants lookup, record types, technician and certificates; migration of existing rows. ([#101](https://github.com/tironiluca/hvac-erp/issues/101))
  *Done: migration `FGasRefrigerants` with the lookups `refrigerants` (14 gases, editable by the platform
  administrator, who can add more) and `f_gas_record_types`, both shared by every company; the
  certificates on installers and on the company; operation and technician filters, CO₂ equivalent and
  recovered kilograms in the register ([features.md](features.md#f-gas-register)). `gas_type` keeps the
  gas as typed and `is_refill` is still written, for the previous release: drop `is_refill` in a later
  one. Reminders before a certificate expires wait for the notifications (§18); the lists already mark
  an expired one.*
- [x] Register page and exports; the nav entry gets its route. ([#102](https://github.com/tironiluca/hvac-erp/issues/102))
  *Done over the fields that exist: `/fgas` with period, gas, movement and store filters, kilograms per
  gas, CSV and Excel ([features.md](features.md#f-gas-register)). Technician and
  CO₂e came with #101, the unit comes with #103, the PDF with the F-Gas report.*
- [ ] Unit link (after §16), leak-check schedule and due job. ([#103](https://github.com/tironiluca/hvac-erp/issues/103))
- [ ] Cylinder ledger and reconciliation. ([#104](https://github.com/tironiluca/hvac-erp/issues/104))
- [ ] **Italy — prerequisites** (needs a company with portal access): download the current XSD
  and the user manual from the portal's bulk-import section, plus one real summary XML, and add
  the XSD to the repository; confirm the legal basis and the field rules (§22). ([#105](https://github.com/tironiluca/hvac-erp/issues/105))
- [ ] **Italy — data** (the company's and the technicians' certificates came with #101): maximum
  circuit charge and serial on installed units, Banca Dati equipment code on installed units, communication state and due date on F-Gas records; migration + RLS + tests. ([#106](https://github.com/tironiluca/hvac-erp/issues/106))
- [ ] **Italy — submission file**: `INationalFGasRegister` and the Italian adapter generating the
  XML for a selection or a period, validated against the XSD in the product, with a per-record
  "what is missing" report; Application tests on sample data validated against the schema. ([#107](https://github.com/tironiluca/hvac-erp/issues/107))
- [ ] **Italy — receipts**: import of the portal's summary XML, storing equipment codes and
  marking records communicated; storno flow for corrections. ([#108](https://github.com/tironiluca/hvac-erp/issues/108))
- [ ] **Italy — deadlines**: "to communicate" list and dashboard tile, reminders and overdue flag
  through the notification outbox (§18). ([#109](https://github.com/tironiluca/hvac-erp/issues/109))
- [ ] Revisit if the Chambers of Commerce publish an API: switch the Italian adapter to automatic
  submission through an outbox, keeping the same states. ([#110](https://github.com/tironiluca/hvac-erp/issues/110))

## 18. Notifications and document archive

Goal: the product talks — to staff and to customers — and keeps what it issued.

**Today** — nothing is sent to anyone. Generated PDFs overwrite the previous file at the same path
(`x-upsert`), so the document a customer was given cannot be shown again once the quote changes.

**Design**
- **Outbox**, same rule as the ERP (ARCHITECTURE: external calls go through ports and outboxes):
  `notification_outbox` written in the business transaction, sent by a worker with back-off.
- **Port `INotificationChannel`** per channel, chosen by configuration: e-mail (SMTP or a
  transactional API), SMS, a messaging-app business API; `None` by default. Credentials are
  deployment secrets.
- **Templates as data**: per event and language, subject + body with placeholders, edited by an
  admin with a preview; sender name and reply-to from branding.
- **Events — customer**: quote sent, appointment confirmed, reminder the day before, job completed
  with the report, payment receipt, maintenance due, contract renewal, leak check due.
  **Staff**: follow-ups due, urgent repair opened, ERP export failed, certificate expiring, low
  stock (§19).
- **Consent and log**: per client and channel opt-in flags with the date and source; every message
  on the client page (§16) with its delivery status; an unsubscribe link on anything that is not
  transactional.
- **In-app notification centre**: a bell in the toolbar fed by the existing SignalR connection and
  a `user_notifications` table.
- **Document archive**: `documents` (owner entity, type, version, storage path, hash, issued at,
  issued by, sent to). Each *issued* PDF is immutable; regenerating creates a version. Attachments
  on repairs, appointments and units use the same table and the upload rules of §11.

**Steps**
- [ ] Outbox, worker, e-mail channel, template editor, two events end to end (follow-up digest,
  appointment reminder). ([#111](https://github.com/tironiluca/hvac-erp/issues/111))
- [ ] Consent flags, message log, unsubscribe. ([#112](https://github.com/tironiluca/hvac-erp/issues/112))
- [ ] Notification centre. ([#113](https://github.com/tironiluca/hvac-erp/issues/113))
- [ ] Document archive with versions; attachments everywhere. ([#114](https://github.com/tironiluca/hvac-erp/issues/114))
- [ ] SMS / messaging channel once a provider is chosen (§22). ([#115](https://github.com/tironiluca/hvac-erp/issues/115))

## 19. Warehouse and purchasing

Goal: know what is in stock, reserve it for confirmed jobs and reorder before it runs out. This is
the largest remaining module; it gives the `Warehouse` role, which can write nothing today, its
work.

**Today** — `products.stock` is an integer that the seeders set and nothing else writes; the
catalogue carries `ean`, `location` and `stock_notes`; service items (consumables) have no stock at
all.

**Design**
- **Ledger, not a counter**: `stock_movements` is append-only (item, location, quantity ±, type:
  receipt / issue to job / return / transfer / adjustment / stocktake, reference, who, when).
  On-hand is the sum, kept in `stock_levels` by the same transaction; `products.stock` becomes a
  read-only projection and is then dropped.
- **Items and locations**: units and consumables share one `stock_items` identity; locations are
  the warehouse, its bins, and each van (a crew's van is a location, so "what is on the van" is a
  query). Units are tracked by serial where the brand provides one.
- **Reservation**: confirming a quote reserves its units and listed materials (available = on
  hand − reserved); the quote wizard shows availability and the expected date when short.
- **Picking**: a picking list per appointment (PDF with barcodes, a `PdfDocumentType`), picked by
  scanning — issue movements against the job; unused material returns on completion (§15).
- **Purchasing**: suppliers, supplier item codes and costs, purchase orders (`Draft → Sent →
  PartiallyReceived → Received / Cancelled`), goods receipt by scanning against the order, reorder
  point and quantity per item with a "to order" list that drafts orders per supplier.
- **Stocktake**: count sheets per location, differences posted as adjustments with a reason.
- **Valuation**: moving average cost per item; feeds the margin of §13.
- **Barcodes**: internal EAN generation for items without one; label printing.
- Policies: a `WarehouseOrAdmin` policy and matching RLS predicates; every table ships with both.

**Steps**
- [ ] Items, locations, movement ledger, levels, the Warehouse policy; migration from
  `products.stock`. ([#116](https://github.com/tironiluca/hvac-erp/issues/116))
- [ ] Receipts, issues, transfers, adjustments in `features/warehouse/`; scanning. ([#117](https://github.com/tironiluca/hvac-erp/issues/117))
- [ ] Reservation at confirmation and availability in the wizard. ([#118](https://github.com/tironiluca/hvac-erp/issues/118))
- [ ] Picking lists and van stock. ([#119](https://github.com/tironiluca/hvac-erp/issues/119))
- [ ] Suppliers, purchase orders, goods receipt, reorder list. ([#120](https://github.com/tironiluca/hvac-erp/issues/120))
- [ ] Stocktake, valuation, stock reports. ([#121](https://github.com/tironiluca/hvac-erp/issues/121))

## 20. Platform and quality

Not features; they keep the features above cheap to build and safe to run.

- [x] **One background-job runner**: the ERP worker was a hand-rolled `BackgroundService`, and
  §13–§19 add about eight more jobs (expiry, follow-up digest, reminders, maintenance and leak-check
  generators, notification sender, reorder). ([#122](https://github.com/tironiluca/hvac-erp/issues/122))
  *Done:* an `IBackgroundJob` says its name, when it runs next and what it does; `JobRunner` runs each
  in a loop of its own, on one API instance at a time: the job's row in `jobs` is held with
  `FOR UPDATE SKIP LOCKED` for the length of the run, so a crash frees it. A failed run is tried again
  after 1, 2, 4… minutes, at most an hour, and never later than the job's own next run. Settings →
  Deployment → Background jobs (`GET /api/platform/jobs`) shows the last run, its outcome and error to
  platform administrators only: jobs span companies. The ERP worker is the first job (`erp-export`);
  the outbox gauges stay with every instance (`ErpOutboxMonitor`), as does the presence heartbeat.
  Left out until a job needs it: starting one by hand, and a history of runs (metrics and logs have it).
- [x] **Generated API types**: the SPA's `core/models/*.ts` were written by hand next to the C#
  DTOs. ([#35](https://github.com/tironiluca/hvac-erp/issues/35)) *Done:* the API's document is
  committed (`backend/openapi.json`, `dotnet run -- openapi`) and says what is nullable, required and
  optional; `openapi-typescript` turns it into `core/api/schema.ts`, and every model and list filter
  is now an alias of it (`ApiSchemas`, `ApiQuery`, `Narrow` for lookup codes). `ApiDocumentTests` and
  `npm run check:api` fail on drift, and the site's API reference reads the same file. Types only:
  the services' URLs and methods are still written by hand
  ([development.md](development.md#api-types)).
- [x] **End-to-end smoke suite** (Playwright, already in §8 and §9): sign in, create a quote
  through the wizard, generate the PDF, confirm, schedule by drag, complete on a phone viewport. ([#123](https://github.com/tironiluca/hvac-erp/issues/123))
  *Done:* `frontend/e2e/smoke.spec.ts`, `npm run e2e`, CI job *End-to-end smoke*, on the real API and a
  migrated, seeded Postgres; only Supabase's sign-in and storage are a stand-in
  (`e2e/supabase-stub.mjs`), so it needs no secrets. On the phone it makes the work order:
  *completing* an installation does not exist yet (§14, §15) and joins the suite with it. Its first
  run found the sign-in errors in Italian whatever the language
  ([development.md](development.md#end-to-end-suite)).
- [x] **Migrations on deploy**: `dotnet HvacErp.Api.dll migrate` (`DatabaseMigrator`; `--list`
  shows applied / pending only) runs as the host's pre-deploy command from the same image and
  settings as the API; a failing migration exits non-zero and stops the deploy. It warns about
  migrations the database has and the release does not (a rollback). The two-release rule for
  destructive changes is in ARCHITECTURE.md (*Migrations deploy before the code*); CI's *Migration
  safety* job flags drops, renames and retypes in a pull request. The command was chosen over an
  EF bundle: no second build, and it reads the API's own configuration.
- [x] **Module switches**: `Modules:Disabled` per deployment (`AppModules`: `Erp`, `FGas`; an
  unknown name stops the start) hides the navigation entries, settings screens and form sections of
  a module and answers its endpoints 404 (`RequiresModuleAttribute`, `ModuleSwitchFilter`, after
  authorization). `GET /api/me` lists the modules that are on; the SPA reads them
  (`CurrentUserService.moduleOn`, `moduleGuard`). With `Erp` off, confirming queues no order, the
  worker sends nothing and the dashboard's failed-orders tile stays at zero. A list of modules to
  switch *off*, so a deployment that sets nothing keeps everything, as before.
  - [ ] Per tenant, with plans (§6). ([#124](https://github.com/tironiluca/hvac-erp/issues/124))
  - [ ] Warehouse and the technician app join `AppModules` when they are built (§19, §15). ([#125](https://github.com/tironiluca/hvac-erp/issues/125))
- [x] **Telemetry**: OpenTelemetry traces (requests except `/health`, outgoing HTTP, SQL) and
  metrics (requests, HTTP, runtime, `hvac.jobs.*`, `hvac.erp.outbox.*` pending / failed / oldest
  age) to any OTLP endpoint, on when `OTEL_EXPORTER_OTLP_ENDPOINT` is set (`Observability/Telemetry.cs`,
  `AppMetrics`). Query strings are redacted. Alerts are the collector's: suggested rules in the
  README. EF spans come from Npgsql's instrumentation (SQL), not EF's own (still beta). The
  §20 job runner records every job through `AppMetrics.RecordJobRun`.
- [x] **Performance budget**: `GET /api/lookups/products` takes `category`, `search` (every word
  in brand, model or EAN), `limit` (default 50, at most 200) and `ids` (a saved quote's own units,
  retired ones included); the wizard's unit fields are type-ahead pickers asking for 20 at a time
  (`ProductPickerComponent`) instead of loading the whole catalogue. `seed-demo --scale N` (1–20)
  multiplies the demo dataset; `LoadBudgetPostgresTests` seeds × 10 and holds each list's first
  page, filtered and searched pages, the picker and the toolbar search to 300 ms (median of five).
  Measured 2–6 ms each: at this size the planner rightly prefers sequential scans for counts, so
  the budget is a time, not a plan shape. Revisit with real volumes (×100) once a tenant has them.
- [ ] **Backups**: point-in-time recovery or scheduled dumps, storage included, and a restore
  drill written down. ([#126](https://github.com/tironiluca/hvac-erp/issues/126))
- [x] **Legacy import tool — clients and catalogue**: `dotnet run -- import <kind> <file.csv> …
  [--apply] [--tenant <id>]` loads clients (by `code`, with source and referral), price lists (by
  description, with discount tiers) and units (by price list + brand + model) from CSV exports of a
  previous system. A dry run unless `--apply`; nothing is written while any row is rejected; a rerun
  of the same files changes nothing and an empty cell keeps the stored value. Lengths come from the
  EF model; either decimal separator. Not audited (a CLI run has no user): its report is the record.
  `LegacyImporter`, `LegacyImporterTests`, `LegacyImportPostgresTests`; README *Importing from a
  previous system*.
- [x] **Legacy import tool — open quotes and repairs**: same command and rules; a `statuses` file maps
  the old system's wording onto the lookup codes. ([#127](https://github.com/tironiluca/hvac-erp/issues/127))
  *Quotes by number, version and revision in one store (`--store`), repairs by client, day and
  description, each with its lines, at the imported price. A quote confirmed here or a repair closed
  here is never changed by a rerun. Not covered: ducted systems, incentives and operators of a quote,
  visits of a repair. `LegacyImporter.OpenWork.cs`, `LegacyOpenWorkImportTests`; [import.md](import.md#open-quotes-and-repairs).*
- [x] **More languages**: a third language is data. UI: `public/i18n/<code>.json` plus its code in
  `UI_LANGUAGES` (`core/i18n/languages.ts`, which Transloco, the language menu and `write-env.mjs`'s
  check of `HVAC_DEFAULT_LANGUAGE` read). PDF: a label set registered in `PdfLabels.ByLanguage`,
  section text in `PdfTemplateDefaults`, the code in `PDF_LANGUAGES`. Checks: `npm run check:i18n`
  in CI (same keys as `en.json`, no empty values, same `{{ placeholders }}`, every language named
  in every file, file set = `UI_LANGUAGES`, `PDF_LANGUAGES` = `PdfLabels`' registry);
  `PdfLanguageTests` (every caption and every default heading English has, per supported
  language).
- [ ] `prettier --check` in CI once the existing files are tidied (from §21). ([#29](https://github.com/tironiluca/hvac-erp/issues/29))
- [x] **Angular 22 upgrade**, with TypeScript 6.0: `frontend/audit-allowlist.json` is empty again. A
  component without `changeDetection` is `OnPush` from this version on; ours all were already, and test
  hosts keep what changes in signals. HttpClient stays on XHR (`withXhr`), as before.
  `openapi-typescript` still names TypeScript 5 as its peer, hence the override in `package.json`: drop
  it once a release accepts 6. ([#44](https://github.com/tironiluca/hvac-erp/issues/44))
- [x] **Concurrent editing protection**: the second save of a client, quote or repair (its lines included)
  no longer overwrites the first. A dialog says who saved it and when; what was typed stays until the
  person decides. A quote is confirmed only as it was seen. Reference lists and settings still save as
  before: they are edited by few people and audited.
  ([#168](https://github.com/tironiluca/hvac-erp/issues/168))
- [x] **Visual regression tests**: CI's *Screenshots* job compares the key screens with committed
  pictures: desktop and phone, light and dark, English and Italian, over a frozen copy of the demo's
  data. A failed run keeps the expected picture, the new one and the difference; a new baseline is a
  commit someone looks at ([development.md](development.md#screenshot-tests)).
  ([#172](https://github.com/tironiluca/hvac-erp/issues/172))
- [x] **Release-upgrade tests**: CI's *Release upgrade* job fills a database with the newest dated
  release, upgrades it with the candidate's `migrate` command, compares every row, and has both
  releases work on the result side by side, for two companies that must not see each other. A pull
  request with a migration is also tested from what `main` deploys. The migration-safety and drift
  checks stay ([development.md](development.md#release-upgrade-test)).
  ([#173](https://github.com/tironiluca/hvac-erp/issues/173))

## 21. Operations checklist for a deployment

Not code — settings each deployment should have. See [deployment.md](deployment.md).

- [ ] **Apply the `MultiTenancy` migration together with the release that contains it** — the new
  code does not run against the old schema, nor the old code against the new. Postgres 15 or later.
  After it: existing users keep their role as members of tenant 1; existing Admins are also
  platform administrators.
- [ ] A fresh deployment: set `Bootstrap__AdminEmail` to the first administrator's e-mail before
  they sign in; it does nothing once a platform administrator exists.
- [ ] Supabase Auth **sign-ups disabled** (Dashboard → Auth → Sign In / Providers). A stranger who
  signs up no longer gets any access, but there is no reason to let them create accounts — and the
  bootstrap e-mail must not be registrable by someone else.
- [ ] Supabase **Data API** off, or `public` removed from its exposed schemas — the SPA uses
  Supabase for Auth and Storage only.
- [ ] **Private documents**, in this order: (1) create a **public** bucket for branding assets
  (`public-assets`, or set `Supabase__PublicBucket`); (2) deploy the release and apply
  `PrivateDocumentStorage`; (3) run `dotnet run -- move-branding-assets` once — it copies the logo,
  favicon and login background to the public bucket and relinks them; (4) make the documents
  bucket **private** in the dashboard. Until step 4 the old public links keep working, so there is
  no outage window, and no protection either.
- [ ] Supabase Auth **leaked password protection** on (Dashboard → Auth → Password security).
- [ ] `MockErp__Enabled` unset in production (the mock is now refused there anyway unless
  `MockErp__AllowInProduction=true`, which only §5's end-to-end check should set, and only for it).
- [ ] `Edge__ForwardedHops=1` on Render (one proxy, which terminates TLS): turns on the anonymous
  rate limit, real client addresses and HSTS on `https` requests. Until it is set the API logs a
  warning at startup.
- [ ] `Secrets__EncryptionKey` set (32+ random characters, e.g. `openssl rand -base64 32`) before
  any company saves an ERP API key, and kept: changing it makes every stored key unreadable.
  `Erp__AllowInsecureHttp` and `Erp__AllowPrivateNetworks` never set.
- [ ] Render health-check path `/health/live`.
- [ ] Optional: Sentry projects, `Sentry__Dsn` (API) and `HVAC_SENTRY_DSN` (SPA).
- [ ] Optional: an OTLP collector (Grafana Cloud, Honeycomb, a self-hosted collector…):
  `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_EXPORTER_OTLP_HEADERS` (a secret), and the alerts the README
  suggests on the outbox and job metrics.
- [ ] Before running more than one API instance: Redis and `Redis__ConnectionString`, and the
  export-worker lock of §5.
- [ ] Persist ASP.NET data-protection keys (today they live in the container; only matters for
  anything that relies on them across restarts).
- [ ] Render **Pre-Deploy Command** `dotnet HvacErp.Api.dll migrate` (Settings → Build & Deploy;
  paid instance types). Without it, migrations are applied by hand (`dotnet run -- migrate` from
  `backend/src/HvacErp.Api` with the API's connection string); CI's deploy summary flags pending
  ones either way. The connection string must be the session pooler (port 5432) or a direct
  connection: EF takes a session lock while it migrates, which the transaction pooler (6543)
  cannot hold.
- [ ] Database backups and a tested restore (§20).
- [ ] Tidy the frontend files that fail `prettier --check`, then add the check to CI.

## 22. Open product questions

Each needs a business decision, not just code. An open question has a `Decide: …` issue for the
discussion; record the answer here and close it.

- ~~Multi-tenancy: yes or no~~ — **decided: yes**, built in §6. What it left open:
  - ~~How the login page finds its tenant for per-tenant branding~~ — **decided: shared login,
    own look after sign-in.** The login page shows the deployment's look; a company's own look
    applies once its members sign in. No DNS per tenant; host-name lookup can be added later (§6).
  - **Shared lookups**: statuses, VAT options, day slots and departments are one set for every
    tenant. Is that enough, or does a tenant need its own labels, colours or VAT set (another
    country)? ([#45](https://github.com/tironiluca/hvac-erp/issues/45))
  - **Support access**: a platform administrator cannot see a tenant's data without a membership.
    Keep it that way, or add an audited "act as" for support? ([#46](https://github.com/tironiluca/hvac-erp/issues/46))
  - **Clients across stores**: clients belong to the tenant and every store sees them. Confirm, or
    restrict a store to the clients it created. ([#47](https://github.com/tironiluca/hvac-erp/issues/47))
- **Erasing a client** (§11): on a request to erase, which records stay (issued quotes, orders
  sent to the ERP, F-Gas records — fiscal and compliance evidence) and for how long; whether their
  PDFs and photos are kept, regenerated without the name or deleted; and whether a client with
  nothing legally kept is deleted outright rather than anonymised. ([#48](https://github.com/tironiluca/hvac-erp/issues/48))
- **Who issues invoices** — the main ERP, or this product? It sets the scope of payments (§13) and
  whether an e-invoicing hand-off is needed (§10). ([#49](https://github.com/tironiluca/hvac-erp/issues/49))
- **Decided — installer sign-in**: each installer has an individual login linked to their installer record;
  the restricted role sees assigned jobs only (§15). ([#50](https://github.com/tironiluca/hvac-erp/issues/50))
- **What counts as acceptance** (§13): a click with an e-mailed code, or a qualified electronic
  signature through a provider? ([#51](https://github.com/tironiluca/hvac-erp/issues/51))
- **Message channels and provider** (§18): e-mail only, or SMS / a messaging app too, and on whose
  account. ([#52](https://github.com/tironiluca/hvac-erp/issues/52))
- ~~Which market's F-Gas register~~ — **decided: Italy**, the Banca Dati F-gas (§17). Still to
  confirm before building it: the legal basis in force (DPR 146/2018 or a newer decree
  implementing Reg. (EU) 2024/573) and its field rules; the current XSD version; who in each
  company uploads (legal representative or a delegate with SPID / CNS); and whether the product
  should also send the intervention report to the equipment's operator, which the Banca Dati
  can do. ([#53](https://github.com/tironiluca/hvac-erp/issues/53))
- **Reprice policy for drafts** (§12): keep the prices a draft was quoted at, or follow the
  catalogue. ([#54](https://github.com/tironiluca/hvac-erp/issues/54))
- **Reading manufacturers' documents** (§12): their combination tables are PDFs, each laid out its own way.
  Read them with rules written per manufacturer (free, only for the layouts covered), or with an AI
  service (any layout, a cost per document, and an account to choose)?
- **Where addresses are looked up** (§14): a map and travel times need a geocoding service, which is sent the
  clients' addresses. Which one, on whose account and under which data agreement, or none?
- **Fields with no home yet**: a surveyor distinct from the agent (proposed: the survey
  appointment of §13); a free-text quote memo and an "additional option" memo; an ad-hoc one-off
  priced line (today `ManualDiscount` + `Rounding` are the escape hatches for an off-catalogue
  amount) — all three proposed in §13. ([#55](https://github.com/tironiluca/hvac-erp/issues/55))
- **Client code auto-sequence**: codes are entered by hand, guarded only by a unique index (409).
  Generate the next code per series, or keep manual entry? ([#56](https://github.com/tironiluca/hvac-erp/issues/56))
- **Status transition rules are unenforced**: any quote / repair status change is allowed (the
  history is recorded, the legality is not). §13 proposes the quote machine; the repair machine
  needs the same decision — confirm the ten states and their legal moves. ([#57](https://github.com/tironiluca/hvac-erp/issues/57))
- **Delete permissions**: client deletes are Admin-only and refused while the client has quotes or
  repairs; repair and quote deletes are Sales / Admin. §11 proposes cancelling instead of deleting
  anything confirmed. Confirm per deployment. ([#58](https://github.com/tironiluca/hvac-erp/issues/58))
- **Placeholder prices**: ducted-accessory `service_items` are seeded with placeholder prices and the
  WEEE take-back amount is a default; a deployment sets real figures.
- **ERP target** (§5). ([#59](https://github.com/tironiluca/hvac-erp/issues/59))
- **Decided — purchase**: a confirmed quote counts as a purchase for statistics (§7); payment received
  and external ERP acceptance are distinct events. ([#60](https://github.com/tironiluca/hvac-erp/issues/60))
