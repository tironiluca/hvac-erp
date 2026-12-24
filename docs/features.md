# Features

What each part of HVAC ERP does, screen by screen. Configuration is in [configuration.md](configuration.md); the ERP connection has its own page, [erp-integration.md](erp-integration.md); companies, stores, roles and sign-in are in [tenancy-and-access.md](tenancy-and-access.md).

- [Screenshots](#screenshots)
- [Needs attention](#needs-attention)
- [Statistics and reports](#statistics-and-reports)
- [Installable app](#installable-app)
- [Client page](#client-page): [possible duplicates](#possible-duplicates)
- [Quotes](#quotes): [which units go together](#which-units-go-together), [versions and revisions](#versions-revisions-and-duplicates), [follow-ups](#follow-ups), [incentive schemes](#incentive-schemes), [floor-plan sketches](#floor-plan-sketches)
- [Calendar](#calendar): [longer jobs](#longer-jobs-and-return-visits), [how far a job is](#how-far-a-job-is), [reserved time](#reserved-time), [double bookings](#double-bookings), [jobs to schedule](#jobs-to-schedule)
- [Lists](#lists): [paging and filters](#paging-sorting-and-filters), [columns](#columns), [saved views](#saved-views), [exports](#table-exports), [bulk actions](#bulk-actions), [phones](#lists-on-phones)
- [Global search](#global-search)
- [Settings](#settings): [branding](#branding), [reference lists](#reference-lists), [catalogue](#catalogue), [structural lookups](#structural-lookups), [background jobs](#background-jobs), [module switches](#module-switches)
- [Records and privacy](#records-and-privacy): [documents](#documents), [audit log](#audit-log), [client data export](#client-data-export)
- [Accessibility](#accessibility)

## Screenshots

| | |
|---|---|
| ![Dashboard: quotes awaiting action, today's jobs with their status, and follow-ups](screenshots/dashboard.png) | ![Quotes list with status chips, saved views, columns and export](screenshots/quotes.png) |
| **Dashboard**: what needs attention today | **Quotes**: filter, sort, save views, export |
| ![Repairs list with two rows ticked and the bulk-actions bar](screenshots/repairs-bulk-actions.png) | ![Settings, Deployment, Lookups: the repair statuses with their colours and order](screenshots/settings-lookups.png) |
| **Repairs**: bulk status changes and exports | **Settings**: the lookups a platform administrator edits |
| ![The dashboard in dark mode](screenshots/dashboard-dark.png) | ![The repairs list on a phone](screenshots/phone-repairs.png) |
| **Dark mode** | **On a phone** |

The screenshots use invented demo data; `frontend/scripts/screenshots.mjs` takes them again.

## Needs attention

For Sales and Admin, the dashboard counts what someone has to step in on, in the stores in view, and each count opens the list of exactly those records:

| Counted | What it takes | Opens |
|---|---|---|
| Quotes without news | Open, created in the last 180 days\*, and for 30 days\* no status, edit or follow-up done, with nobody due to call. Not a quote replaced by a later revision, nor one whose number has a confirmed quote | Quotes |
| Quotes with an overdue follow-up | A follow-up still to do whose day has passed, whoever it is for | Quotes |
| Installations past their day | The last day has passed, up to 60 days\* ago, and they are neither done nor not done | Installations |
| Repairs with a visit past its day | The same for a visit, while the repair is open | Repairs |
| Orders the ERP did not accept | Failed exports (Admins, with the ERP module on) | Settings → Company → ERP exports |
| Orders waiting for the ERP | Queued for more than 24 hours\*, when retries have long given up, so the connection is off or the worker is not running (Admins, with the module on) | The same, under *Waiting over … h* |

\* The usual limits. A company's Admin sets its own under **Settings → Company → Needs attention** (`GET/PUT /api/admin/attention-limits`), for all its stores: up to 730 days, or 720 hours for an order, and an old quote always counts for longer than it takes to be without news. The dashboard's counts, the texts that name a limit and the lists follow at once. Changes are in the audit log.

A quote is in one of the first two rows at most: with a call planned it is not idle, and once that day has passed it is overdue. The list shows what it was narrowed to as a chip above the table; removing it shows everything again. Days are the user's own (`today`). The counts come from `GET /api/dashboard/attention?today=…`, and the same rule filters the lists: `GET /api/quotes`, `/api/repairs` and `/api/installations` with `attention=<kind>&today=…`, and `GET /api/erp-exports?status=Stalled`. Documents a job still lacks are not counted: no rule says yet which ones it needs.

## Statistics and reports

Open **Statistics** from the navigation. The operational snapshot uses the same server-side scoped dashboard
aggregates as the home page: current quote pipeline and open repair counts, confirmations in the
last 30 days, and scheduled installations for the chosen week (including zero-count days).
Change the company or store using the global switcher. Previous and next week change only the
installation counts. Export CSV saves only the displayed aggregate counts and their time basis,
not client details.

The sales report reads `GET /api/statistics`: an inclusive UTC date range of up to 366 days (both
dates omitted means the last 30 UTC days), with optional store, agent, department and client source
filters. All filters narrow the caller's current store scope. A quote record created within the
period counts once; a version or revision is a separate record. The count/value conversion numerator
is the subset with a confirmation before the end of the period, independent of when in the period
they were created. Purchase metrics count each quote's first confirmation within the selected period,
even for quotes created before it; a repeated confirmation does not create another purchase.
The monthly chart groups the cohort by creation month with empty months shown as zero. Amounts use
the current stored final price in EUR, not historical issued amounts, payments or external ERP
acceptance. A zero denominator has no conversion rate. Sales CSV includes the applied period and
filter IDs, totals and monthly aggregates. Remaining metrics are tracked in [roadmap §7](ROADMAP.md#7-statistics).

**Average order** is the value of the quotes confirmed in the period by their number; the parts of units and installation are
those of the quotes, before rounding.

**Week by week** counts, for every week from Monday, the quotes created and those confirmed for the first time (`weeks` in the
same answer, and in the CSV). A week stands in the month of its Thursday. Only the days inside the period count, so its first
and last week may be partial. The colour of a cell is its part of the busiest week, of quotes and of confirmations apart.

**How quotes are won** follows the same filters (`cycle` in the same answer, and in the CSV):

| Shown | How it is counted |
|---|---|
| Days to a yes | The median, and how many took at most 7 and 30 days, over the quote numbers whose first yes falls in the period: from the first quote of the number to the first confirmation of any of its versions and revisions. A confirmed quote reopened as a revision is not won again |
| Versions and revisions before a yes | How many were made after the first quote and before the yes, on average over the same numbers |
| Won after calling the client back | Of the quotes created in the period with a recall before any yes, the share confirmed by its end, next to the share of those without one. It compares, it does not prove: who says yes at once is never called |
| Open quotes by age | Quotes a client can still say yes to, by days since they were created, with their value: as of today (UTC) whatever the period. Not one replaced by a later revision, nor one whose number is won; two open versions of a number both count. The *Open quotes* tile of the snapshot counts every quote not confirmed, so it can be higher |

**Who and what sells** breaks the same quotes down (`GET /api/statistics/breakdown?by=…`, with the report's period and
filters): created in the period, and confirmed by its end, with the value of the confirmed ones, the most sold first, at most 50 rows.

- By **agent**, **store** (with more than one), **department**, **client source** or **price range** it counts quotes, at their final price: the rows add up to the report.
- By **incentive** it does the same, but a quote with two incentives is under both, and one without any under *Not set*.
- By **brand**, **unit** or **refrigerant** it counts the units on those quotes, at their net list price, before the
  quote's own discounts, work and rounding. The same model in two price lists is one row. The refrigerant is that of the outdoor units.
- What is not set (a quote without an agent, a client without a source) has its own row. The sales CSV carries the breakdown on screen.

**How the work goes** (`GET /api/statistics/operations`, and in the CSV) follows the period and the store only:

| Shown | How it is counted |
|---|---|
| Days from a yes to the installation | The median, and how many took at most 30 days, over the quotes whose first installation day falls in the period: calendar days from the first confirmation. A day marked *not done* is no installation; one still planned counts |
| Days to close a repair, or a revision | The median, and how many took at most 7 days, over those closed in the period and not reopened since, from the day they were entered. Closed by the installers is closed: the office's own closing later adds nothing. *Opened* counts those entered in the period |
| Jobs done | Of the installations and repair visits whose last day falls in the period, the share done among those done and not done. The ones without a result are counted beside it; reserved time is not a job |
| Crew use | Half-days with an installation or a visit out of the available ones, added up over the installers of a crew who still work here. Available are the mornings and afternoons from Monday to Friday, without closed days, the installer's leave and reserved time. A visit without a time of day takes one half-day, and several in the same half take it once; what was *not done* takes none. Work on a weekend or a day off is counted apart, after the `+` |

An installer who works for several stores counts with the work of all of them, also in a store the reader does not see: only the
number of half-days is shown. The figures are by crew, never by person.

**Fun facts** (`GET /api/statistics/fun-facts`) are the records of the same period and filters, a card each. They are not in the
CSV. A *yes* is the first confirmation of a quote number, as in *How quotes are won*; days are UTC. A card with nothing to
tell is left out.

| Card | What it tells |
|---|---|
| Fastest yes | The shortest time from the first quote of a number to its yes, with a link to the quote. One created and confirmed at the same moment, as an import may leave it, does not count |
| Record day | The day whose yeses are worth the most |
| Longest streak of yeses | Days in a row with a yes, from two up. A Saturday or Sunday without one neither ends it nor counts |
| Day of the most yeses | The weekday, from five yeses up |
| Most-haggled quote | The most versions and revisions made before a yes, from two up, with a link to the quote |
| Power installed | The rated BTU/h of the outdoor units on the quotes whose first installation was in the period, up to today, and was not *not done* |
| Low-impact gas | Of the outdoor units on the quotes that got a yes, those whose refrigerant has a GWP under 750; a unit without a gas of the *Refrigerants* list is left out |

## Installable app

On an HTTPS deployment, a supported browser can install HVAC ERP from its browser menu (on
iOS, use Safari's Add to Home Screen). It opens in a standalone window. The service worker
always uses the network and never caches customer records, documents, credentials, or API
responses. Offline navigation to the app displays a generic reconnect message, not stale data.
The current app still requires a connection. Individual technician accounts with access limited
to assigned jobs, the field workspace and an offline queue remain in
[roadmap §15](ROADMAP.md#15-technician-mobile-app-pwa).

## Client page

`/clients/{id}` is where a customer opens from the clients list, the global search, a quote or a repair, and after *New client*. It shows their contact details (numbers to call, who referred them) and, newest first, everything done for them:

| Panel | What is in it |
|---|---|
| Appointments | Installations and repair visits together: the coming ones first, starting with the next, then the past ones, each with [how it went](#how-far-a-job-is) |
| Quotes, Repairs & Revisions | As in their lists, with status and amount |
| F-Gas Records | Those of the client's quotes and repairs; hidden while the `FGas` [module](#module-switches) is off |
| Documents | Quote PDFs, work orders and uploaded photos; each opens through its own record ([documents](#documents)) |

**Already a client?** While a client is being entered or edited, the form looks for others with the same tax code or VAT number, phone or mobile number, or e-mail, however they were typed (spaces, dots, `+39`, `IT`), and names up to five with what they share and a link to each. A shared number or e-mail is only a hint: families and offices share them. The same tax code is almost certainly the same customer, so saving asks first; a branch of the same company can still be saved as a client of its own. The API offers it to Sales and Admins as `POST /api/clients/matches`, which saves nothing and looks only within the company.

A panel shows five records and *Show all* the rest, up to the newest 50 of each kind, with the total beside its title. The page reads `GET /api/clients/{id}/overview`, open to every role. A client belongs to the company and their records to a store, so the page shows the records of the stores the user is working in. Sales and Admin users edit the client there and start a quote or a repair with the client filled in (`/quotes/new?clientId=…`, `/repairs/new?clientId=…`).

### Possible duplicates

*Clients → Possible duplicates* lists, for a company's Admin, the pairs of clients who may be the same: the same tax code first, then the same phone number or e-mail (`GET /api/clients/duplicates`). Left out are pairs with two different tax codes, and a number or address that more than five clients share, such as a property manager's. Nothing is ever merged by itself. Opening a pair puts the two side by side, with how many quotes and repairs each has in every store, and there are two ways on:

- **Not the same**: the pair is remembered and no longer proposed, neither here nor when one of the two is edited (`PUT /api/clients/duplicates/distinct`, which also takes it back).
- **Merge** (`POST /api/clients/{id}/merge`): the Admin chooses which client stays and, for each field that differs, whose value it takes; a gap is filled from the other unless said otherwise. The quotes and repairs of the other client, with their appointments, F-Gas records and documents, and the clients they referred move to the one that stays, and the other is removed, in one transaction. It cannot be undone; the [audit log](#audit-log) keeps everything the removed client held.

The code of the removed client stays with the one that is kept, as a *former code* on their page: searches find them by it, a repeated [import](import.md) brings its rows to them, and no new client can take it.

A merge is refused while the two have different tax codes (correct the wrong one first), while an order of the client that would go has not reached the ERP, since the order names that code (send it, or keep that client instead), and while some of the company's stores are outside the Admin's own. If either client changed since they were compared, or a quote comes in during the merge, nothing is merged and the comparison opens again.

## Quotes

A quote is priced by the server's pricing engine (`QuotePricingService`) from catalogue units, a price list with its discount ladder, ducted systems, extras, VAT and incentive schemes; the wizard's live preview (`quote-price-estimate.ts`) mirrors it, and a quote prints as a PDF.

### Which units go together

Manufacturers publish which indoor units each outdoor one takes: the models, how many at once, and which sizes together. A company's Admin enters that under **Settings → Company → Catalogue → Compatible units** (`GET /api/admin/unit-matrices`, `PUT` / `DELETE /{productId}`, `AdminOnly`), one outdoor unit at a time:

- the **indoor units** it takes, from the catalogue, up to 200, each with its **size** as the manufacturer's table writes it (`25`, `35`);
- how many it takes **at most** (1–20), if the document says so;
- the **combinations** of sizes allowed, up to 1,000, typed or pasted one a line, with their cooling and heating capacity in kW when known: `25+25+35 6.8 8.2`. The order of the sizes does not matter;
- the **source**: document, edition and page.

**From a file.** *Import from a file* reads many outdoor units at once from the first sheet of an Excel workbook (`.xlsx`) or a CSV file, 2 MB at most (`POST /api/admin/unit-matrices/import`). It first says what the file would change, unit by unit, and saves only when that is confirmed (`?apply=true`). If any line has a problem, nothing is saved. *Download* writes the lists there are as a workbook that can be changed and imported again; the import dialog has an example.

| Column | Holds |
| --- | --- |
| `brand`, `outdoor` | The outdoor unit. Left empty, it is the one on the row above. `outdoor` is the one column needed |
| `max_indoor_units`, `source` | How many it takes at most, and the document; once is enough. Different sources are joined |
| `indoor`, `size` | An indoor unit it takes; `indoor_brand` if the brand is another |
| `combination`, `cooling_kw`, `heating_kw` | Sizes allowed together and their capacity. A row can have an indoor unit and a combination side by side |

- A unit is found by its model, ignoring case, spaces and hyphens, or by the code alone: `FTXM25R` finds *Perfera FTXM25R*. A code that fits several models is a problem, not a guess. A unit that is in several price lists gets the same list in each.
- The indoor units in the file replace those of the outdoor unit, and so do the combinations. What the file does not give for an outdoor unit stays, and so do the outdoor units it does not name.
- Numbers take a comma or a point, and headers ignore case, spaces, `_` and `-`, as in the [import from a previous system](import.md).

The form can start from what another outdoor unit takes, and the form of an outdoor unit under *Products* links to it. Changes are in the [audit log](#audit-log), except the single combinations.

**On a quote**, an outdoor unit with such a list takes nothing else. The wizard says how many units it takes and from which source, its search offers only the indoor units that still fit beside those chosen, and it shows the capacity of the combination they make. It warns about units that do not go together, and the API refuses to save or to confirm such a quote (400). With several outdoor units on the line, the indoor ones must split into a combination for each; above four, only the list and the number are checked. Without combinations, any of the listed units go together as far as their number and their power allow.

An outdoor unit **without a list** is checked as before: the same refrigerant, unless it is hydronic, and enough power. So the lists can be entered brand by brand. A list entered later does not touch confirmed quotes, and a [revision, version or duplicate](#versions-revisions-and-duplicates) is still made; it has to fit when it is next saved or confirmed. `GET /api/lookups/products/{id}/matrix` gives the list to every role that quotes.

### Versions, revisions and duplicates

A quote is numbered per store as number / version . revision: `12/1`, its correction `12/1.1`, an alternative `12/2`. **New from this quote** on a saved quote makes another one from it, whatever its status:

| Action | Numbering | For |
|---|---|---|
| **New revision** (`POST /api/quotes/{id}/revisions`) | Same number and version, next revision | Correcting a quote, or reopening a confirmed one, which can no longer be edited |
| **New version** (`…/versions`) | Same number, next version | An alternative for the same client |
| **Duplicate** (`…/duplicates`, `clientId` optional) | The store's next number | The same offer again, for the same client or another |

The copy is a new draft in the original's store, with its content at today's catalogue prices; service items, extras, schemes and lookup codes retired since stay on it. What happened to the original stays there: status history, the customer's acceptances, the PDF, attachments, appointments and the ERP order. A duplicate for another client also leaves out the installation address, position notes and floor plan. A saved quote keeps its client, so a duplicate is the way to quote someone else.

A quote with other versions or revisions lists them under its title (`GET /api/quotes/{id}/series`), and **Compare** puts two side by side (`/quotes/{left}/compare/{right}`): prices with the difference, units, ducted system, work, incentives and site, with what changed marked and an *Only differences* switch. The first quote of a number cannot be deleted while others were made from it.

A quote made from scratch with *New quote* for a client quoted before in the store is still numbered by its outdoor unit: the same unit makes a revision of the latest quote that has it, another unit a new version.

### Follow-ups

A follow-up is something to do about a quote by a certain day: call again, send a drawing. It has the day it is due, a note and an owner, and is listed on the quote until someone marks it done; then it moves below those still to do, with who did it and when, and can be put back.

- **From a recall**: *Recall client* asks for the notes and, if wanted, the day to call again, which adds a follow-up for whoever made the call.
- **By hand**: *Add follow-up* on the quote, for oneself or for a colleague: anyone in Sales or Admin who works in the quote's store.
- **On the dashboard**: *My follow-ups* shows the user their own that are due today or overdue, oldest first, with a button to call the client and one to mark it done.
- **In the quotes list**: *Follow-ups due* keeps the quotes with one due, one's own or everyone's.

Sales and Admin users work with them; the other roles see them on the quote. A due day is a calendar day, and "today" is the user's own (`GET /api/dashboard?today=…`, `GET /api/quotes?followUpBy=…&followUpMine=…`). Confirming a quote leaves its follow-ups as they are, since some are about what comes next, and a copy of a quote starts without any. The endpoints are under `/api/quotes/{id}/follow-ups`. Nothing is sent by e-mail yet.

### Incentive schemes

Tax incentives, fees, invoice discounts and per-line options (an energy-efficiency deduction, equipment take-back, a 50% invoice discount, an extended warranty for the whole quote) are rows in `incentive_schemes`, not code. Each row picks one of two built-in calculations and stores its parameters, so a rate, threshold or rounding change is an edit in the settings:

| `kind` | Calculation | Parameters |
|---|---|---|
| `QuoteAmount` | One amount per quote, as the salesperson picks on the quote: a fixed € amount or a % of the equipment list total (list unit price × quantity, all units). A newly ticked scheme starts from the row's `percent` when set, else its `default_amount`; the quote stores the mode and value it was priced with. | `add_to_price` (charged, else shown only), `charge_before_vat` (charged on the machines side before the VAT blend, e.g. the extended warranty; else after VAT), `include_in_invoice_discount_basis` |
| `InvoiceDiscount` | Basis = final price − manual discount + flagged quote amounts; × `rate_below_threshold` below `threshold`, else × `rate_above_threshold`; raised to the next `rounding_step` (a full step even on an exact multiple, as legacy did). The customer pays `percent` %. | `requires_vat`, `requires_confirmation` (accepted per quote via `POST /api/quotes/{id}/incentives/{schemeId}/confirmation`) |

`pdf_label` is printed in the quote PDF's pricing summary (the block title, for an invoice discount) and `pdf_invoice_discount_note` inside the invoice-discount block. Check constraints require each kind's parameters. `quote_incentives` / `quote_product_incentives` keep the amounts each quote was priced with, and the wizard's live preview (`quote-price-estimate.ts`) mirrors the same calculations from `GET /api/lookups/incentive-schemes`. An Admin edits the rows under [Settings → Company → Catalogue](#catalogue).

### Floor-plan sketches

The quote, repair and installation forms embed a hand-rolled HTML5-canvas drawing tool (`shared/floor-plan-sketch/`, a `ControlValueAccessor`) replacing the legacy Windows-Ink form. Strokes are stored as resolution-independent **vector JSON** in a `jsonb` column (`FloorPlanSketchJson` on each entity), validated server-side by `FloorPlanSketchValidator`, and rendered into the generated PDFs as SVG via QuestPDF's `.Svg()` element — no image files are stored.

## F-Gas register

**F-Gas Records** in the navigation (`/fgas`) lists every F-Gas record of the quotes and repairs of the stores the user works in: date, client, quote or repair, gas, kilograms, tonnes of CO₂ equivalent, operation, technician with their certificate. It filters by period, gas, operation, technician and status, searches by client, gas or number, and exports the filtered list as CSV or Excel. Above the list are the kilograms and the CO₂ equivalent per gas over the same filters: what was put in, with the top-ups apart, and what was recovered apart; pressing a gas narrows the list to it.

A record is added on its quote or repair, where a row of the register leads. It says:

- the **operation**: initial charge, top-up, recovery, leak check, leak repair or decommissioning. A charge needs kilograms, a recovery may find the circuit empty, a check or a repair has none: gas put in or taken out on that visit is a record of its own;
- the **refrigerant**, picked from a [list every company shares](#structural-lookups). The record keeps the tonnes of CO₂ equivalent (kilograms × global warming potential ÷ 1000) worked out that day, so a later correction of the potential does not rewrite it;
- for a leak check, **whether it found a leak**;
- the **technician**, one of the company's installers, optional. The record keeps the number of their F-Gas certificate and of the company's as they are that day, and leaves out one that has expired: the form warns before saving. An Admin enters both, with their last day of validity, under **Settings → Company** (*Installers* and *Company details*).

It is never changed or deleted: one made in error is **voided** there with the reason (`POST /api/fgas-records/{id}/void`, Sales and Admin, once), stays in every list marked with who voided it, when and why, and no longer counts towards the kilograms; the register can show only the voided or only the counted ones. A quote or a repair that has records, voided or not, cannot be deleted, and nor can an installer a record names. The register reads `GET /api/fgas-records/register` and `…/register/totals`, open to every role.

Records older than the `FGasRefrigerants` migration keep the gas as it was typed. Where that names a refrigerant of the list (`r-410a`, `R 32`) they also got it and their CO₂ equivalent, with the potential of the day of the migration; where it does not, they show the text and no CO₂ equivalent. They have no technician. Installed units, leak-check schedules, cylinders and the submission to a national register are [planned](ROADMAP.md#17-f-gas-compliance-register).

## Calendar

`/installations` (**Calendar** in the menu) shows who is where: the installations of confirmed quotes, the visits of repairs and [time reserved without a job](#reserved-time), told apart by colour and icon, with filters for the type, the installers and the crew. It has a **week** view (a crew resource grid: crews as rows, days as columns; the **Morning** and **Afternoon** bands collapse to a single **Full day** row when that crew is booked all day — the day slots are lookup codes, labelled in the UI language) and a **month** view; both support drag-to-reschedule. It live-syncs across every connected user over a **SignalR** hub (`/hubs/calendar`) — server→client fan-out of appointment changes, plus a presence roster so each viewer sees who else has the page open. A dead hub degrades to REST-only. Drags are optimistic and guarded by a per-row `ConcurrencyToken`; a racing edit surfaces as a 409 and refetches. Crews come from `Installer.Crew` (a `GET /api/lookups/installers` field); `DevDataSeeder` seeds eight of them.

Where the calendar mixes several stores, a crew number belongs to a store: the installers with number 1 who work for one store are a row of their own, named after it, and those of another store a second one. Installers who work for every store join the crew each store has under their number, and have a row without a store for the stores that have none. An appointment sits in the row of its own store's crew, or under *No crew* when its installers have moved to another store since. Dropping it on another row puts that crew's active installers on it, and the row of another store's crew is refused; another day or time in the same row keeps whoever is on it.

### On an installer's phone

An Admin can give an installer a private address (*Calendar on their phone*, in the installer's form under **Settings → Company → Reference lists**), which the calendar of their phone subscribes to: on an iPhone *Add Subscription Calendar*, in Google Calendar *From URL* on a computer. It holds their installations, repair visits and reserved time from a month ago to a year ahead, and is for reading: nothing comes back from it. How soon a change shows is up to the phone's calendar, which asks for news when it likes; Google Calendar can take many hours, so a change for today or tomorrow is still worth a call.

- An appointment has a day and a time band, not hours, so each is an all-day event with the time band in its title: *Installation 12/1: Rossi (morning)*. It has the address of the job and who else goes. What was not done is left out, since it is to plan again.
- **Whoever has the address can read it**, without signing in, and the calendar's provider keeps a copy. The client's phone and the planner's notes are therefore not in it.
- The address is shown once, when it is made: the database keeps only a hash of its key. *Make a new address* and *Remove the address* stop the one in use at once, and so does retiring the installer or suspending the company.
- The titles are in the language of the Admin who made it (`?lang=it`, else English).

API: `POST` and `DELETE /api/admin/installers/{id}/calendar-feed` (`AdminOnly`), and the anonymous `GET /api/calendar-feeds/{key}.ics`, an iCalendar file (RFC 5545).

### Longer jobs and return visits

An installation starts in a time band of a day, and its *Until* field says when it ends if it goes on past it: at noon or in the evening of a later day, up to 14 days in all. Every day in between counts, weekends included; work with a break in it is planned as several installations. The calendar shows a longer job on each day it takes, in the time band it takes of that day, as *Day 2 of 3*. It is moved by its first day and keeps its length; the other days, with a dashed edge, only open it.

A quote can have several installations: *Plan another day* on an installation, or choosing a quote that already has one in the installation form, which lists what is planned already and links it. Each has its own day, crew, notes and work order. The API asks for `another: true` to add one, so that nobody plans the same job twice by mistake. Lengths travel as `halfDays`, counted from the start of the first time band; none means that band only. A move (`PATCH`) keeps the length, and saving the installation form sets it.

### How long an installation takes

A company that says how long its work takes gets an estimate for every quote. Its Admin enters a crew's hours under **Settings → Company → Installation times** (`GET/PUT /api/admin/installation-times`): for an outdoor unit, an indoor unit, an indoor unit where the pipes are already in the wall (quotes marked as prepared; empty: no less), an air outlet of a ducted unit, and how many hours make a working day. What an extra adds is set on the extra type, for one of it, under [Catalogue](#catalogue). The estimate is each of these times the quantity on the quote, in half-days, begun ones counted whole, and at most the 14 days one appointment may last. Until the hours of a unit are entered there is no estimate, because the extras alone would promise a short job.

It is where planning starts from, never a rule: the jobs in *To schedule* say about how long each takes, the *Schedule* dialog and the form of a quote's first installation propose that length, and a job dragged onto the calendar takes it from the time band it is dropped on. The planner changes it as before. Changing the hours changes the estimates, not what is already planned. For one more installation of the same quote nothing is proposed, because how much is left is not known. One quote's estimate, in hours too, comes from `GET /api/quotes/{id}/installation-estimate`, for whoever can read the quote.

### How far a job is

An installation or a repair visit is **planned**, **on the way**, **in progress**, **done** or **not done**. Sales and Admin set it from the status itself, wherever it is shown: on *Today* on the dashboard, on a card of the calendar's week view, on the installation and among the repair's appointments. The other roles see it. Any status can follow any other, so a mistake is corrected the same way. Before its day a job can only be marked not done. For a job of several days the status is that of the whole job.

**Not done** asks why. The crew is free again, for [double bookings](#double-bookings) too, and the job goes back to *To schedule*, or can be planned again from its own page. The appointment stays where it was, with the reason: the second attempt is an appointment of its own, so both can be read later. Taking it back asks first when someone of its crew has been booked meanwhile.

What is over, done or not, keeps its time and crew: it is not dragged and its form shows them without a way to change them, while notes, floor plan and work order stay open. Set it back to planned to move it. A job on the way or in progress that is moved to another time is planned again. A repair's own status is separate and is not changed by its visits. Appointments older than this feature say *planned*, whatever happened, because nobody recorded it.

**Today** is the first panel of the dashboard: every job and reserved time of the stores the user works in that takes some of today, what is still to do first and by time of day, and how many are done. It shows up to 12, with a link to the calendar for the others. The installations list has a *Status* column and filter, and [statistics](#statistics-and-reports) leave out installations that were not done.

The API sets it with `PATCH /api/appointments/{id}/status` (Sales and Admin): `status`, a `reason` for `NotDone` (up to 500 characters), the `rowVersion` read, and `acceptConflicts`. Reserved time has no status.

### Reserved time

*Reserve time*, for Sales and Admin, keeps someone free of jobs: a van service, a course, a stocktake. It asks what for (the calendar shows that as the card's title), the day and time band, until when, up to 14 days, and whose time it takes, at least one installer's. It belongs to the store the planner is working in, so with all stores in view one is chosen first. Its card opens it again, also from the keyboard, to change or remove it; the other roles only read it. It is dragged like the rest and keeps its length; dropped on the row of another crew of several, it asks whose time to take, since that is seldom the whole crew's.

It counts for [double bookings](#double-bookings) exactly as an installation does. It is made, changed and removed at `/api/appointments/blocks` (type `Block`), and read and moved with every other appointment; removing it leaves an entry in the [audit log](#audit-log).

### Days off

*Days off*, on the calendar, lists the days on which nobody should be booked: the company is **closed**, for a holiday or anything else worth a name, or an installer is **on leave**. Each entry is a day, half of one, or several days in a row up to a year; a holiday can come back *every year* on its date. Leave has no reason: why someone is away can be about their health. Sales and Admin add, change and remove entries, everyone in the company reads them, and they count in all its stores. The list starts with what is still to come; the calendar's days show why the company is closed and who is on leave (in the month, how many), following its installer and crew filters.

Planning on a day off asks first, like a [double booking](#double-bookings). So does giving leave to someone who already has work on those days. A closed day that is added over planned work changes nothing: what is planned stays, and shows under the closed day. The entries are at `/api/days-off` ([paged](#paging-sorting-and-filters)), and `GET /api/days-off/calendar?from=…&to=…` gives the days of a window of at most 93 days, holidays of every year included; changes are in the [audit log](#audit-log).

### Double bookings

Planning someone who already has work at that time asks first: a dialog names the person and what is in the way, and *Go ahead anyway* books them. The rule lives in the API, so a drag on the calendar, the installation form, a repair visit and reserved time all meet it:

| Planned | Clashes with, on any day it takes |
|---|---|
| Installation, morning or afternoon | An installation or a repair visit in the same half day, or a full-day one |
| Installation, full day | Any installation, and any visit of a repair that is still open |
| Repair visit, morning or afternoon | An installation in the same half day, or a full-day one |
| Repair visit at any time | A full-day installation; it fits around a half day |

[Reserved time](#reserved-time) takes the place of an installation on either side of the table, and so does a [day off](#days-off) on its right: leave for whoever is on it, a closed day for everyone, also a job nobody is on yet. Several visits in the same half day are normal and never clash; one booked for the full day clashes like a full-day installation. The visits of a repair that is over take nobody's time, and nor does [what was not done](#how-far-a-job-is).

Someone who works for several stores counts as booked wherever the work is. For a store the planner is not working in, the dialog names only the store, not the client, the job or what the time is for. An edit that moves nothing asks only about whoever joins the crew, and not about closed days, so a double booking accepted once is not questioned again when its notes change. The API answers 409 with what is in the way in `conflicts` (`kind`: `Installation`, `Repair`, `Block`, `Leave` or `Holiday`, the last without an installer), and takes the same request with `acceptConflicts: true`; the 409 of a racing edit has no `conflicts`. Two planners booking the same person at the same moment cannot both get through unasked.

**Repair visits** are booked on the repair, under *Appointments*, for a day and, if it matters, a time band, and can be changed or removed there (`PUT` / `DELETE /api/repairs/{id}/schedule/{entryId}`, Sales and Admin). A removed visit leaves an entry in the [audit log](#audit-log).

On the calendar a visit sits in its time band; one at any time has a band of its own under the time bands of its installer's crew. Dropped on a morning or an afternoon it takes that time, and on *Full day* it keeps its own, since that is all the cell of a crew out for the day offers; dropped on another crew's row it goes to someone of that crew, and the calendar asks who when there are several, since a visit takes one installer. Its card opens the repair. Everything on the calendar is read together from `GET /api/appointments?from=…&to=…` and moved with `PATCH /api/appointments/{id}/schedule` (Sales and Admin), each under the rules of its type; installations and visits are edited and cancelled on their own job.

### Jobs to schedule

**To schedule**, for Sales and Admin, opens the jobs nobody has planned yet beside the calendar: confirmed quotes without an installation, and open repairs without a visit, not counting what was not done (a repair only waiting to be paid is left out). Urgent ones come first, then those waiting longest; the list can also start from the newest or go by city, to plan together what is close together: each city under its name with how many jobs it has, in the same order, and those without a city last. It is searched by client, city or number, and follows the calendar's *Type* filter. A job is dragged onto a crew's day to book it: an installation takes the time band, or [as long as its quote makes it](#how-long-an-installation-takes), and the whole crew, a repair the time band and one installer as above. Dropped on a day of the month view, or planned with its *Schedule* button (also from the keyboard, or on a phone), it asks when, until when and who. It leaves the list for everyone at once, and returns when its only appointment is cancelled or [not done](#how-far-a-job-is). The list comes from `GET /api/appointments/unscheduled` ([paged](#paging-sorting-and-filters)) and a job is booked with `POST /api/appointments`, under the same rules as on its own page.

## Two people editing the same record

When someone saves a client, a quote or a repair that a colleague saved after it was opened, nothing is overwritten. A dialog says who saved it and when, links to the record as it is now in a new tab, and leaves the choice:

- **Go on editing**: everything typed stays in the form, unsaved.
- **Load it and drop my changes**: the form shows the record as it is now.
- **Save mine over it**: replaces the colleague's edit. If yet another save came in meanwhile, it asks again.

A change to the lines of a quote or repair counts as well. A quote is confirmed as it was seen: if it changed since, the dialog says so and it is not confirmed. What is not an edit does not get in the way: a survey, a recall, a status, a PDF, a photo, an appointment. An import does count for the records it changes.

`GET` returns a `rowVersion`; `PUT /api/clients/{id}`, `/api/quotes/{id}`, `/api/repairs/{id}` and `POST /api/quotes/{id}/confirm` take it back. A stale one gets a 409 with `changed`: `by`, `at` and the `rowVersion` to send to save over it. Without a `rowVersion` a save is not compared with what was opened. The calendar has [its own check](#calendar).

## Lists

### Paging, sorting and filters

A list endpoint returns one page at a time: `page` (from 1), `size` (1–100, default 25), `sort` (`field`, `field:asc` or `field:desc`, from the list's own whitelist — anything else is a 400), `search`, and the list's own filters; the answer is `{ items, total, page, size }`, with `total` counting every matching row. Rows without a value in the sorted column come last either way. The lists on it:

| Endpoint | Sort (default first) | Filters | Search |
| --- | --- | --- | --- |
| `GET /api/clients` | `fullName`, `code`, `city`, `source` | `sourceId`, `city` | name, code, phone, mobile |
| `GET /api/quotes` | `createdAt` (newest first), `number`, `client`, `department`, `status`, `finalPrice`, `store` | `clientId`, `status`, `department`, `storeId`, `followUpBy` (day), `followUpMine`, `attention` (`IdleQuotes`, `OverdueFollowUps`), `today` | number, client name or code |
| `GET /api/repairs` | `insertedAt` (newest first), `type`, `client`, `brand`, `status`, `total`, `store` | `clientId`, `status`, `type`, `urgent`, `storeId`, `attention` (`LateVisits`), `today` | number, client, brand, description |
| `GET /api/installations` | `date` (latest first), `client`, `store` | `from`, `to` (inclusive days, `yyyy-MM-dd`; a longer job counts until its last), `status`, `hasReportPdf`, `storeId`, `quoteId`, `attention` (`LateInstallations`), `today` | quote number, client name or code |
| `GET /api/appointments/unscheduled` | `priority` (urgent, then waiting longest), `since`, `client`, `city` | `type` (`Installation`, `Repair`) | client name or code, city, quote or repair number |
| `GET /api/days-off` | `firstDay`, `lastDay` | `from` (not over before that day; what comes back every year never is), `installerId` | holiday, installer |
| `GET /api/fgas-records/register` | `recordedAt` (newest first), `client`, `gas`, `kilograms`, `co2`, `store` | `from` (inclusive), `to` (exclusive) moments, `gasType`, `type`, `technicianId`, `voided`, `storeId` | client name or code, gas, quote or repair number |
| `GET /api/audit-entries` | `at` (newest first), `entity`, `action`, `user` | `entity`, `entityKey`, `action` (`Created`, `Updated`, `Deleted`, `Exported`, `Merged`) | person (contains), record key (exact) |
| `GET /api/admin/installers` | `name`, `crew`, `department`, `store` | `active`, `storeId` (who works for that store: its own and those of every store) | name, e-mail, mobile |
| `GET /api/admin/operators` | `name`, `code` | `active` | name, code, e-mail |
| `GET /api/admin/client-sources` | `description` | `active` | description |
| `GET /api/admin/products` | `brand` (then model), `model`, `price`, `stock` | `active`, `category`, `priceListId` | each word in brand, model or EAN |
| `GET /api/admin/product-types` | `name` | — | name, description |
| `GET /api/admin/service-items` | `name`, `price`, `code` | `active` | name, code, description |
| `GET /api/admin/extra-types` | `sortOrder`, `label`, `code`, `defaultPrice` | `active` | label, code |
| `GET /api/admin/incentive-schemes` | `sortOrder`, `label`, `code`, `kind` | `active` | label, code |
| `GET /api/admin/price-lists` | `description` | — | description |

The catalogue is not a list screen but is searched the same way: the quote wizard's outdoor and indoor unit fields are type-ahead pickers that ask `GET /api/lookups/products?category=&search=&limit=` for the first 20 matches (each word of the search must match the brand, the model or the EAN; active units only; `limit` 1–200, default 50, ordered by brand and model), and a saved quote loads just its own units with `?ids=…` (retired ones included).

The calendar needs every appointment of the weeks it shows rather than a page: it reads `GET /api/appointments?from=…&to=…` (both required, at most 93 days apart). In the app each list is an `hvac-data-table`: click a header to sort, page 25 / 50 / 100 rows at a time, search as you type, filter above the table (clients: source, and city as a whole name; quotes: status, department and follow-ups due; repairs: status, type and priority; installations: from / to day and work order). Where you are is in the address (`/clients?page=2&sort=code:desc&sourceId=3`), so a view can be bookmarked, shared, reloaded and gone back to with the browser's Back button.

Quote, repair and installation rows carry their store (`storeId`, `storeName`). Someone who works in several stores and has *All stores* selected in the switcher sees a **Store** column after the client, sortable by the store's name, and a store filter; with one store in view both stay hidden, since every row is of that store. `storeId` only narrows what the caller already sees: a store outside their stores matches nothing, it never widens the tenancy filter ([tenancy-and-access.md](tenancy-and-access.md)).

### Columns

On the full table, open *Columns* to show or hide columns and move the visible ones earlier or later; at least one remains visible. *Reset columns* restores the original order and all columns. The URL also keeps a customised layout (`/clients?columns=fullName,code,city`), so the same bookmark restores it. Column changes leave the page, search, filters and server sort alone (even if the sorted column is hidden). The compact phone layout is unchanged.

### Saved views

Open *Saved views* on a shared table, enter a name and choose *Save view*. Select
a name to restore the page, page size, search, filters, sort and column layout together. Remove a
name with its delete button. *Reset view* returns to the list defaults and keeps named views.
Named views, including search text, stay in this browser profile until removed. Avoid saving
sensitive searches on a shared device. The last view is remembered automatically in this tab
for each user, company, store selection and list. A link with query parameters takes precedence.

### Table exports

Choose *Export* → *CSV* or *Excel (.xlsx)* to download every row matching
the current search and filters in the list’s sort order. Both formats use the selected wide
columns, including on phones. The screen stays on its current page. You can cancel while rows
load. Changing the view or leaving the list also cancels the download. If the count changes or
the server returns a repeated row, refresh the list and retry. Each page is read separately, so
edits made during the export can appear in the file. Keep downloaded data on a trusted device.

### Bulk actions

The clients, quotes, repairs and installations lists have a checkbox before
each row and one in the header for the whole page. Ticked rows stay ticked while you page or
sort (up to 500) and are cleared when the search or a filter changes. A bar above the table shows
how many are ticked and offers *Export selected* (CSV or Excel of those rows, in the chosen
columns, written in the browser), *Clear selection*, and the list's own actions. On repairs, Sales
and Admin can *Change status*: every ticked repair moves to the chosen status in one request
(`POST /api/repairs/status` with `{ "ids": […], "status": "InProgress" }`), each that changes gets
an entry in its status history, and those already in that status are counted as unchanged. It is
all or nothing: if any repair is gone or belongs to a store you cannot see, or the status is
unknown or retired, nothing changes.

### Lists on phones

Below 720 px wide, the clients, quotes, repairs, installations, stores and members lists swap their columns for two: a summary (the name in bold, then code, number, date or role in small type) and a trailing cell (status and amount, or the client's number as a tap-to-call link). The table then fits the screen instead of scrolling sideways; wider screens keep the full columns (`core/layout/compact-layout.ts`).

## Global search

The toolbar's search button, `Ctrl+K` (`⌘K` on a Mac) or `/` outside a field opens one box over clients (name, code, phone, mobile, tax code), quotes (by number: `12`, `12/1` or `12/1.2`) and repairs and revisions (by number or words of the description), up to five of each, within the company and the stores the person works in (`GET /api/search?q=&limit=`, any signed-in role). The arrow keys move through the results, Enter opens one: each on its own page; *Show all in the list* opens that list searched with the same words. Text needs two characters; a single digit still finds a quote or repair by number. Matching is a case-insensitive substring, served by `pg_trgm` trigram indexes on `lower(column)` (migration `GlobalSearchIndexes`, which enables the extension, in the `extensions` schema where there is one, as on Supabase).

## Settings

One **Settings** entry in the side menu drills down from the deployment to the company to each store; see [tenancy-and-access.md](tenancy-and-access.md#settings-hierarchy).

### Branding

Is white-label and editable at runtime — there are no compile-time brand constants. There are two looks. The **deployment's** — a single-row `PortalBranding` record: three Material 3 colour seeds, portal title, and logo / favicon / login-background images — is served by `GET /api/branding` (anonymous, so it applies on first paint and on the login page) and edited by a platform administrator under **Settings → Deployment → Portal look** (`/settings/deployment/look`). A **company's own** look (`tenant_brandings`: seeds, title, logo, dark logo, favicon) is edited by its Admin under **Settings → Company → Branding** (`/settings/company/look`, `GET/PUT/DELETE /api/admin/branding`, images through `POST/DELETE /api/admin/branding/assets/{logo|logo-dark|favicon}`; PNG, JPEG, WebP or ICO up to 5 MB, recognised by their bytes). The login page cannot know the company before sign-in, so it always shows the deployment's look; once someone signs in, the app asks `GET /api/branding/current` and switches to their company's look if it has one, and back on sign-out. *Use the standard look* drops a company's look. The Angular app maps the seeds onto the full `--mat-sys-*` Material 3 token set; the company's title and logo (else the deployment's) are rendered into its PDF headers.

### Reference lists

Under **Settings → Company → Crews board**, drag an active installer to another crew or use their move menu to assign, unassign or start a crew. The Admin-only `PUT /api/admin/installers/{id}/crew` changes only the crew number. Once installers work for single stores, the board shows each store's crews apart, and those of every store on their own: a card moves between crews, not between stores.

A company's Admin keeps its **installers** (name, crew, department, the store they work for, mobile, e-mail, [F-Gas certificate](#f-gas-register) with its last day of validity), **operators** (code, name, extension, e-mail) and **client sources** under **Settings → Company → Reference lists** (`/api/admin/installers`, `/api/admin/operators`, `/api/admin/client-sources`: paged `GET`, `POST`, `PUT /{id}`, `DELETE /{id}`, all `AdminOnly`). Names, operator codes and source descriptions are unique within the company, ignoring case. An entry a record names — an installer on a repair visit, an installation, an F-Gas record or a member; an operator on a quote; a source on a client — cannot be deleted (409, with the count): switch **Active** off instead. A retired entry stays on those records and in `GET /api/lookups/*` (with `active` false), but the pickers (quote, repair, installation and client forms, the member dialog, the calendar's installer filter) offer only active entries plus the one a record already names, and the calendar shows no row for a crew of retired installers. The API holds the same line whoever calls it: creating or editing a client, quote, installation, repair visit or member with a retired entry it did not already name is refused (400); one it already names may stay. Deleting an operator or an installer checks the records of every store. Every change is in the audit log.

An installer works for **every store** (the default) or for **one**, chosen in their form once the company has several stores. Installations, repair visits and F-Gas records of the other stores no longer offer them, and the API refuses them there (400); a record that already names them keeps them, also after they move. A store's page in Settings lists who can be put on its jobs.

### Catalogue

Under **Settings → Company → Catalogue** the Admin keeps the company's **product types**, **service items** (name, price, product type), **extra types** (code, label, default price, [installation time](#how-long-an-installation-takes), order, priced per quantity, excluded from VAT) and **price lists** (VAT, markup, initial discount, transport / waste-disposal / deposit fees, whether it covers products with an external code, and the discount ladder: up to 10 steps of 0–100%, applied in order) (`/api/admin/product-types`, `/service-items`, `/extra-types`, `/price-lists`: paged `GET`, `POST`, `PUT /{id}`, `DELETE /{id}`, all `AdminOnly`). Names, labels and descriptions are unique within the company, ignoring case. An extra type's code (capitals, digits and `_`) is fixed once added. Service items and extra types are retired like the reference lists: one a quote or repair names cannot be deleted (409), and `GET /api/lookups/service-items` and `/extra-types` return retired entries with `active` false — the quote and repair forms offer them only where a record already has them, and saving a quote or repair with one it did not already have is refused (400). A service item with a `code` is read by the quote pricing (`BASE_SYSTEM_n`, `DUCTED_*`): its name and price can change, but it can be neither retired nor deleted (400). Product types and price lists have no active flag: one a service item or product names cannot be deleted (409). Every change is in the audit log.

**Products** are kept there too (`/api/admin/products`, same verbs), with every field of the catalogue entry; brand and model are unique within a price list, ignoring case (409), the key the [CSV import](import.md) knows a product by. A unit has up to four prices: the quote takes the hydronic one for a hydronic unit, else the one for a site with or without pre-installed wiring, and falls back to **Price** where that one is empty. A change applies to quotes saved from then on; a saved quote keeps its amounts until it is saved again. A product a quote names is retired, not deleted (409): the wizard no longer offers it, the quotes that have it keep it when they are saved or copied, and a quote cannot be newly given one (400). The **photo** (JPEG, PNG or WebP, recognised by its content, 5 MB at most) is added once the product exists and is saved at once: `PUT /{id}/photo` (form field `file`) and `DELETE /{id}/photo`. The file is private: the response says `hasPhoto`, and `GET /{id}/photo/url` issues a link that works for a few minutes. The **price history** at the end of the form shows what the product cost over time, newest first (`GET /{id}/prices`): each time one of its prices changes, on this screen or through an import, the new set is kept with the moment and who made the change. It is a record, not a price a quote reads: quotes take the prices on the product. It starts with the prices products had when the `ProductPriceHistory` migration ran.

**Incentive schemes** are kept there too (`/api/admin/incentive-schemes`, same verbs). The form asks only for the parameters of the [calculation](#incentive-schemes) picked and shows a worked example under them, computed by the same functions as the quote wizard's preview, from an equipment total or quote price that can be changed; figures take at most two decimals. The API ignores the other calculation's parameters and refuses a scheme the pricing could not use (400). Code and calculation are fixed once added, and so is the share the customer pays once a quote carries an invoice discount (409), because saved quotes, their PDFs and ERP orders read it from the scheme: add a new scheme and retire the old one. Any other change applies to quotes priced from then on; a saved quote keeps its amounts until it is saved again. A scheme a quote carries is retired, not deleted (409); `GET /api/lookups/incentive-schemes` returns it with `active` false, and the quote form offers it only on the quotes that already have it, which keep it when they are saved.

### Structural lookups

The eight lists every company shares (repair statuses, quote statuses, VAT options, day slots, quote departments, duct system types, refrigerants, F-Gas record types) are edited by a platform administrator under **Settings → Deployment → Lookups** (`/settings/deployment/lookups?kind=…`; `GET /api/platform/lookups` lists the kinds, `GET /api/platform/lookups/{kind}` every row, `PUT /api/platform/lookups/{kind}/{code}` edits one). A row's code never changes: records and the application name rows by code, and screens show each code through its translation, so the **label** is what PDFs and the ERP export print, the **order** sorts pickers, the repairs and quotes lists' status sort and the dashboard's slots, and the **colour** (`#RRGGBB`) and description are kept with the row (served by `GET /api/lookups/*`; the screens colour status chips by code). A row can be retired (**Offered** off) except the codes the application relies on (`StructuralLookupService.RequiredCodes`, e.g. repair status `New`, VAT `Standard22`, slot `Morning`), 400 otherwise. A retired row stays in `GET /api/lookups/*` with `active` false and on the records that use it: the quote, repair and installation forms offer it only to those records, the repairs list's bulk status menu not at all, and the API refuses it as a newly chosen VAT option, quote department, repair status or day slot (400). Screens read the lookups each time they open, so an edit shows from the next one. The lookups are not in a company's audit log.

The **refrigerants** are the one list that grows (`POST /api/platform/lookups/refrigerants`: designation, label, global warming potential, safety class; 409 when the designation is there already). Their potential can be edited; the records made before keep their CO₂ equivalent. The list starts with the gases an installer meets most, with the 100-year potentials of Regulation (EU) 2024/573: its annexes for a single gas, the average of the components by mass for a blend.

### Background jobs

What the server does on its own, for every company, is a **background job**; today there is one, `erp-export`, which [sends confirmed orders to the main ERP](erp-integration.md#sending-orders) and reads back their status. A platform administrator sees them under **Settings → Deployment → Background jobs** (`GET /api/platform/jobs`): when each last ran, when it runs next, and how it went — *Worked*, *Nothing to do* (no company uses it, or its [module](#module-switches) is off) or *Failed*, with the error and how many times in a row. Company Admins do not see it, because an error can name another company; an order the ERP refuses is not a failed job and shows on the company's own exports screen. A job runs on one API instance at a time. After a failure it is tried again by itself, after 1, 2, 4… minutes and at most an hour, or at its usual time when that is sooner. Runs missed while the API was down are made up for with one.

### Module switches

A deployment whose companies do not use a part of the product switches it off with `Modules:Disabled` (e.g. `Erp,FGas`); the core — clients, quotes, repairs, installations — is always on. The switchable modules today are **`Erp`** (the ERP connection and exports screens, the ERP panel on a confirmed quote, the export job and the orders counted under [Needs attention](#needs-attention); confirming a quote queues no order while it is off) and **`FGas`** (the F-Gas records on quotes, repairs and the client page, and the [F-Gas register](#f-gas-register)). A switched-off module's endpoints answer 404 with `"module": "<name>"` in the problem body, after sign-in and the role check (`RequiresModuleAttribute`, `ModuleSwitchFilter`); `GET /api/me` lists the modules that are on (`modules`), and the SPA hides the navigation entries, settings screens and form sections of the others and sends old links to the dashboard. Orders already queued wait while `Erp` is off and are sent when it comes back. The switch is per deployment; per company comes with plans (roadmap §6). The warehouse and field app will be switchable when they are built.

## Records and privacy

### Documents

The PDF template editor offers Carlito (default), Liberation Sans, Liberation Serif, Lato and
Liberation Mono. The API ships the fonts and their licences, so no OS fonts are needed. Stored
templates using Calibri, Arial, Times New Roman or Courier New resolve to their respective
layout-compatible alternatives; Verdana resolves to Liberation Sans (an approximation, not
metric-compatible). The editor displays the actual family; existing JSON needs no migration.
Previously generated PDFs are not rewritten; new or regenerated documents may paginate differently.


Generated PDFs (quotes, repair and installation work orders) and the photos or PDFs attached to a quote (20 MB max) are private files. The database keeps each one's path in the documents bucket, not a URL; when someone opens a document, the API checks they can read the record it belongs to and issues a signed link that works for ten minutes (`GET /api/quotes/{id}/pdf-url`, `…/attachments/{attachmentId}/url`, and the same for repairs and installations). A link copied elsewhere stops working; nothing is reachable by guessing an address. What an uploaded file is comes from its first bytes, not from the content type the browser sends — anything but a photo or a PDF is refused. Deleting an attachment, or the quote, repair or installation a file belongs to, deletes the file. The branding images are the exception: the deployment's are shown on the login page before anyone signs in, and a company's are as public as its logo on a quote, so they live in the public bucket (a company's under `branding/tenants/{id}/`).

### Audit log

Every change a person makes to a company's access (stores, members, their stores), settings (company details, look, PDF templates, installation times, ERP connection), catalogue (products, the indoor units an outdoor one takes, price lists and discount tiers, services, extras, incentive schemes, product types, installers, operators, client sources) and clients is recorded in `audit_entries`, and so is every deleted quote, repair, repair visit, installation, block of reserved time or F-Gas record (their own status history covers the rest). An entry keeps when, who (e-mail, else the user id), the kind of record and its key, *Created* / *Updated* / *Deleted*, and the changed properties with their old and new values (a deleted record keeps its last values; text is cut at 500 characters). A [merge of two clients](#possible-duplicates) is a *Merged* entry on the one that stays, naming the other and how much moved. The ERP API key and document columns are recorded only as changed, never their value. Entries are written in the same transaction as the change, so a change never commits without its entry; seeding, migrations and background workers record nothing. A company's Admin reads its log under **Settings → Company → Audit log** (`GET /api/audit-entries`, `AdminOnly`), newest first, filtered by kind of record, action and key and searched by person or key. Nobody can change or delete an entry through the API or Supabase's Data API (RLS lets the company's Admin read, nothing else).

### Client data export

For a data-access request, a company's Admin exports everything held about a client from *Edit client* on the client's page (*Export data*, `GET /api/clients/{id}/export`, `AdminOnly`): the registry entry, the codes of clients merged into it and every quote (with its lines, status history and attachment names), order sent to the ERP (with the payload as sent), repair, installation and F-Gas record naming them, as one JSON file. Documents are listed by name; no link is included. Store-owned records are filtered to the caller's stores, so the export is refused (400, with the reason) while some of the company's stores are outside the Admin's own; the SPA asks for it without the selected store. Each export is logged as an *Exported* entry. Anonymising a client on an erasure request is not built yet (roadmap §11 and §22).

## Accessibility

The screens meet WCAG 2.1 AA as axe-core checks it (`frontend/scripts/a11y-audit.mjs`: the dashboard, the four lists, the client page, the quote, repair and installation forms, the calendar's week and month views, the search and client dialogs, the settings screens, the security page and the sign-in pages, in light and dark and on a phone; no violations). The shell has a *Skip to content* link as the first Tab stop, one banner (the toolbar), one labelled navigation and one `main`; the menu is a labelled dialog on phones. Every icon-only control is named (a tooltip is not a name), every spinner says *Loading*, the floor-plan colours are named and announce which is selected, and form pages step headings one level at a time. Contrast comes from the Material 3 roles; the calendar's days of other months are muted by colour, not by fading the cell. `npm run check:a11y` holds the template part in CI; run the audit after a layout change.
