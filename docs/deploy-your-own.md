# Deploy your own

From nothing to a first quote: a Supabase project, the API on Render, the SPA on a static host. Set
aside about an hour. The reference behind each step is in [deployment.md](deployment.md) and
[configuration.md](configuration.md).

You need a GitHub, a [Supabase](https://supabase.com/) and a [Render](https://render.com/) account, a
static host, and an SMTP account to send invitations from.

**Before you start**

- **Fork this repository** and deploy the fork. Your deployment then updates when you merge into your
  `main`, not whenever this repository changes.
- **Choose the SPA's address** (`https://<your-spa-host>`): Supabase and the API both need it.
- Another Docker host works as well as Render: run `ghcr.io/tironiluca/hvac-erp-api:<version>` with the
  settings of step 2, and its `migrate` command before each new version.

## 1. Supabase: database, sign-in, files

Create a project in the region nearest your users and keep its database password. Then, in its
dashboard:

1. **Storage** → create two buckets: `documents`, **private** (PDFs and attachments), and
   `public-assets`, **public** (logo, favicon, login background).
2. **Authentication → URL Configuration** → *Site URL* `https://<your-spa-host>`; under *Redirect URLs*
   add `https://<your-spa-host>/auth/set-password`, where invitations and password resets land.
3. **Authentication → Sign In / Providers** → turn off *Allow new users to sign up*. People get in by
   invitation only.
4. **Authentication → Users** → add a user with your own e-mail and a password, already confirmed. This
   becomes the first administrator in step 4.
5. **Authentication → SMTP** → set up custom SMTP. Supabase's built-in e-mail service writes only to
   members of your Supabase organization, so without this your colleagues never get their invitation.

Keep these for the next steps:

| Value | Where in Supabase | Used by |
|---|---|---|
| Project URL, `https://<project-ref>.supabase.co` | *Settings → API Keys*, or **Connect** | API and SPA |
| Secret key, `sb_secret_…` | *Settings → API Keys* | API only: it bypasses every access rule |
| Publishable key, `sb_publishable_…` | *Settings → API Keys* | SPA; public by design |
| Session pooler host and user | **Connect** → *Session pooler* | API |

Write the connection string in .NET's form; the `postgresql://…` form does not work:

```
Host=aws-1-<region>.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.<project-ref>;Password=<database password>;SSL Mode=Require
```

Port 5432 is the session pooler. Port 6543, the transaction pooler, does not work with the migrations.

## 2. Render: the API

In Render, **New → Blueprint** and pick your fork. [`render.yaml`](../render.yaml) describes the service
and Render asks for:

| Setting | Value |
|---|---|
| `ConnectionStrings__Postgres` | the connection string of step 1 |
| `Supabase__Url` | the project URL |
| `Supabase__ServiceRoleKey` | the secret key |
| `Cors__AllowedOrigins__0` | `https://<your-spa-host>`, with no slash at the end |
| `Bootstrap__AdminEmail` | the e-mail of the user you added in step 1 |

The first deploy creates the tables, a first company with one store, and what its quotes need: the
installation prices the calculation reads, the usual extras, the incentive schemes and the PDF
templates. No sample clients or products.

Check it: `https://<your-api-host>/health` answers `"status":"Healthy"` for both `database` and
`storage`.

> **Free instances** have no pre-deploy command, which is what applies the migrations, and they sleep
> when idle. To try one, set `plan: free` and remove `preDeployCommand` in your fork's `render.yaml`,
> then run `migrate` from your computer before the first deploy and before every update that adds a
> migration ([Migrations](deployment.md#migrations)).

## 3. A static host: the SPA

| Build setting | Value |
|---|---|
| Root directory | `frontend` |
| Build command | `npm ci && npm run build` |
| Output directory | `dist/hvac-erp/browser` |
| Rewrite | every unknown path to `/index.html` ([`vercel.json`](../frontend/vercel.json) does it on Vercel) |
| Node.js | 22.22 or later, or 24.15 or later |

| Environment variable | Value |
|---|---|
| `HVAC_API_URL` | `https://<your-api-host>/api` |
| `HVAC_SUPABASE_URL` | the project URL |
| `HVAC_SUPABASE_PUBLISHABLE_KEY` | the publishable key |
| `HVAC_REQUIRE_ENV` | `1`: a missing setting fails the build instead of reaching your users |
| `HVAC_DEFAULT_LANGUAGE` | optional: `en` (default) or `it` |

They are compiled in, so changing one needs a new build. If the host gives the SPA another address than
the one you chose, correct it in `Cors__AllowedOrigins__0` and in Supabase's URL configuration.

## 4. The first day

Open the SPA and sign in as the user of step 1. The first sign-in with `Bootstrap__AdminEmail` becomes
platform administrator and Admin of the first company; after that the setting does nothing. Then, under
**Settings → Company**:

1. **Company details**: your company's name, legal name and VAT number. **Branding**: logo and colours.
2. **Catalogue**: add a price list (VAT, markup, discounts), then the products on it, by hand or from a
   [CSV file](import.md). **Check the prices of the service items and extra types**: the ones you start
   with are examples, and quotes use them.
3. **Installers**, **Operators** and **Client sources**: the names your forms offer.
4. **PDF templates**: the text of your quotes and work orders, and their language.
5. **Members**: invite your colleagues, with a role and their stores.

Add a client, write a quote and generate its PDF: if the PDF opens, database, sign-in and file storage
all work.

## Checklist before real data

- [ ] Sign-ups are off, and the `documents` bucket is private.
- [ ] The secret key is in the API's settings only: not in the SPA, the repository or a chat.
- [ ] `/health` is watched by an uptime monitor.
- [ ] An invitation reached somebody outside your Supabase organization.
- [ ] Two-step sign-in for administrators: `Auth__RequireMfaForAdmins=true` on the API
      ([how it works](tenancy-and-access.md#two-step-sign-in-totp)).
- [ ] Backups: Supabase's daily backups come with a paid plan and do not include the files in Storage.
- [ ] If you send orders to an ERP, the
      [connection](erp-integration.md) saves its key with `Secrets__EncryptionKey`, which Render
      generated. Keep a copy outside Render: without it, the saved keys cannot be read.

## When something does not work

| You see | Look at |
|---|---|
| The API stops at start, or `database` is unhealthy | The connection string: .NET form, session pooler, `Username=postgres.<project-ref>`. A free Supabase project is paused after a week with little use: resume it in the dashboard |
| `storage` is unhealthy | The secret key, and a bucket called exactly `documents` |
| You sign in, then every screen fails; the browser's console names CORS | `Cors__AllowedOrigins__0` is not exactly the SPA's origin (`https`, no slash at the end) |
| You sign in, then the API answers 401 | `Supabase__Url` and `HVAC_SUPABASE_URL` name different projects, or an older project still signs with its legacy JWT secret: move it to signing keys under *Settings → JWT Keys* |
| "No access yet" at the first sign-in | `Bootstrap__AdminEmail` is not the e-mail you signed in with. Correct it, let the API restart and try again |
| An invitation never arrives, or its link opens the start page | Custom SMTP; `https://<your-spa-host>/auth/set-password` in *Redirect URLs* |
| A reload inside the app answers 404 | The rewrite to `index.html` is missing on the static host |

## Updating

Merge this repository's `main` into your fork's. Render applies the migrations and deploys the API, and
the static host builds the SPA. The [changelog](../CHANGELOG.md) names what an update needs from you,
on its **Deployment** lines.
