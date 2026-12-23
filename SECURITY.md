# Security policy

## Reporting a vulnerability

Please **do not open a public issue** for a security problem.

Report it privately through [GitHub private vulnerability reporting](https://github.com/tironiluca/hvac-erp/security/advisories/new):
on this repository's **Security** tab, choose **Report a vulnerability**. Only the maintainers see the report and the discussion that follows. If that button is
not offered, open an issue titled "Security contact" with **no details**, and a maintainer will give you
a private channel.

Please include:

- what an attacker can do, and what they need first (a sign-in, a role, a member of another company…);
- the steps or the request that shows it, against your own local setup or deployment;
- the commit you tested (`main` moves fast).

What happens next: the report is acknowledged, confirmed or declined with the reasoning, and fixed on
`main`, which deploys itself. You are credited in the fix's [changelog](CHANGELOG.md) entry unless you
prefer not to be. Please coordinate disclosure with the maintainer and allow a reasonable time to develop and deploy a fix before disclosure.

Test only against a setup you run yourself, never against someone else's deployment.

## Supported versions

There are no release branches. `main` is the only supported version: fixes land there and every
deployment that follows `main` receives them on its next deploy.

## Scope

In scope: this repository's code and configuration — the API, the SPA, the database migrations and their
row-level security, the CI workflows. Especially welcome:

- one company reading or changing another company's data (tenant isolation);
- a role doing what it may not (a `Sales` user acting as `Admin`, anyone acting as platform administrator);
- reaching a stored document without a signed link issued for its record;
- the API reaching internal addresses through an ERP connection;
- secrets (ERP API keys, tokens) leaking into responses, logs or telemetry.

Out of scope: a deployment run by someone else (report it to its operator), the hosting platforms
themselves (Supabase, Render, GitHub Pages), denial of service by volume, and findings that need a
compromised administrator account or server.

## How the product protects data

So that a report can say which layer failed:

- **Tenant isolation** has three independent layers: query filters and a write guard in the database
  context, composite foreign keys, and row-level security on every table. See *Tenancy* in
  [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#tenancy).
- **Access is granted, never assumed**: only a membership opens a company, and roles are per company.
- **Two-step sign-in**: once someone sets up an authenticator app (compulsory for Admins with
  `Auth:RequireMfaForAdmins`), the API serves their session only after the code was entered; the
  password alone gets a 403.
- **Documents** live in a private bucket. Only their path is stored, and short-lived signed links are
  issued by endpoints that first load the owning record.
- **Secrets stored in the database** (each company's ERP API key) are encrypted with AES-256-GCM under
  the server's `Secrets:EncryptionKey`, and never sent back.
- **ERP addresses** must be `https` and public, checked on save and again on every connection after DNS.
- **At the edge**: rate limits per user and per client address, HSTS, and forwarded headers trusted only
  for the configured number of proxies.
- **In CI**: NuGet and npm advisory checks and a secret scan of the whole history on every pull request.

Operators: the hardening steps for a deployment (sign-ups off, Data API scope, private bucket, leaked
password protection, encryption key, proxy hops) are the *Operations checklist* in
[docs/ROADMAP.md](docs/ROADMAP.md).
