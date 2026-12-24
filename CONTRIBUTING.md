# Contributing to HVAC ERP

Thanks for helping. This page covers the workflow: how to get set up, what a change must carry and how it
gets merged. The rules every change follows (tenancy, migrations, stored files, pricing) are in
[CLAUDE.md](CLAUDE.md) and [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md); this page links to them rather
than repeating them.

## Before you start

- Read [docs/ROADMAP.md](docs/ROADMAP.md), or its [dashboard](docs/dashboard/index.html): what is done,
  what is next and which questions are still open. Every open step has an issue, labelled
  [`roadmap`](https://github.com/tironiluca/hvac-erp/labels/roadmap) and with an `area: …` label for its
  part of the product (`area: quotes`, `area: calendar`, …); filter by area to find work you know.
  Issues labelled [`needs decision`](https://github.com/tironiluca/hvac-erp/labels/needs%20decision) wait
  on an open product question, which has its own issue. Pick one, or open an issue for anything that is
  not on it; an idea you are unsure about can start in
  [Discussions](https://github.com/tironiluca/hvac-erp/discussions). New here? Issues labelled
  [`good first issue`](https://github.com/tironiluca/hvac-erp/labels/good%20first%20issue) are small and
  self-contained; say in the issue that you are taking one.
- Everyone taking part follows the [code of conduct](CODE_OF_CONDUCT.md).
- A change that needs a business decision listed in the roadmap's *Open product questions* waits for that
  decision. Say so in the issue rather than choosing an answer in code.
- **HVAC ERP carries no customer identity.** Never commit a company's name, address, host, project id,
  key or data, not even in a test, a screenshot or a commit message. Deployment specifics are environment
  variables and database rows.
- Security problems are not reported in issues: see [SECURITY.md](SECURITY.md).

## Set up

You need the .NET 10 SDK and Node 22.22+ or 24.15+. A local Postgres (15 or later) and Redis are optional; they run the
integration tests that CI always runs. [docs/development.md](docs/development.md) has the
full steps: user secrets, seeding and the dev Supabase project.

```bash
cd backend && dotnet build HvacErp.sln && dotnet test HvacErp.sln
cd frontend && npm install && npx ng test --watch=false
```

## Making a change

- **Branch** from `main`, named `type/short-description` for what it does, such as `fix/42-pdf-fonts`. The
  type is `feature`, `fix`, `docs`, `ci`, `chore`, `refactor`, `test`, `perf` or `security`, or `preview` for one
  that Vercel should build. The *Branch name* check refuses anything else. Choose the name before you open
  the pull request, because renaming its branch closes it.
- **One concern** per pull request; a change touching both the API and the SPA
  is fine when it is one feature.
- **Follow the rules of thumb** in [CLAUDE.md](CLAUDE.md#rules-of-thumb):
  - a new table: decide its owner, then add its RLS policies and coverage entries;
  - a new mutating endpoint: a role policy, XML docs and an API test;
  - a stored file: a signed link, never a URL;
  - a pricing change: the frontend preview kept in step with the server.
- **Migrations** are generated with `dotnet ef migrations add` (one per change, with a working `Down`)
  and must keep the previous release working. Deploys apply them before the new code runs, so drops,
  renames and retypes take two releases. See *Migrations* in [ARCHITECTURE.md](docs/ARCHITECTURE.md).
- **Style**: `.editorconfig` for every file; Prettier (`frontend/.prettierrc`) for the SPA. English for
  every identifier, seed and default; other languages are translations (`frontend/public/i18n/`, PDF
  captions), and every key exists in every language file (CI checks it).
- **Docs in the same change**: the matching page under `docs/` ([index](docs/README.md)) when behaviour or configuration changes, `docs/ROADMAP.md` when
  status changes (tick the box, add a short note), then regenerate the dashboard with
  `node docs/dashboard/build.mjs`. Add a line to [CHANGELOG.md](CHANGELOG.md) under *Unreleased*.
- **Screens**: when a change alters a screen shown in the screenshots, take the screenshots again with
  `node frontend/scripts/screenshots.mjs` (invented data, the API stubbed; see
  [docs/development.md](docs/development.md#testing)).
- **Commits**: a short summary in the imperative or as a noun phrase ("Quote numbering per store without
  races"), then a body that says why and what. Name anything a deployment must do (a migration, a new
  setting) in the body.

## Pull requests

Open them against `main`. The description follows
[.github/pull_request_template.md](.github/pull_request_template.md): keep every heading, write "n/a"
where a section does not apply, and tick only the checks you actually ran. The *Deployment* section lists
every migration and every new setting.

A pull request is merged only when every check is green:

| Workflow | Checks |
|---|---|
| CI | backend build and tests (with Postgres and Redis), migration drift, API Docker image, frontend build and tests, roadmap dashboard up to date, Markdown links |
| Security | NuGet and npm advisories, secret scan |

CI also flags destructive operations in new migrations (*Migration safety*) for the reviewer, and
upgrades a filled database from the previous release (*Release upgrade*). If `main`
moves while the pull request is open, merge it into the branch and let the checks run again.

## Releases

`main` deploys continuously; releases are dated snapshots of it for people who follow the project or
deploy their own copy. To cut one, open a pull request that moves the lines under *Unreleased* in
[CHANGELOG.md](CHANGELOG.md) under a new `## YYYY-MM-DD` heading (today's date) and leaves *Unreleased*
empty above it. When it merges and CI passes on `main`, the *Release* workflow tags the commit
`vYYYY.MM.DD` and publishes the section as the GitHub release; nothing else is needed. A date already
released is skipped, so a second release on the same day goes under the next day's heading.

## Licence

By contributing you agree that your contribution is licensed under the project's [MIT licence](LICENSE).
