# HVAC ERP — Architecture and conventions

The [documentation](README.md) describes what each part does; this file holds the **rules** every change
follows and the **design decisions** behind the data model. Progress and plans are in
[ROADMAP.md](ROADMAP.md).

## Installable app boundary

The web app manifest and network-only service worker do not change the authorization model.
The worker answers failed same-origin SPA navigations with a generic offline notice; it neither
handles API requests nor writes to Cache Storage. Installer accounts are not enabled until
assignment-scoped authorization and database policies cover their reads and writes. Offline job
storage and queued mutations will need explicit identity, tenant and session boundaries.

## Layers

| Project | Responsibility | Depends on |
|---|---|---|
| `HvacErp.Domain` | Entities, enums, lookup-code constants. No framework dependencies. | — |
| `HvacErp.Application` | DTOs, service interfaces + implementations, business logic (pricing engine, quote numbering, workflow transitions, incentive schemes, ERP export), PDF template model, ports (`ICurrentUser`, `ITenantContext`, `IInstallationCalendarNotifier`, `IFileStorageService`, `IErpConnector`, document generators). | Domain |
| `HvacErp.Infrastructure` | EF Core (Npgsql, snake_case) + configurations + migrations + seeders, tenant filters and write guard (`AppDbContext`), sign-in resolution (`TenantAccessResolver`), Supabase Storage client, QuestPDF generators, background-job runner (`JobRunner`), ERP connectors and export job, mock ERP. Implements Application ports. | Application, Domain |
| `HvacErp.Api` | Controllers, DI composition root, JWT bearer auth, role policies, SignalR hub, `ApiExceptionHandler`, `CurrentUser`, `RequestTenantContext`. | all of the above |

Frontend (`frontend/`, Angular 22): standalone components, SCSS, no SSR, zone-based change detection.
`core/` (guards, interceptors, models, services, shell, utils, dashboard), `features/<module>/`
(lazy-loaded areas with their own `*.routes.ts`), `shared/` (reusable components such as the list
grid `hvac-data-table`, the F-Gas section and the floor-plan sketch). Transloco i18n, English default, Italian available; labels of
server-driven options are keyed by lookup `code`. The Material 3 theme is generated at runtime from
the branding seeds: the deployment's before sign-in (the login page cannot know the company), the
company's own once someone is signed in (`BrandingService`).

## Tenancy

One installation serves several companies (**tenants**), each with one or more **stores**. A user
works in a tenant because a `tenant_memberships` row says so — with a role, and either every store
or a list of them. Nothing else grants access: signing in creates a profile and no more.

**What is owned by whom**

| Ownership | Marker | Tables |
|---|---|---|
| A store of a tenant | `IStoreOwned` (`tenant_id` + `store_id`) | quotes, repairs, scheduled installations, F-Gas records, ERP exports |
| A tenant | `ITenantOwned` (`tenant_id`) | clients, the catalogue (products, the indoor units an outdoor one takes, price lists, service items, extra types, installers, operators…), days off, incentive schemes, PDF templates, its own look (`tenant_brandings`), its `installation_times` and `attention_limits`, its ERP connection (`tenant_erp_connections`, server-only), and every line / history row of a store record |
| Everyone | — | the structural lookups (statuses, VAT options, day slots, departments, duct types, refrigerants, F-Gas record types), the deployment's look (`portal_brandings`), `users`, `tenants` |

**The request** carries `X-Tenant-Id` and `X-Store-Id` (query `tenant` / `store` for SignalR). Both
are optional: without them a user works in their first tenant across every store they may use.
`TenantAccessResolver` checks the selection against the memberships and writes the answer as
claims; a selection that cannot be honoured grants *nothing* — it never falls back to another
tenant. Roles are per tenant, so the role claim is the role in the tenant of this request.
Answers are reused for a few seconds per user and selection (`AccessCache`); any save that touches
users, memberships, store access, stores or tenants clears that cache through
`AccessChangeInterceptor`, which every `AppDbContext` registration must carry. It clears it again
when the transaction around the save commits or rolls back (an audited save runs in one), since
other requests read the old rows until then. Do not change those tables with `ExecuteUpdate` /
`ExecuteDelete` or raw SQL from the API: the interceptor would not see it, and another instance
only catches up when the entries expire.

A request that must see every store whichever one is selected (a client's data export) sets the
SPA's `EVERY_STORE` context token, and `tenantInterceptor` leaves `X-Store-Id` out of it.

**Three layers enforce it**, each sufficient on its own:

1. **`AppDbContext`** — a global query filter on every tenant-owned entity (tenant, and for
   store-owned ones the readable stores), and a save guard that stamps `tenant_id` / `store_id` on
   new rows and refuses a write outside the caller's tenant and stores. A context with no tenant
   reads no tenant-owned row and can insert none.
2. **Composite foreign keys** — every reference between two tenant-owned tables exists twice: the
   ordinary key EF manages, and `(tenant_id, x_id) → parent (tenant_id, id)` with the same delete
   action. A row cannot point at another tenant's row even if the application is wrong.
3. **Row-level security** — policies built on `app_private.tenant_role(tenant_id)` and
   `app_private.can_access_store(tenant_id, store_id)`; lines follow their parent row.

**Rules**

- **A new tenant-owned table**: implement `ITenantOwned` or `IStoreOwned` (the filter and the stamp
  follow from the interface), and in its migration add the `tenant_id` reference, the composite
  keys and the policies with the `TenancySql` helper. `TenancyCoverageTests` fails until the table
  and each of its references are listed.
- **Never filter or stamp by hand.** No `Where(x => x.TenantId == …)` and no `TenantId = …` in a
  service: the context does both. The exception is a record that must live in its *parent's* store
  rather than the caller's selected one (an installation, an F-Gas record, an ERP export): set
  `StoreId` from the parent. A tenant's one-row settings (its look, its ERP connection) are also
  picked by `TenantId`: the same reads run in a background job's system context and in PDF rendering,
  where the filter may be off, and the wrong row there would be another company's key or logo.
- **Reach lines through their parent.** Line tables are filtered by tenant only; the store rule
  lives on the parent. Query `context.Quotes.Include(...)`, or put the parent in the predicate
  (`a.Quote.Id == quoteId`), never a bare `context.QuoteAttachments.Where(a => a.Id == …)`.
- **Code that needs the store** reads `context.Tenant` (`RequireStoreId()` gives the 400 "select a
  store" when a user works in several and chose none). Quote numbers run per store.
- **`IgnoreQueryFilters()` needs a replacement predicate** in the same query (the caller's user id,
  for "my memberships") and a comment saying why.
- **`AsSystem()`** is for code with no caller behind it — background jobs, sign-in resolution,
  seeding. It lives on `AppDbContext`, not on `IAppDbContext`, so Application services cannot
  reach it. Inside it nothing is stamped: every row written must name its tenant.
- **Shared tables stay shared deliberately.** A table that is not tenant-owned must be listed as
  such in a migration (`PlatformTables`), and only a platform administrator writes it. A platform
  administrator manages tenants and shared settings; reading a tenant's data still takes a
  membership.
- **SignalR**: send to `CalendarGroups.Store(...)` / `.Tenant(...)`, never to `Clients.All`.
- **Tests**: `TestDb.Create()` works as tenant 1 / store 1; pass a `FixedTenantContext` and a shared
  database name to look at the same data as another tenant.

## Rules for all new code

- **Never send a date via `.toISOString()`.** All date columns are `timestamptz`;
  `AppDbContext.ConfigureConventions` installs a global UTC converter (Npgsql requires UTC kind). Use
  `DateTime.UtcNow` server-side and convert to local only for display. The frontend serialises
  date-only inputs with `toLocalDateTimeIso()` (`core/utils/date.util.ts`); a plain `toISOString()`
  shifts a picked date by a day in positive UTC offsets.
- **Business enums are lookup tables, not C# enums.** `RepairStatus`, `VatOption`, `DuctSystemType`,
  `QuoteDepartment`, `DaySlot`, `QuoteStatus` are tables (string PK `code` + `label` / `description`
  / `color` / `sort_order` / `active`) referenced by string FKs `ON DELETE RESTRICT`; code branches on
  `Domain/Enums/LookupCodes.cs` constants; `GET /api/lookups/*` exposes each. Only `UserRole`,
  `ProductRole`, `RepairType` and `PdfDocumentType` stay real enums.
- **Market rules are data.** A VAT change is a `vat_options` edit (`blend_shape` +
  machines / installation multipliers); an incentive, fee or warranty is an `incentive_schemes` row
  ([features.md](features.md#incentive-schemes)). No rate literals in the pricing engine.
- **A record edited in a form is an `IEditedRecord`** (`Client`, `Quote`, `Repair`, `Appointment`). Its service calls
  `EnsureUnchangedSince(request.RowVersion)` before changing anything and saves with `SaveEditAsync`, which gives the
  record a new `ConcurrencyToken` also when only its lines changed. A change that is not an edit (a status, a PDF path)
  leaves the token alone, or it would make every open form stale. In the SPA the form keeps the version its contents came
  from and saves through `StaleRecordService`.
- **Match on codes, never on display text.** Labels are translatable data; use `service_items.code`,
  `products.is_hydronic`, category codes, lookup codes.
- **No customer identity in the repository.** Brand names, addresses, hosts, project ids and live
  data stay in configuration and the database (branding, PDF templates, seeds a deployment runs).
  Defaults are neutral and English.
- **Retire, never delete, what a record names.** Reference entries (installers, operators, client
  sources, service items, extra types, like the lookup tables) carry `active`. A delete of one a
  record still names is refused with 409 — a `SET NULL` foreign key would otherwise blank history
  silently — and the entry is retired instead. Lists return retired entries too; a picker offers
  the active ones plus the one the record already names (the SPA's `selectable` pipe), and the
  service saving the record checks the same (`OfferedReferences`: 400 for a retired entry newly put
  on it, as for incentive schemes). An entry without `active` (product types, price lists) can only
  be deleted once nothing names it. A row the pricing engine reads by code (`service_items.code`)
  can be neither retired nor deleted, and a code is fixed once set.
- **Domain exceptions map to HTTP in one place.** `ApiExceptionHandler`: `NotFoundException` → 404,
  `ConflictException` → 409, `BusinessRuleException` → 400, `ForbiddenException` → 403, Postgres
  check / foreign-key violations → 400. Throw the domain exception; don't set status codes in
  services.
- **Every mutating endpoint declares a role policy** (`Api/Authorization/Policies.cs`): business writes
  `SalesOrAdmin`, a tenant's settings and client deletes `AdminOnly`, settings shared by every
  tenant `PlatformAdmin`; reads need a membership (the default and fallback policy — being signed
  in is not enough). Re-check role-dependent sub-operations in Application with
  `ICurrentUser.EnsureInRole`. `AuthorizationMatrixTests` fails on a mutating action without a policy.
- **Every new table ships with RLS in its own migration** (`ENABLE ROW LEVEL SECURITY` + policies
  mirroring the API rule, built with the `TenancySql` helper — see *Tenancy*), and is added to the
  RLS coverage test. Supabase's Data API exposes `public` with the
  publishable key that ships in the SPA bundle, so a table without RLS is world-readable.
- **Migrations**: one per change, generated with `dotnet ef migrations add`; data moves in the same
  migration with a working `Down`; a Postgres test for any migration that transforms data. CI fails
  when the model changed without a migration (`has-pending-model-changes`).
- **Migrations deploy before the code** (`dotnet HvacErp.Api.dll migrate`, the host's pre-deploy
  step), so for a few minutes the *previous* release runs on the *new* schema, and a rollback runs
  it there for good. Every migration must therefore keep the previous release working:
  - adding a table, a nullable column, a column with a default or an index: one release;
  - dropping, renaming or retyping a column or table: two releases — first stop reading and writing
    it (or add the new one and backfill it, writing both), then drop it in the next release. A table
    may also move in one release when it leaves a view of the same name and columns that reads and
    writes the new one, so there is a single copy of the data; the view is dropped in the next (see
    `Appointments`). Create it with `security_invoker`, or it would read past row-level security;
  - a new `NOT NULL` column without a default: add it nullable, backfill, then constrain it.
  CI's *Migration safety* job flags `DropTable` / `DropColumn` / `Rename*` / `AlterColumn` in a
  pull request's new migrations for the reviewer to check against this rule, and *Release upgrade*
  tests it: the previous release has to keep working on the upgraded database. That is both what
  `main` deployed last and the newest dated release, so a drop waits until a dated release no longer
  uses what goes ([development.md](development.md#release-upgrade-test)).
- **A Postgres extension is enabled by the migration that first needs it**, in the `extensions`
  schema where one exists (Supabase keeps `public` free of them) and otherwise the default, and
  objects using it are named through the schema the extension is actually in (see
  `GlobalSearchIndexes`). Indexes EF cannot model (an expression with an operator class) are raw SQL
  in the migration, with a Postgres test showing the planner uses them.
- **Every public type and member has a `<summary>`** — enforced by `XmlDocumentationCoverageTests`,
  surfaced in Swagger and in the SPA's types.
- **The SPA's API types are generated**, from `backend/openapi.json`. A DTO is described once, in C#:
  its nullability and defaults decide what TypeScript calls `null` or optional. Never retype a DTO in
  `core/models/`; alias it, or `Narrow` a lookup code to its values. Commit both generated files with
  the change ([development.md](development.md#api-types)).
- **A list endpoint returns a page.** Its query derives from `PageRequest` (page, size ≤ 100, sort,
  search) and adds typed filters; the service filters, then calls `ToPageAsync` with a
  `ListSort<T>` whitelist (static, or one per service when a key reads a lookup through the
  context, e.g. a status's `sort_order`) and a DTO projection. Sort keys are expressions, never
  column names from the request; use `AddOptional` for a nullable column so empty values come last
  on every provider. The default order has an index `(tenant_id, <column>, id)`. No list endpoint
  returns an unbounded array or a silent `Take(n)`; a view that needs a whole window (the
  calendar) gets its own endpoint with required, bounded parameters.
- **A list screen is an `hvac-data-table`** (`shared/data-table/`): `injectListQuery` keeps page,
  size, sort, search and the list's filters in the route's query parameters (the URL is the state:
  links, reloads and the back button work), `injectPagedList` loads the page it asks for, and the
  component takes column definitions — `hvacCell` templates for links and chips, a `summary` and
  `layout: 'compact'` columns for narrow screens (an `hvacSummaryCell` template when the summary
  needs icons or translated labels). Filters are form fields projected as `hvacTableFilters` that
  call `setFilter` / `setFilters`; each declares its kind (`int`, `text`, `date`, `bool`, or the
  values it may take) so a hand-edited URL cannot send anything else. Never page, sort or filter in
  the browser. The *Columns* chooser keeps its wide layout in the separate `columns` query
  parameter (ordered visible keys, default omitted). The table validates the keys against its
  wide definitions; at least one remains visible, and the compact layout is independent. This
  presentation state is not part of `PageRequest`, does not narrow the list and must not reload it.
- **Filtered downloads** reuse the authorised list loader. Capture its request and fetch
  sequential pages of `MAX_PAGE_SIZE` independently of the visible page. Cancel pending work on
  a view or scope change. Reject inconsistent counts, incomplete pages and duplicate row ids.
  This is a series of live reads. It cannot guarantee a transactionally consistent snapshot.
  Export only the selected wide columns via `value` or the templated cell’s `exportValue`.
  CSV uses UTF-8 with a BOM, quotes text and prefixes formula-like text with an apostrophe.
  The lazy Excel writer keeps text and numbers distinct. Files are built in browser memory.
- **Saved list views** use a stable `viewId` and the signed-in user id plus the resolved company
  and store from `/api/me`. Without that scope, view storage is disabled. Save only declared list
  parameters and column keys. Reparse them on restore through the same URL rules. Named views
  use local storage, the last view uses session storage. They can include search text. Browser
  storage is a convenience on the device and provides no access control. Data always comes from
  the normal authorised list endpoint.
- **Correlation ids**: the SPA sends `X-Correlation-Id`; logs, problem responses and Sentry events
  carry it. Never echo exception text on a 500.
- **Audit stamping** goes through `ICurrentUser` (e-mail, else the Supabase user id; null outside a
  request, e.g. seeding). Status-event history tables are append-only, and so are F-Gas records and their voids.
- **Who changed what goes to the audit trail** (`audit_entries`, written by `AppDbContext` in the
  same transaction as the change). A record is audited only if its type is in `AuditedEntities`
  (`Infrastructure/Persistence/Auditing/AuditPolicy.cs`): add every new table people configure or
  that holds personal data, all changes for settings and reference data, `DeletesOnly` for business
  records whose own history covers the rest. List a secret column in the policy's `Hidden` (it is
  then recorded as changed, never its value); `jsonb` columns are recorded the same way on their
  own. Audited tables are changed through `SaveChanges` only: an `ExecuteUpdate` / `ExecuteDelete`
  or raw SQL on them bypasses the trail. Only a save made for a person (`ICurrentUser.Id`) writes
  entries; seeding and background jobs write none. An act that reads rather than changes but must leave a
  trace (a client's data export) adds its own entry with an action of `AuditActions` — a new action
  also widens the `ck_audit_entries_action` check constraint and gets a label in the SPA.
- **External calls go through ports and outboxes.** Anything sent to another system (ERP today)
  is written to an outbox table in the same transaction as the business change and sent by a
  background job with retries; the business flow never waits on the remote system. A row is claimed before it is
  sent (`FOR UPDATE SKIP LOCKED`, see `ErpExportClaims`), never just read, so the job and
  a person's *send now* never push it twice; the remote side still deduplicates, since a crash mid-send repeats the send.
  What comes back (an ERP order's state, its invoice number) is read through the same port by the
  same job, claimed the same way, and kept in ERP-neutral terms (`ErpOrderStates`) with the
  remote system's own wording as a label.
- **Recurring work is an `IBackgroundJob`**, never a `BackgroundService` of its own. Register it as
  scoped next to its feature; `JobRunner` starts it when due, on one API instance at a time, records the
  outcome in `jobs` and retries failures. A run may be cut short and starts over, so it must be safe to
  repeat; it works in system mode for every company, so what it writes names its tenant; what fails for
  one row is recorded on that row, not thrown. Its name is stored and measured: never rename it. Give it
  a title and hint in the SPA (`backgroundJobs.jobs.<name>`, `DESCRIBED_JOBS`). Work every instance does for
  itself (presence heartbeats, gauges) is the exception, and stays a hosted service.
- **A number read from the table and then inserted is claimed under a lock.** `MAX + 1` (or "the
  client's last revision + 1") followed by an insert races between requests. Read and save inside
  `IAppDbContext.BeginExclusiveAsync(scope, key)` — a Postgres transaction-level advisory lock that
  holds across API instances until the commit — with a new `ExclusiveScope` value per series, and
  keep slow work (pricing, remote calls) outside it. See `QuoteService.CreateAsync` and
  `QuoteNumberingPostgresTests`.
- **Whatever books an installer asks `ScheduleConflicts` first**, inside
  `BeginExclusiveAsync(ExclusiveScope.FieldSchedule, tenantId)`: who is free is read-then-insert too. A
  clash is a `ScheduleConflictException` (409 with `conflicts`), a warning the request can accept
  (`acceptConflicts`), never a rule of the SPA alone. The SPA sends such a request through
  `ScheduleConflictsService.confirming`, which asks and sends it again.
- **A stored file is a path, never a URL.** Generated PDFs and attachments are private documents:
  the row keeps the object's path (`…Path` columns), and a browser reaches the file only through
  `IFileStorageService.CreateSignedUrlAsync` — a link that expires after `DocumentLinks.Lifetime`,
  issued by an endpoint that first loads the owning record through the tenant / store filters.
  Never put a document link in a list or detail DTO (say `HasPdf` and let the client ask), never
  log one, never store one. Only branding images (the deployment's, shown before sign-in, and a
  company's logo and favicon) go to the public bucket with `UploadPublicAsync`.
- **An uploaded table is read by `UploadedTable`** (`Application/Common`): the first sheet of an `.xlsx`, or CSV, as a
  `CsvTable`. It limits what a workbook unpacks to. An import says what it would change before it saves, and saves
  all of the file or nothing.
- **Uploads are identified by their bytes** (`UploadedFileInspector`), never by the content type
  the client sent; a storage object is deleted with the row that points at it.
- **A secret a tenant gives the server is encrypted and server-only.** An ERP API key goes through
  `ISecretProtector` (AES-256-GCM under a key derived from `Secrets:EncryptionKey`, with a purpose
  naming the tenant as associated data, so it decrypts for that tenant only). Its table has RLS on
  and no grant at all to `anon` / `authenticated` (a migration's `ServerOnlyTables`); the API takes
  it but never returns it (the DTO says `HasApiKey`), and the settings record that carries it
  redacts it from `ToString`. Never log one. A server without the key refuses to store secrets
  rather than storing them in clear.
- **A key in an address is a password** (`/api/calendar-feeds/{key}.ics`). It is 256 random bits, only its SHA-256 is
  stored (and `Hidden` in the audit policy), it can be replaced and removed, and it opens one person's data and
  nothing else. No log, trace or error report may hold it: `Telemetry` and `ErrorReports` leave that path out. The
  host in front of the API may still log addresses.
- **A call to an address a tenant chose is guarded** (`ErpNetworkGuard`): `https` only, public IP
  addresses only — checked when the address is saved and again when each connection is opened,
  after DNS, so a host that re-resolves to a private address is refused — no redirects, no proxy,
  a timeout and a capped response. `Erp:AllowInsecureHttp` / `Erp:AllowPrivateNetworks` exist for
  the mock ERP on localhost and are never set in deployment.
- **No script, style or font comes from a third party.** The fonts and icons are npm packages served with it
  (`src/_fonts.scss`), not links to Google Fonts, which would hand every visitor's address to someone
  else and leave the icons as words where the network blocks it.
- **Every control has a name a screen reader can read.** An icon-only button or toggle carries an
  `aria-label` (its tooltip is not a name), a spinner or progress bar says *Loading*, an image has
  `alt` (`""` when it repeats text beside it), a page has one `h1` and steps down one level at a
  time, and colour never carries meaning alone. `npm run check:a11y` (CI) checks the templates;
  `frontend/scripts/a11y-audit.mjs` runs axe over the screens after a layout change
  ([features.md](features.md#accessibility)).
- **Tests with every change**: Application tests for logic, API tests for endpoints and policies,
  Vitest for frontend services and components.

## Design decisions in the data model

- **Line items are keyed to their own parent.** `QuoteServiceItem` and `RepairServiceItem` each
  reference only their parent.
- **Unit selection is a join.** A quote's external / internal units are `QuoteProduct` rows with a
  `Role` discriminator, not fixed column slots.
- **What an outdoor unit takes is checked by `UnitMatrix`** (`Application/Pricing`), from `outdoor_unit_matrices` and its
  two line tables. Its list replaces the refrigerant check and its combinations the power check; without a matrix
  both stay. The SPA's `shared/unit-matrix/unit-matrix.ts` mirrors it for the wizard and the demo: change them
  together, with the same cases in both tests.
- **Ducted outlets are child rows** (`DuctedUnitOutlet`: position, system type, vent count); pricing is
  summed per outlet.
- **Whatever takes someone's time is an `Appointment`**: one table, `appointments`, with a class per
  `type` (`ScheduledInstallation`, `RepairScheduleEntry`, and `TimeBlock` for time reserved without a
  job), so "is this person free?" is one question. What a type must have is a check constraint
  (`ck_appointments_type`); a new type extends it. It lives in the store of its quote or repair, a block
  in the one it was made in. `CrewPlan` puts time and people on one, asking about double bookings. It
  can take several days (`half_days`): ask `PlannedTime` which ones, and find rows by day with its
  `TakingDays`, never by comparing `date` alone.
- **The estimated length of an installation is computed, never stored** (`InstallationEstimates`): it follows the quote
  and the company's hours. What is planned keeps the length it was given. The demo's `estimateInstallation` mirrors it.
- **Days off are not appointments**: `days_off` holds the closures of the company and the leave of its installers,
  for every store at once. A row says who (`installer_id`, null = everyone) or why (`name`), never both; leave has
  no reason on purpose. A holiday of every year is one row: read days through `DaysOff.GetDaysOffAsync`, which puts
  it on its date in each year, not from the table. `ScheduleConflicts.EnsureFreeAsync` asks about them with the
  bookings.
- **An appointment keeps only its current status** (`status`, `status_reason`, `status_at`, set through
  `Appointment.Reach`), unlike quotes and repairs: a second attempt is an appointment of its own, so there
  is no history to keep. `NotDone` takes nobody's time and leaves the job to plan: a query about who is
  busy, or whether a job is planned, leaves it out.
- **Crew assignment is many-to-many** (`AppointmentInstaller`); crews come from `Installer.Crew`.
- **An installer's store limits where they are offered, not who sees them.** `Installer.StoreId` is
  optional (null = every store) and the entity stays `ITenantOwned`, so records of any store can show
  their name. `OfferedReferences.EnsureOfferedInstallersAsync` takes the record's store and refuses a
  *new* assignment of another store's installer.
- **Roles belong to memberships, not to users.** `tenant_memberships.role` is the role in that
  tenant; `users` only identifies the person (plus `is_active` and `is_platform_admin`).
- **Tenant isolation is not left to EF relationships.** The composite keys are plain SQL next to
  EF's own, because EF cannot express `ON DELETE SET NULL (column)` and a composite `SET NULL`
  would try to null the tenant.
- **Status is an append-only event history** (`QuoteStatusEvent`, `RepairStatusEvent`) with a
  denormalised current status on the parent.
- **`FGasRecord` parent FKs cascade** — a record is meaningless without its parent, and the XOR
  check between parents must hold.
- **Document columns hold storage paths** (`quotes.pdf_path`, `repairs.pdf_path`,
  `appointments.report_pdf_path`, `quote_attachments.file_path`). Branding columns
  (`portal_brandings.*_url`, `tenant_brandings.*_url`) hold real public URLs, because those assets
  are public.
- **Sketches are vector JSON** (`FloorPlanSketchJson`, validated by `FloorPlanSketchValidator`);
  `Quote.FloorPlanImageUrl` (raster) is unused.
- **Incentives are rule kinds plus parameters**, not columns: `QuoteAmount` (fixed € or % of the
  equipment list total, per quote) and `InvoiceDiscount` (threshold rates, rounding step, customer
  share).
- **ERP orders are snapshots.** The `ErpOrder` payload is frozen at confirmation in
  `erp_order_exports`, so a later edit never changes what was sent.
