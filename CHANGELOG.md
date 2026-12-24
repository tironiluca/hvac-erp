# Changelog

What changed in HVAC ERP, newest first. `main` deploys continuously, so entries are grouped by day
rather than by version. When a dated section reaches `main`, the *Release* workflow publishes it as a
[GitHub release](https://github.com/tironiluca/hvac-erp/releases) tagged `vYYYY.MM.DD`. A **Deployment** line names whatever an operator must
do: a migration to apply, or a setting to add. The detail of each change is in its commit and in the
[documentation](docs/README.md); the plans are in the [roadmap](docs/ROADMAP.md).

Format: [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Add your line under *Unreleased* in the
same pull request as the change; cutting a release moves those lines under the day's date
([CONTRIBUTING.md](CONTRIBUTING.md#releases)).

## Unreleased

### Added
- **Settings → Company → Needs attention**: each company sets after how many days a quote is without news, how far back
  jobs without a result count, and how long an order may wait for the ERP
  ([#170](https://github.com/tironiluca/hvac-erp/issues/170), [features.md](docs/features.md#needs-attention)).
  **Deployment**: apply the migration `AttentionThresholds` (one new table; nothing changes until a company sets limits).
- **Fun facts** at the end of the statistics: the fastest yes, the record day, the longest streak, the most-haggled quote,
  the power installed and more ([#69](https://github.com/tironiluca/hvac-erp/issues/69),
  [features.md](docs/features.md#statistics-and-reports)). Nothing to do for a deployment.
- **Crew use**, **Week by week** and the average order on the statistics page: the half-days each crew spends on jobs, and
  the quotes created and confirmed in every week, also in the CSV
  ([#69](https://github.com/tironiluca/hvac-erp/issues/69), [features.md](docs/features.md#statistics-and-reports)).
  Nothing to do for a deployment; the figures leave out closed days and leave only if they are entered under *Days off*.
- **How the work goes** on the statistics page: days from a yes to the installation, days to close repairs and
  revisions, and jobs done; *Who and what sells* also by incentive and price range
  ([#69](https://github.com/tironiluca/hvac-erp/issues/69), [features.md](docs/features.md#statistics-and-reports)).
  Nothing to do for a deployment.
- **Who and what sells** on the statistics page: quotes by agent, store, department and client source, and units by
  brand, model and refrigerant, quoted and confirmed, also in the CSV
  ([#69](https://github.com/tironiluca/hvac-erp/issues/69), [features.md](docs/features.md#statistics-and-reports)).
  Nothing to do for a deployment.
- **How quotes are won** on the statistics page: days to a yes, versions and revisions before it, whether calling the
  client back helps, and the open quotes by age, also in the CSV
  ([#69](https://github.com/tironiluca/hvac-erp/issues/69), [features.md](docs/features.md#statistics-and-reports)).
  Nothing to do for a deployment.
- **Needs attention** on the dashboard, for Sales and Admins: quotes nobody has touched for 30 days, overdue follow-ups,
  installations and visits past their day without a result, and orders that did not reach the ERP, each count with its
  list ([#170](https://github.com/tironiluca/hvac-erp/issues/170), [features.md](docs/features.md#needs-attention)).
  Nothing to do for a deployment.
- **Possible duplicates**: an Admin sees which clients may be the same, compares two side by side, and says that they are
  not, or merges them with all their quotes and repairs ([#169](https://github.com/tironiluca/hvac-erp/issues/169),
  [features.md](docs/features.md#possible-duplicates)). **Deployment**: apply the migration `ClientMerges` before the new
  version starts; it adds two tables and lets the audit log take merges.
- **Already a client?** The client form names clients with the same tax code, phone number or e-mail, and asks before
  saving a second one with the same tax code ([#169](https://github.com/tironiluca/hvac-erp/issues/169),
  [features.md](docs/features.md#client-page)). Nothing to do for a deployment.
- **Screens are compared with pictures**: CI opens the key screens (desktop and phone, light and dark, English and
  Italian) and fails when one looks different from the picture in the repository (job *Screenshots*, `npm run visual`;
  [development.md](docs/development.md#screenshot-tests)). Nothing changes for a deployment.
- **Upgrades are tested**: CI fills a database with the newest dated release, upgrades it, and checks that every row is
  kept, that both releases work on it side by side, and that companies stay apart (job *Release upgrade*;
  [development.md](docs/development.md#release-upgrade-test)). Nothing changes for a deployment.
- **No more lost edits**: when two people have the same client, quote or repair open, the second save no longer
  overwrites the first. A dialog says who saved it and when, keeps what was typed, and offers to go on, to load the
  record as it is now or to save over it; a quote that changed since it was opened is not confirmed
  ([features.md](docs/features.md#two-people-editing-the-same-record)). **API**: `rowVersion` on clients, quotes and
  repairs, optional in their `PUT` and in `POST /api/quotes/{id}/confirm`; 409 with `changed` when it is stale.
  **Deployment**: apply the migration `EditedRecords` **before** the new version starts; it adds three columns to
  `clients`, `quotes` and `repairs`, and the running version keeps working.
- **Jobs to schedule, city by city**: ordered *By city*, the list beside the calendar shows each city under its name
  with how many jobs it has, urgent ones and those waiting longest first
  ([features.md](docs/features.md#jobs-to-schedule)). **API**: `sort=city` on `GET /api/appointments/unscheduled` ignores
  how a city was typed and keeps that order within it. No migration.
- **An installer's appointments on their phone**: an Admin gives an installer a private address that the phone's
  calendar subscribes to; it can be replaced or removed at any time
  ([features.md](docs/features.md#on-an-installers-phone)). **API**: `POST` / `DELETE
  /api/admin/installers/{id}/calendar-feed`, and the anonymous `GET /api/calendar-feeds/{key}.ics`. **Deployment**:
  apply the migration `CalendarFeeds` before the new version starts; it adds two columns and an index.
- **Compatible units from a file**: what outdoor units take can be imported from an Excel workbook or a CSV file, many
  at once. It shows what would change before saving, and saves nothing while a line has a problem; the lists can be
  downloaded in the same layout ([features.md](docs/features.md#which-units-go-together)). **API**:
  `POST /api/admin/unit-matrices/import`. No migration.
- **Which units go together**: a company enters what each outdoor unit takes, as its manufacturer publishes it: the
  indoor units, how many at once and the combinations of sizes, with their capacity. The quote wizard then offers only
  what still fits, and a quote that does not fit can be neither saved nor confirmed
  ([features.md](docs/features.md#which-units-go-together)). **API**: `/api/admin/unit-matrices`,
  `GET /api/lookups/products/{id}/matrix`, and `within` on `GET /api/lookups/products`. **Deployment**: apply the
  migration `UnitMatrices` **before** the new version starts; saving and confirming a quote read its tables. It only
  adds tables, so the running version keeps working. Nothing changes until an Admin enters a list under
  *Settings → Company → Catalogue → Compatible units*.
- **How long an installation takes**: a company enters its crews' hours for a unit, an air outlet and each extra, and
  every quote then has an estimate. The jobs in *To schedule* show it, and planning one starts from it, also when it is
  dragged onto the calendar (last part of [#88](https://github.com/tironiluca/hvac-erp/issues/88),
  [features.md](docs/features.md#how-long-an-installation-takes)). **API**: `/api/admin/installation-times`,
  `GET /api/quotes/{id}/installation-estimate`, `estimatedHalfDays` on the jobs to schedule, and `installationHours` on
  extra types. **Deployment**: apply the migration `InstallationDuration` **before** the new version starts; quotes and
  the calendar read what it adds. It only adds a table and a column, so the running version keeps working. Nothing
  changes until an Admin enters the hours under *Settings → Company → Installation times*.
- **Days off**: the company's holidays and closures and its installers' leave are entered from the calendar, which
  shows them on their days. Planning on one asks first, like a double booking, and so does giving leave to someone
  already booked (first part of [#88](https://github.com/tironiluca/hvac-erp/issues/88),
  [features.md](docs/features.md#days-off)). **API**: `/api/days-off`, and `/api/days-off/calendar` for a window;
  `conflicts` has the new kinds `Leave` and `Holiday`, and `installerId` and `installerName` are null for a holiday.
  **Deployment**: apply the migration `DaysOff` **before** the new version starts; planning anything reads its
  table. It only adds a table, so the running version keeps working. After a rollback, days off are not shown and
  in nobody's way, but are kept. Enter the public holidays once, as closed days of every year.
- **How far a job is, and today on the dashboard**: an installation or a repair visit is planned, on the way, in
  progress, done or not done, set from the dashboard, the calendar, or its own page. *Not done* asks why, frees the
  crew and puts the job back in *To schedule*. The dashboard starts with today's jobs, and the installations list
  has a status column and filter ([#87](https://github.com/tironiluca/hvac-erp/issues/87),
  [features.md](docs/features.md#how-far-a-job-is)). **API**: `PATCH /api/appointments/{id}/status`; `status`,
  `statusReason` and `statusAt` on appointments, installations and repair visits; `today` on the dashboard; a
  `status` filter on `GET /api/installations`; repair visits now have a `rowVersion`. Changing the time or the crew
  of what is over is a 400. **Deployment**: apply the migration `AppointmentStatus` **before** the new version
  starts; the dashboard, calendar, installations, repairs, client page and the jobs still to schedule need its
  columns. It adds columns with a default, so the running version keeps working. Existing appointments become
  *planned*. After a rollback, the status is not shown and what was not done takes its crew's time again.
- **Time reserved without a job**: *Reserve time* on the calendar keeps an installer free for a van service, a
  course or a stocktake, for up to 14 days. It is moved like a job and counts for double bookings
  (last part of [#86](https://github.com/tironiluca/hvac-erp/issues/86),
  [features.md](docs/features.md#reserved-time)). The calendar's cards now open from the keyboard too.
  **API**: `POST`, `PUT` and `DELETE /api/appointments/blocks`; the calendar and `conflicts` have a third type,
  `Block`, whose `jobId`, `reference` and `clientName` are null (in `conflicts`, `reference` is what the time is
  for). **Deployment**: no migration, but the database needs `AppointmentLength` (below). After a rollback to the
  release that brought it, reserved time is not shown and no longer in anyone's way, but is kept.
- **Jobs that take several days, and several per quote**: an installation can go on until noon or the evening
  of a later day (up to 14 days). The calendar shows it on each day it takes, a move keeps its length, and
  the double-booking warning checks every day. *Plan another day* adds an installation to a quote that has
  one, and the installation form lists them all. Repair visits can have a time band, which counts for double
  bookings (third part of [#86](https://github.com/tironiluca/hvac-erp/issues/86),
  [features.md](docs/features.md#longer-jobs-and-return-visits)). **API**: `halfDays` on appointments and
  installations, `another` to plan one more installation for a quote, `slot` on repair visits, and a `quoteId`
  filter on `GET /api/installations`. **Deployment**: apply the migration `AppointmentLength` **before** the new
  version starts; the calendar, installations and repairs need its column. It adds an empty column and widens
  a rule, so the running version keeps working. After a rollback, a longer job shows its first day only.
- Roadmap tracks six additional enhancements for concurrent editing, customer deduplication,
  operational exceptions, route optimisation, visual regression and release-upgrade tests
  (issues #168–#173; see the [roadmap](docs/ROADMAP.md)). **Deployment**: no changes; these remain planned work.
- **The jobs still to schedule, beside the calendar**: confirmed quotes without an installation and open
  repairs without a visit, urgent and longest waiting first, with a search. Drag one onto a crew's day, or
  use its *Schedule* button, which asks when and who (second part of
  [#86](https://github.com/tironiluca/hvac-erp/issues/86), [features.md](docs/features.md#calendar)).
  **API**: `GET /api/appointments/unscheduled` and `POST /api/appointments`. **Deployment**: no migration or
  configuration changes.
- **Repair visits on the calendar**, next to the installations: another colour, a band of their own under
  the time bands, a filter by type, and drag to another day or crew (the calendar asks who goes, since a
  visit takes one installer). Visits booked or removed on the repair show up live. The menu entry is now
  *Calendar* (first part of [#86](https://github.com/tironiluca/hvac-erp/issues/86),
  [features.md](docs/features.md#calendar)). **API**: `GET /api/appointments` and
  `PATCH /api/appointments/{id}/schedule` replace `GET /api/installations/calendar` and
  `PATCH /api/installations/{id}/schedule`, and the hub moves to `/hubs/calendar`; the old ones stay for one
  release. **Deployment**: no migration or configuration changes.
- **Period sales reports**: scoped SQL aggregate API, count and value conversion by created quote
  cohort, first-confirmation purchases, monthly trends, agent/store/department/source filters and CSV.
  Quote versions/revisions count separately; amounts are stored quote totals, not payments.
  **Deployment**: no migration or configuration changes.
- **Statistics report preview**: current scoped quote and repair counts, weekly scheduled installation
  chart, and aggregate-only CSV. Confirmed quotes count as purchases; conversion and sales value
  reporting follow. **Deployment**: no migration or configuration changes.
- **Installable online-first app**: a web manifest, application icons and a network-only service
  worker that displays a generic offline notice. No private records are cached and field access
  remains disabled until assignment-only authorization is implemented. **Deployment**: HTTPS as before.
- **A warning before someone is booked twice**: planning an installer who already has work at that time
  names the job in the way and asks before going ahead, whether by drag on the calendar, in the
  installation form or for a repair visit. The API enforces it (409 with `conflicts`, accepted with
  `acceptConflicts`), and work in the company's other stores counts. Repair visits can now be changed and
  removed ([#85](https://github.com/tironiluca/hvac-erp/issues/85),
  [features.md](docs/features.md#double-bookings)). **Deployment**: nothing to apply. A browser tab opened
  before the update must be reloaded to see the question; until then a double booking there is refused.
- **One runner for background jobs**: sending orders to the main ERP is now a job of a common runner,
  ready for the reminders and digests to come. Each job runs on one API instance at a time, is tried
  again by itself when it fails, and shows its last run, outcome and error to platform administrators
  under Settings → Deployment → Background jobs ([#122](https://github.com/tironiluca/hvac-erp/issues/122),
  [features.md](docs/features.md#background-jobs)). **Deployment**: apply the migration `BackgroundJobs`
  **before** the new version starts; without its table, no order reaches the ERP (they wait, and go out
  once it is there). No setting changes.
- **Installers and crews per store**: an installer works for every store, as before, or for one. The jobs
  of the other stores no longer offer them, and the API refuses them there (400); jobs they are already on
  keep them. The calendar and the crews board keep each store's crews apart, so two stores can both have
  a crew 1. Moving an appointment within a crew's row now keeps whoever is on it instead of putting the
  whole crew back. The choice appears once a company has several stores
  ([#66](https://github.com/tironiluca/hvac-erp/issues/66),
  [features.md](docs/features.md#calendar)). **Deployment**: apply the migration
  `InstallerStores` **before** the new version starts; without its column, whatever shows installers
  (dashboard, calendar, repairs, F-Gas records, members, their settings) does not work.
- Company Admins can assign installers to crews on a board using drag-and-drop or a keyboard-accessible move menu (#33).
- **Refrigerants, operations, technicians and certificates on F-Gas records**: a record names a
  refrigerant of a shared list (Settings → Deployment → Lookups, with its global warming potential)
  instead of free text, and an operation (initial charge, top-up, recovery, leak check with its result,
  leak repair, decommissioning) instead of the refill flag; it keeps its CO₂ equivalent, the technician and
  the F-Gas certificates valid that day. Installers and the company get a certificate with its last day.
  The register filters by operation and technician and adds up CO₂ equivalent and recovered gas; the extra
  charge is now shown, and exported, with the operation. A saved view that filtered by movement shows every
  operation until it is saved again ([#101](https://github.com/tironiluca/hvac-erp/issues/101),
  [features.md](docs/features.md#f-gas-register)). **API**: in F-Gas records `isRefill` is replaced by
  `type`, and `POST /api/fgas-records` refuses a gas that is not on the list. **Deployment**: apply the
  migration `FGasRefrigerants` **before** the new version starts; without its columns, F-Gas records,
  installers, company details and sign-in do not work. It fills in the existing records.
- **F-Gas records are voided instead of deleted** (`POST /api/fgas-records/{id}/void`): a wrong record
  stays in the register with who voided it, when and why, and no longer counts towards the kilograms; the
  register filters on it. `DELETE /api/fgas-records/{id}` is gone, and a quote or repair that has records
  can no longer be deleted ([#73](https://github.com/tironiluca/hvac-erp/issues/73),
  [features.md](docs/features.md#f-gas-register)). **Deployment**: apply the migration `FGasVoids`
  **before** the new version starts; without its table, F-Gas records, the register and a client's page do
  not open.
- **Price history of a product** (`GET /api/admin/products/{id}/prices`): what it cost and since when,
  with who changed it, at the end of its form in Settings; edits and imports are both recorded
  ([#75](https://github.com/tironiluca/hvac-erp/issues/75), [features.md](docs/features.md#catalogue)).
  **Deployment**: apply the migration `ProductPriceHistory` **before** the new version starts; without
  its table, no product can be added and no price changed. The history starts with the prices of that day.
- **Quote follow-ups** (`/api/quotes/{id}/follow-ups`): something to do about a quote by a day, for
  oneself or a colleague, added by hand or by a recall that sets the day to call again; *My follow-ups*
  on the dashboard and a *Follow-ups due* filter in the quotes list
  ([#79](https://github.com/tironiluca/hvac-erp/issues/79), [features.md](docs/features.md#follow-ups)).
  **Deployment**: apply the migration `QuoteFollowUps` **before** the new version starts; without its
  table, quotes and the dashboard do not open.
- **Client page** (`/clients/{id}`, `GET /api/clients/{id}/overview`): contact details and every
  appointment, quote, repair, F-Gas record and document of a customer, in place of the edit dialog the
  clients list used to open; a quote or a repair starts from it with the client filled in
  ([#97](https://github.com/tironiluca/hvac-erp/issues/97),
  [features.md](docs/features.md#client-page)). No migration or new setting.
- **Import of open quotes and repairs** (`import statuses … quotes … quote-lines … repairs …
  repair-lines …`, `--store <id>`): the work still open in a previous system, with its lines, at the price
  the customer was told and with the old statuses mapped
  ([#127](https://github.com/tironiluca/hvac-erp/issues/127),
  [import.md](docs/import.md#open-quotes-and-repairs)). No migration or new setting.
- **F-Gas register** (`/fgas`, `GET /api/fgas-records/register` and `…/totals`): the refrigerant records of
  every quote and repair in one list, by period, gas and movement, with kilograms per gas and CSV or
  Excel export; the *F-Gas Records* menu entry opens it
  ([#102](https://github.com/tironiluca/hvac-erp/issues/102),
  [features.md](docs/features.md#f-gas-register)). No migration or new setting.
- **[Concepts](docs/concepts.md)** (roles, the life of a quote, a worked price, a glossary) and
  **[troubleshooting](docs/troubleshooting.md)** pages
  ([#31](https://github.com/tironiluca/hvac-erp/issues/31), [#30](https://github.com/tironiluca/hvac-erp/issues/30)).
- **[Deploy your own](docs/deploy-your-own.md)**: a walkthrough from the Supabase project to a first
  quote, with a checklist ([#72](https://github.com/tironiluca/hvac-erp/issues/72)). `render.yaml` also
  asks for the first administrator's e-mail and generates the encryption key; existing services are not
  affected.
- **Products screen** (Settings → Company → Catalogue; `/api/admin/products`): every field of a product,
  its photo and its active flag, with filters by type of unit and price list
  ([#75](https://github.com/tironiluca/hvac-erp/issues/75),
  [features.md](docs/features.md#catalogue)). A quote can no longer be newly given a retired product
  (400); quotes that have one keep it. No migration or new setting.
- **New revision, new version and duplicate** of a quote, whatever its status, at today's prices, and a
  **comparison** of two quotes side by side; a quote lists the other versions and revisions of its
  number ([#80](https://github.com/tironiluca/hvac-erp/issues/80),
  [features.md](docs/features.md#versions-revisions-and-duplicates)). A saved quote's client field is
  now read-only: a change there was never stored. Deleting a quote that others were made from is
  refused with the reason. No migration or new setting.
- **End-to-end smoke suite** (`npm run e2e`, CI job *End-to-end smoke*): one sale through the real SPA,
  API and Postgres in a browser ([#123](https://github.com/tironiluca/hvac-erp/issues/123),
  [development.md](docs/development.md#end-to-end-suite)). In Development the API now accepts an `http`
  Supabase address, such as a local one. Nothing to do for a deployment.
- **Incentive schemes editor** (Settings → Company → Catalogue; `/api/admin/incentive-schemes`): add,
  edit, retire and delete schemes with only the parameters of their calculation and a live worked
  example, instead of SQL ([#76](https://github.com/tironiluca/hvac-erp/issues/76)).
  `GET /api/lookups/incentive-schemes` now lists retired schemes too, with `active` false. No
  migration or new setting.
- **Store column and filter in the lists**: quotes, repairs and installations show each row's store,
  sortable, with a store filter, for someone who works in several stores with *All stores* selected.
  The list APIs gained `sort=store`, `storeId` (within the caller's stores only) and `storeId` /
  `storeName` on each row. Nothing to do for a deployment: no migration, no setting.
- **Documentation split**: the README is a short front page (pitch, feature table, quick start,
  deploy your own) and the reference moved to topic pages indexed by [docs/README.md](docs/README.md):
  features, tenancy and access, ERP integration, configuration, development, import, deployment and
  the demo. Nothing to do for a deployment.
- **Roadmap as issues**: every open step in `docs/ROADMAP.md` §5–§20 and every open §22 question
  has a GitHub issue, linked from the roadmap and the dashboard (issue links stay clickable there),
  labelled `roadmap`, `area: …` per section and `needs decision` while a product question blocks it.
- **Repository bots**: CodeQL code scanning (C#, TypeScript, workflows; also weekly), path labels
  on pull requests (`backend`, `frontend`, `database`, `translations`, `documentation`,
  `github_actions`) and a welcome comment for a first issue or pull request. Nothing to do for a
  deployment; code scanning results appear under *Security → Code scanning*.
- **Project site** on GitHub Pages (`.github/workflows/pages.yml`): a landing page, the roadmap
  dashboard and an API reference generated from the OpenAPI document, rebuilt from every push to
  `main`. It needs Pages turned on once (Settings → Pages → Source: GitHub Actions).
- **Deploy your own faster**: a *Deploy to Render* button (`render.yaml`, the API with its
  pre-deploy migration) in the README, and each release publishes
  the API image to `ghcr.io/tironiluca/hvac-erp-api` (`:<version>`, `:latest`).
- **OpenSSF Scorecard** (`.github/workflows/scorecard.yml`) with its README badge. No migration or
  new setting for any of these.
- **Try-it demo** on the project site (`/demo/`): the SPA's new `demo` build answers the API in the
  browser from invented data (`frontend/demo/data.json`, recorded by the `DemoDataExport` test), so
  anyone can click through every screen without a server or an account. A deployment's build is
  unchanged except that the SPA now loads its translations relative to `<base href>`; nothing to do.
  The demo seed's client e-mails now use reserved example domains instead of real providers'.

### Changed
- **Frontend formatting**: the SPA's sources are formatted with Prettier, and CI now checks it (`npm run format:check`).
  No change in behaviour ([#29](https://github.com/tironiluca/hvac-erp/issues/29)).
- **Fonts come with the app**: Roboto and the icons are served by the app itself instead of Google Fonts, so a visitor's
  browser no longer contacts Google, and the build needs no network for them. Nothing to do for a deployment; a content
  security policy may drop `fonts.googleapis.com` and `fonts.gstatic.com`.
- **Installations and repair visits are one table**, `appointments`, the base for showing everything on one
  calendar. Nothing changes on screen
  ([#85](https://github.com/tironiluca/hvac-erp/issues/85), [ROADMAP §14](docs/ROADMAP.md#14-one-field-calendar--installations-repairs-surveys)).
  **Deployment**: apply the migration `Appointments` **before** the new version starts; without it the
  calendar, the dashboard and the repairs do not open. The version before goes on working on the migrated
  database, also after a rollback: views stand in for the old tables. Anything of your own that reads
  `scheduled_installations`, `installation_installers` or `repair_schedule_entries` should move to
  `appointments` and `appointment_installers`: the views go in the next release.
- **Supply chain**: GitHub Actions and the API's base images are pinned to an exact commit or digest, which
  Dependabot moves every week. The *Release* workflow has write access only in the job that publishes, and
  releases only the head of `main`: when `main` has moved on, the newer commit's own CI run releases. The
  *Labeler* and *Welcome* workflows verify the head repository, branch and exact commit when they ask
  GitHub which pull request they are for instead of reading a file
  its run wrote, no checkout leaves credentials behind, and a release or a Pages deploy started by hand
  runs only from `main`. No migration or setting to change.
- **Vercel deploys only `main` and branches named `preview/…`** (`frontend/vercel.json`), so that previews
  of pull requests no longer use up the plan's daily deployments and hold back production.
  **Deployment**: nothing to do, unless the SPA is on Vercel and its production branch is not `main`: then
  put that branch's name in `vercel.json` ([deploy-your-own.md](docs/deploy-your-own.md#3-a-static-host-the-spa)).
- **Angular 22** and TypeScript 6.0 ([#44](https://github.com/tironiluca/hvac-erp/issues/44)). No
  dependency advisory is waived any more. **Deployment**: the host that builds the SPA needs Node.js
  22.22.3 or later, 24.15 or later, or 26 (on Vercel, 22.x and 24.x both do).
- **The SPA's API types are generated** from the API's OpenAPI document, now committed as
  `backend/openapi.json`; CI fails when either is stale ([#35](https://github.com/tironiluca/hvac-erp/issues/35),
  [development.md](docs/development.md#api-types)). The document (Swagger, API reference) now says which
  fields are nullable and required, names query parameters in camelCase and no longer lists
  `searchTerm`, which never did anything. Requests and responses are unchanged. No migration or new
  setting.
- The docs describe the SPA on any static host rather than on Vercel. `write-env.mjs` now fails a
  build on a missing `HVAC_*` setting only with `HVAC_REQUIRE_ENV=1` (it no longer reacts to
  `VERCEL=1`): a deployment that relied on that sets `HVAC_REQUIRE_ENV=1` in its build settings.
- Backend dependencies (Dependabot #40, minus one): ASP.NET Core / EF Core 10.0.16 (and the pinned
  `dotnet-ef` tool), Npgsql 10.0.4, OpenTelemetry instrumentation 1.22, Sentry 6.13, Swashbuckle
  10.3, MessagePack 2.5.307, test SDK and runner patches. QuestPDF stays on 2026.8: from 2026.9 a
  font family that is not bundled stops PDF generation, and the templates default to Calibri, which
  is not; Dependabot skips it until the fonts are bundled
  ([#42](https://github.com/tironiluca/hvac-erp/issues/42)). No migration or new setting.

### Fixed
- In the dark theme, what the browser draws itself is dark too: the calendar icon of the date fields on the Statistics page
  was black on black.
- On a phone, a long status in a list no longer squeezes the client's column until dates and words break in the middle;
  the Statistics page has the margins of every other page; the quote wizard shows the names of its steps in full.
- `node scripts/a11y-audit.mjs --dark` checked the light theme: it set the browser's colour scheme, and the app keeps
  its own setting. It now sets that one; the screens have no violations in it, wide or on a phone.
- A list opened with a filter already in its address (a saved link, a reload) shows that filter's value again; the
  list was filtered but the dropdown looked empty. The app now loads its language before the first screen.
- The calendar, the dashboard's week and the statistics start the week on Monday until someone chooses
  another day; without a choice they started on Sunday.
- A calendar card taller than half its day no longer has its lower lines cut off in the week view.
- Cancelling *Recall client* no longer marks the quote as recalled.
- The calendar's month view can be scrolled sideways from the keyboard on a narrow screen.
- A new deployment refused every quote with an installation: the first company had no service items
  unless `seed`, with its sample data, was run. `migrate` now adds what the pricing needs while nobody has
  signed in yet. No change for a deployment in use.
- **Supabase secret keys** (`sb_secret_…`) are sent in the `apikey` header only, as Supabase requires; they
  also went in the `Authorization` header, which refuses them. **Deployment:** Supabase retires the legacy
  `service_role` and `anon` keys at the end of 2026. A deployment that still uses them creates the new
  keys (Supabase *Settings → API Keys*), puts the secret one in `Supabase__ServiceRoleKey` and the
  publishable one in `HVAC_SUPABASE_PUBLISHABLE_KEY` (rebuild the SPA), then deactivates the old ones.
- A refused sign-in or sign-out was explained in Italian whatever the interface language. An
  unexpected answer from the sign-in service now has a translated message too.
- Going from one quote straight to another (global search) changed the address but left the first quote
  on screen; the same for repairs.
- Saving a later version or revision of a quote dropped its link to the first quote of its number.
- The quote wizard's preview could show an invoice discount one rounding step below the saved quote when
  the amount was an exact multiple of the step (floating point, e.g. 100 € × 1.15 raised to the next
  5 €). Saved prices were right.
- Saving a draft that carried a retired incentive scheme dropped the scheme, and its amount, from the
  quote: the form was never told about it.
- **npm advisories**: `parse5` 8.1.1 and `http-cache-semantics` 4.3.0 (both indirect) clear two high
  advisories published on 2026-12-22. Nothing to do for a deployment.
- PDF templates now offer bundled Carlito, Liberation Sans/Serif/Mono and Lato, with legacy
  font names resolved automatically. QuestPDF 2026.9.2 renders without system fonts; Dependabot
  may update it again ([#42](https://github.com/tironiluca/hvac-erp/issues/42)).
  No migration or new setting; rebuild and redeploy the API.
- **Welcome and Labeler** never ran on pull requests: their `pull_request_target` runs failed at
  startup. They now run from `main` through `workflow_run` after a new *Pull request intake* workflow,
  which runs on the pull request with no permissions and only records its number. Nothing to do for
  a deployment.

## 2026-12-20

The first published release.

### Added
- **GitHub releases from this changelog**: the *Release* workflow (`.github/workflows/release.yml`)
  runs after CI passes on `main` and publishes the newest dated section as a release tagged
  `vYYYY.MM.DD` (`.github/scripts/changelog-release.mjs`, also checked in CI's *Markdown links*
  job), once per date. No migration or new setting.
- **Community and front page**: the README opens with badges, a feature overview, screenshots
  taken from invented data (`frontend/scripts/screenshots.mjs`, `docs/screenshots/`) and a
  getting-started summary. Added issue forms (bug report, feature request), `CODE_OF_CONDUCT.md`
  (Contributor Covenant 2.1), `SUPPORT.md` and weekly grouped Dependabot updates (NuGet, npm,
  GitHub Actions; major versions left out). Questions and ideas go to GitHub Discussions.
  No migration or new setting.
- **Structural lookup editor** (platform administrators): Settings → Deployment → Lookups edits the
  label, description, colour, order and active flag of the repair and quote statuses, VAT options,
  day slots, quote departments and duct system types (`/api/platform/lookups`); codes the
  application relies on cannot be retired. `/api/lookups/*` now also list retired rows, with
  `active` false, so records that use one keep it; a retired code newly chosen is refused (400).
  No migration or new setting.
- **Bulk actions on lists**: tick rows (or a whole page) on the clients, quotes, repairs and
  installations lists, export just those, and move many repairs to one status in one go
  (`POST /api/repairs/status`, Sales / Admin, all or nothing). No migration or new setting.
- **Filtered CSV and Excel downloads** from shared tables, including all pages in the current
  sort order and only selected columns. No migration or new setting.
- **Saved table views** with named browser presets, automatic last-view restore within a tab and
  a reset action. Scoped per user, company, store selection and list. No migration or new setting.
- **Table column chooser**: show, hide and reorder wide columns, reset the layout, and bookmark it
  in the list URL. Paging, filters, sorting and the phone summary are unchanged. No migration or
  new setting.
- `CONTRIBUTING.md`, `SECURITY.md` (private vulnerability reporting, scope, how data is protected) and
  this changelog.
- CI checks every relative link and `#anchor` in the repository's Markdown files
  (`.github/scripts/check-links.mjs`).
- **Audit trail**: who changed a company's access, settings, catalogue or clients, and who deleted a
  quote, repair, installation or F-Gas record, with old and new values (secrets only as changed),
  written in the same transaction as the change. Admins read it under Settings → Company → Audit
  log (`GET /api/audit-entries`). Needs migration `AuditTrail`.
- **Reference lists**: a company's Admin adds, edits, retires and deletes its installers, operators and
  client sources under Settings → Company → Reference lists (`/api/admin/installers`, `/operators`,
  `/client-sources`). An entry a record names cannot be deleted, only retired (`active` false), and the
  pickers stop offering it. Needs migration `ReferenceListsActive` (adds `active`, default true, and one
  index per list); the previous release keeps working on the migrated schema.
- **Catalogue screens**: a company's Admin edits its product types, service items, extra types and price
  lists, with the discount ladder, under Settings → Company → Catalogue (`/api/admin/product-types`,
  `/service-items`, `/extra-types`, `/price-lists`). Service items and extra types a quote or repair names
  are retired, not deleted; coded service items the pricing reads keep their code and stay active. The
  lookups now return retired service items and extra types (`active` false), and the quote and repair
  forms offer them only where already used (the API refuses one newly put on a quote or repair, 400).
  Needs migration `CatalogueAdmin` (adds `active` to
  `service_items`, default true, and one index per list); the previous release keeps working on the
  migrated schema.
- **Client data export**: for a data-access request, an Admin exports everything held about a client
  (registry entry, quotes, ERP orders, repairs, installations, F-Gas records) as one JSON file from the
  client dialog (`GET /api/clients/{id}/export`). Each export is logged in the audit log as *Exported*.
  Needs migration `AuditExportedAction`.
- The hosted copy of the roadmap dashboard is refreshed from `main` by whoever merges a roadmap change
  ([CLAUDE.md](CLAUDE.md), *Pull requests*; a line in the pull-request checklist).
- **Legacy import**: `dotnet run -- import <kind> <file.csv> … [--apply] [--tenant <id>]` loads clients,
  price lists and units from a previous system's CSV exports, repeatably and with a dry run
  ([docs/import.md](docs/import.md)). No migration.
- **Global search** in the toolbar (`Ctrl+K`, `⌘K` or `/`): clients, quotes and repairs in one box,
  keyboard driven (`GET /api/search`). Needs migration `GlobalSearchIndexes`, which enables the
  `pg_trgm` extension and adds trigram indexes.
- **Optional two-step sign-in (TOTP)**: set up an authenticator app under *Security* in the user menu;
  the API then refuses a password-only session (403 with `mfa`) and the SPA asks for the code.
  `Auth:RequireMfaForAdmins` makes it compulsory for Admins and platform administrators.
- **Test connection** on the ERP connection screen: checks the saved connection with
  `GET {address}/ping` (new in the `Http` contract; the mock ERP answers it) and says whether the ERP
  answered, accepted the key, or could not be reached.

- **Performance budget**: the quote wizard's unit fields search the catalogue as you type
  (`GET /api/lookups/products` now takes `search`, `limit` and `ids`; without `limit` it answers the
  first 50 rather than the whole catalogue). `seed-demo --scale N` builds a load-test dataset, and
  `LoadBudgetPostgresTests` holds the lists and searches to 300 ms on ten times the demo. No migration.

- **Module switches**: `Modules:Disabled` (e.g. `Erp,FGas`) switches off the ERP integration or the
  F-Gas records for a whole deployment: their screens and form sections disappear and their endpoints
  answer 404. `GET /api/me` now lists the modules that are on (`modules`). Nothing to do for a
  deployment that keeps everything; no migration.

- **Accessibility pass** (WCAG 2.1 AA, checked with axe-core): named icon buttons, toggles and
  spinners, one navigation and banner landmark, a *Skip to content* link, a named search dialog,
  heading order, labelled colour fields, readable month-view day numbers, and `main` / `h1` on the
  sign-in pages. `npm run check:a11y` runs in CI; `frontend/scripts/a11y-audit.mjs` is the full
  audit. No migration.

### Changed
- Frontend dependencies (Dependabot #37, minus one): `@supabase/supabase-js` 2.120, `@sentry/angular`
  11.27, `@jsverse/transloco` 8.4.1, `tslib` 2.9, `zone.js` 0.16.4, `prettier` 3.10.
  `@material/material-color-utilities` stays on 0.3: 0.4.0 has an unresolvable ES module import, and
  Dependabot skips it. The initial bundle is now 919 kB, over the 900 kB warning budget (error at
  1.2 MB), mostly from the larger Supabase client. GitHub Actions moved to `checkout` v7,
  `setup-node` v7, `setup-dotnet` v6 and `upload-artifact` v7 (Dependabot #36). No migration or new
  setting.

### Fixed
- The API refused nothing when a client, quote, installation, repair visit or member was given a
  retired installer, operator or client source (only the pickers hid them): such a newly chosen entry
  is now refused with 400, while a record keeps the one it already names. No migration.
- An access change (a member, their stores, a store) saved with its audit entries could leave a
  sign-in answer cached from just before the commit for up to the cache's lifetime: the access cache
  is now cleared again when the transaction commits.

### Deployment
- Apply migrations `AuditTrail` and `AuditExportedAction` (the pre-deploy `migrate` does it; the second
  only widens the audit log's action check, so the previous release keeps working).
- Apply migration `GlobalSearchIndexes` (pre-deploy `migrate`). It runs `CREATE EXTENSION pg_trgm`
  when the extension is not there yet, so the migrating role needs that right (Supabase's `postgres`
  role has it); the indexes are built in the migration's transaction, quick for a few thousand rows.
- Optional: `Auth__RequireMfaForAdmins=true` to require an authenticator for Admins. TOTP must be on in
  Supabase Auth → Multi-Factor (default); it needs no migration.
- ERP integrations on the `Http` connector: add `GET {address}/ping` (2xx with the key) for *Test
  connection*; orders and status reads work without it.

## 2026-12-17

### Added
- **Migrations on deploy**: `dotnet HvacErp.Api.dll migrate` applies pending migrations and exits
  (`--list` only shows them). It is meant as the host's pre-deploy command, and a failure stops the
  deploy. CI's *Migration safety* job flags drops, renames and retypes in new migrations; the two-release
  rule is in [ARCHITECTURE.md](docs/ARCHITECTURE.md).
- **More languages as data**: a third UI or PDF language is a translation file, not code. CI fails when
  a key is missing from any language.

### Deployment
- Optional: Render's Pre-Deploy Command `dotnet HvacErp.Api.dll migrate`, with the session-pooler
  connection string.

## 2026-12-16

### Added
- **Lists page, sort and filter on the server**: clients, quotes, repairs and installations take `page`,
  `size`, `sort`, `search` and their own filters, and answer `{ items, total, page, size }`. This removes
  the silent 100-row cap. The SPA's shared `hvac-data-table` keeps the list state in the URL.
- **Settings as one tree**: deployment → company → store, with a breadcrumb, replacing nine separate
  menu entries.
- **Per-company look and ERP connection**: each company has its own colours, title and logos after sign-in
  (and on its PDFs), and its own ERP address and API key. The key is encrypted at rest and never sent
  back.
- **ERP order status read back**: the order's state in the ERP and its invoice number appear on the quote
  and in Settings → ERP exports.
- **Telemetry**: OpenTelemetry traces and metrics, including ERP outbox depth and age and job outcomes,
  to any OTLP collector.
- **Edge protection**: rate limits per user and per client address, HSTS, and forwarded headers from a
  configured number of proxies. The mock ERP is refused in Production unless explicitly allowed.
- **Dependency and secret scanning** in CI: NuGet and npm advisories, and gitleaks over the whole history.
- A roadmap dashboard generated from `docs/ROADMAP.md`, and a pull request template.

### Changed
- Sign-in resolution is cached for 5 seconds per user. Access changes made on the same instance apply at
  once.
- Angular 21.2 patch release and fixed tooling dependencies.

### Fixed
- Two quotes created at the same moment in one store could get the same number. Numbers are now taken
  under a per-store database lock.

### Deployment
- Migrations `ErpOrderStatus`, `TenantSettings`, `ClientListIndex`, `ListIndexes`.
- New settings: `Secrets__EncryptionKey` (before any company saves an ERP key) and
  `Edge__ForwardedHops=1` on Render. Optional: `OTEL_EXPORTER_OTLP_ENDPOINT` / `_HEADERS`,
  `Auth__AccessCacheSeconds`. `Erp__Provider`, `Erp__BaseUrl` and `Erp__ApiKey` are gone: each company
  sets its own connection.
- If the mock ERP must keep running in Production, add `MockErp__AllowInProduction=true`.

## 2026-12-15

### Added
- Administration screens: **Stores**, **Members** (invitations by e-mail), **Company** for a company's
  Admin, and **Companies** for the platform administrator.
- **Set-password** page for invitations and recovery links, and **Forgot password?** on the login page.
- ERP exports: an admin list with bulk retry and a dashboard alert when an export failed. The outbox
  claims each export with `FOR UPDATE SKIP LOCKED`, so several API instances never push an order twice.

### Changed
- Lists fit a phone: compact two-column rows below 720 px.

### Security
- Patched two high-severity package advisories (SignalR Redis backplane, `Microsoft.Bcl.Cryptography`).

### Deployment
- Supabase Auth: Site URL set to the SPA, and the SPA's `/auth/set-password` in Redirect URLs.

## 2026-11-10

### Added
- **Multi-tenancy**: companies (tenants), stores and memberships. Isolation is enforced by the database
  context, composite foreign keys and row-level security. Access comes only from a membership, and there
  is a company and store switcher in the toolbar.
- Tenant administration API (stores, members, e-mail invitations) and platform API (create a company with
  its first store, defaults and Admin).
- `docs/ROADMAP.md`, `docs/ARCHITECTURE.md` and the contributor guide (`CLAUDE.md`).

### Security
- Documents (PDFs, attachments) are **private**: rows keep the path, and endpoints issue ten-minute
  signed links after loading the record.
- Attachments are accepted by their bytes (photos and PDF only).
- A quote cannot be deleted once it is scheduled or its order is in the ERP.
- Sign-in no longer provisions unknown users as Sales.

### Deployment
- Migrations `MultiTenancy` (apply together with this release; Postgres 15 or later) and
  `PrivateDocumentStorage`. Then follow the bucket steps in the README: create the public bucket, run
  `move-branding-assets`, then make the documents bucket private. `Bootstrap__AdminEmail` for a fresh
  database.

## 2026-11-09

### Added
- Per-quote extended warranty, as a fixed € or a % of the equipment list total.
- **Main-ERP integration**: confirming a quote queues its order in an outbox, and a worker pushes it with
  back-off. Includes a mock ERP for development.
- Line options priced per line, as a % of the list price or a fixed € per unit.

### Deployment
- Migrations `LineIncentiveMode`, `QuoteLevelWarranty`, `ErpIntegration`.

## 2026-11-07

### Added
- **Initial public release**: clients, quotes with a pricing engine and PDFs, repairs and revisions,
  installations with a real-time calendar, F-Gas records, white-label branding, a PDF template editor and
  a floor-plan sketch. English defaults, with Italian built in.
- **Incentive schemes as data**: tax incentives, fees, invoice discounts and line options are rows, not
  code.

### Deployment
- A new database applies every migration up to `IncentiveSchemes` (on a fresh database: the `migrate`
  command).
