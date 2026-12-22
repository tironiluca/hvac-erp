# Troubleshooting

From what you see to its cause and the fix. Names in `<angle brackets>` are yours to fill in; the settings themselves are described in [configuration.md](configuration.md#settings).

Start with `https://<your-api-host>/health`. It names what is wrong: `database` or `storage`, each healthy or not. `/health/live` answers as long as the API runs at all.

- [The API does not start, or `/health` answers 503](#the-api-does-not-start-or-health-answers-503)
- [The first request of the day is slow](#the-first-request-of-the-day-is-slow)
- [Signing in](#signing-in)
- [Every screen fails after signing in](#every-screen-fails-after-signing-in)
- [Rows are missing, or a change is refused](#rows-are-missing-or-a-change-is-refused)
- [Invitations and password resets](#invitations-and-password-resets)
- [A page answers 404 on reload](#a-page-answers-404-on-reload)

## The API does not start, or `/health` answers 503

| Cause | Fix |
|---|---|
| **The Supabase project is paused.** A free project pauses after about a week with little use, and the database and the files go with it | Resume it in the Supabase dashboard, wait until it is up and restart the API |
| `database` is unhealthy: the connection string | Use the .NET form (`Host=…;Username=postgres.<project-ref>;…`) and the **session** pooler or a direct connection. The transaction pooler does not work with the migrations |
| `storage` is unhealthy | `Supabase__ServiceRoleKey` must be a secret key of the same project, and the project needs a bucket with exactly the name in `Supabase__StorageBucket` (`documents` unless set) |
| Errors about a missing table or column | A migration is pending: [apply it](deployment.md#migrations) |

## The first request of the day is slow

A free host stops the API when nobody uses it and starts it again at the next request, which then waits for the start. Use a plan that keeps the service running. A monitor that calls `/health/live` every few minutes also keeps it awake where the host's terms allow it.

## Signing in

| You see | Cause and fix |
|---|---|
| "No access yet" | The account exists and is a member of no company: an Admin adds it under **Settings → Company → Members**. At the very first sign-in, `Bootstrap__AdminEmail` is not the e-mail you used: correct it, let the API restart and sign in again |
| The API answers **401** to someone who is signed in | `Supabase__Url` (API) and `HVAC_SUPABASE_URL` (SPA) name different projects, or an older project still signs with its legacy JWT secret: move it to signing keys under *Settings → JWT Keys* |
| The API answers **403** with `"mfa"` | The session needs a code from the authenticator app ([two-step sign-in](tenancy-and-access.md#two-step-sign-in-totp)). The app asks for it by itself; a script must sign in with both steps |

## Every screen fails after signing in

The browser's console says that a request was blocked by **CORS policy**: the API does not list the address the app is served from. Set `Cors__AllowedOrigins__0` to exactly that origin: `https`, the host, no slash at the end. More addresses go in `Cors__AllowedOrigins__1` and so on. `HVAC_API_URL` is compiled into the app, so after changing it build the SPA again.

## Rows are missing, or a change is refused

The database holds several companies and stores, and every way in shows only what the caller may see.

| You see | Cause and fix |
|---|---|
| A row is in Supabase's SQL editor and not in the app | The editor sees everything. The app shows one company and the stores the user works in: check the store in the toolbar's switcher, the user's stores under *Members*, and the row's `tenant_id` and `store_id` |
| "Select the store you are working in first." | You work in several stores and *All stores* is selected: choose one before creating a quote or a repair |
| **403** in the app | The user's role does not allow it: see [who can do what](concepts.md#companies-stores-and-people) |
| Your own query through Supabase's Data API returns nothing, or Postgres answers **42501** (*permission denied*, *violates row-level security policy*) | Row-level security applies the same rules there: without a membership a signed-in user gets nothing, and some tables are for the API only. This is intended. Use the API |

## Invitations and password resets

| You see | Cause and fix |
|---|---|
| The e-mail never arrives | Supabase's own mail service writes only to members of your Supabase organization: set up **custom SMTP** in the project's Auth settings |
| The link opens the start page instead of the password form | `https://<your-spa-host>/auth/set-password` is missing from *Auth → URL Configuration → Redirect URLs* |
| The link has expired | *Forgot password?* on the login page sends another |

## A page answers 404 on reload

The app's addresses exist only in the browser. The static host must answer every unknown path with `index.html` (a rewrite, not a redirect).

---

Not here? Search the [discussions](https://github.com/tironiluca/hvac-erp/discussions) or ask there, with the text of the error and its `correlationId`, which is also in the API's log. Leave out names, addresses, hosts and keys.
