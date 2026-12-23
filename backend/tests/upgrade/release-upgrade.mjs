// The upgrade of a deployment, on a Postgres of its own: the previous release makes a database and fills it
// with two invented companies, this checkout's `migrate` command upgrades it, and then both releases work on
// the result, as they do for the minutes of a deploy. It fails when a row changed that no migration meant to
// change, when the previous release no longer answers or saves as before, or when one company sees another's
// data. See docs/development.md, "Release-upgrade test".
//
// Usage: node backend/tests/upgrade/release-upgrade.mjs [--from <ref>] [--if-migrations] [--keep]
//   --from            the previous release: a tag, branch or commit (default: the newest dated release)
//   --if-migrations   do nothing when this checkout adds no migration to it
//   --keep            leave the database for a look
// The server: PGHOST, PGPORT, PGUSER, PGPASSWORD (default: postgres / postgres on localhost).
// Needs git, .NET, openssl, psql and pg_dump.

import { execFile, spawn } from 'node:child_process';
import { randomBytes } from 'node:crypto';
import { mkdtempSync, readFileSync, readdirSync, rmSync } from 'node:fs';
import https from 'node:https';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual, promisify } from 'node:util';

/**
 * What a migration means to change in what exists: the column, and where the previous release's API shows it.
 * Everything else must come out of the upgrade as it went in. An entry counts while the migration is new to the
 * previous release, and can go once it is not.
 */
const MEANT_TO_CHANGE = [
  {
    migration: 'Appointments',
    why: 'repair visits are numbered with all other appointments since they share a table',
    column: 'repair_schedule_entries.id',
    answer: /^\/api\/repairs\/\d+ scheduleEntries\.\d+\.id$/,
  },
];

const root = join(dirname(fileURLToPath(import.meta.url)), '..', '..', '..');
const migrationsIn = 'backend/src/HvacErp.Infrastructure/Persistence/Migrations';
const args = process.argv.slice(2);
const option = (name) => (args.includes(name) ? args[args.indexOf(name) + 1] : undefined);

const pg = {
  PGHOST: process.env.PGHOST ?? 'localhost',
  PGPORT: process.env.PGPORT ?? '5432',
  PGUSER: process.env.PGUSER ?? 'postgres',
  PGPASSWORD: process.env.PGPASSWORD ?? 'postgres',
};
// It creates databases and roles, and fills them: never on a server that somebody uses.
if (!['localhost', '127.0.0.1', '::1'].includes(pg.PGHOST)) {
  throw new Error(`This test runs on a Postgres on this machine only, not on ${pg.PGHOST}.`);
}

const execute = promisify(execFile);
async function run(command, given, { env = {}, cwd = root } = {}) {
  try {
    const { stdout } = await execute(command, given, { cwd, env: { ...process.env, ...env }, maxBuffer: 1 << 28 });
    return stdout.trim();
  } catch (error) {
    throw new Error(`${command} ${given.join(' ').slice(0, 200)} failed:\n${(error.stderr || error.stdout || error.message).trim().slice(-3000)}`);
  }
}

const problems = [];
const check = (ok, problem) => ok || problems.push(problem);
const started = Date.now();
const say = (text) => console.log(`${String(Math.round((Date.now() - started) / 1000)).padStart(4)}s  ${text}`);

// ---------------------------------------------------------------- the two releases

const from = option('--from') ?? (await run('git', ['describe', '--tags', '--match', 'v*', '--abbrev=0']));
const migrationsOf = (files) => files.filter((f) => /^\d{14}_\w+\.cs$/.test(f)).map((f) => f.slice(0, -3)).sort();
const before = migrationsOf((await run('git', ['ls-tree', '--name-only', `${from}:${migrationsIn}`])).split('\n'));
const after = migrationsOf(readdirSync(join(root, migrationsIn)));
const added = after.filter((m) => !before.includes(m));
say(`From ${from}: ${added.length} new migration(s)${added.length ? `, ${added.map((m) => m.slice(15)).join(', ')}` : ''}.`);
if (args.includes('--if-migrations') && added.length === 0) process.exit(0);
check(before.every((m) => after.includes(m)), `Migrations of ${from} are gone: ${before.filter((m) => !after.includes(m)).join(', ')}`);

const meant = MEANT_TO_CHANGE.filter((c) => added.some((m) => m.slice(15) === c.migration));
for (const { migration, why } of meant) say(`${migration} is allowed a change: ${why}.`);

const work = mkdtempSync(join(tmpdir(), 'hvac-upgrade-'));
const database = `hvac_upgrade_${randomBytes(4).toString('hex')}`;
const fresh = `${database}_fresh`;
// HTTPS, which a release may insist on for sign-in, with a certificate of this run's own.
const supabase = 'https://localhost:5410';
const [key, certificate] = [join(work, 'key.pem'), join(work, 'certificate.pem')];
const servers = [];

const sql = (text, on = database) => run('psql', ['-X', '-q', '-A', '-t', '-v', 'ON_ERROR_STOP=1', '-c', text], { env: { ...pg, PGDATABASE: on } });
const rows = async (query, on) => JSON.parse((await sql(`SELECT coalesce(json_agg(q), '[]') FROM (${query}) q`, on)) || '[]');

/** One release: its commands on the database, and its API while it runs. */
class Release {
  constructor(name, source, port) {
    this.name = name;
    this.api = join(source, 'backend', 'src', 'HvacErp.Api');
    this.url = `http://localhost:${port}`;
  }

  env(on = database) {
    return {
      ASPNETCORE_ENVIRONMENT: 'Development',
      ASPNETCORE_URLS: this.url,
      ConnectionStrings__Postgres: `Host=${pg.PGHOST};Port=${pg.PGPORT};Username=${pg.PGUSER};Password=${pg.PGPASSWORD};Database=${on}`,
      Supabase__Url: supabase,
      SSL_CERT_FILE: certificate,
      Supabase__ServiceRoleKey: 'upgrade-test',
      Bootstrap__AdminEmail: admin.email,
      Logging__LogLevel__Default: 'Warning',
    };
  }

  build = () => run('dotnet', ['build', this.api, '-c', 'Release', '-v', 'q', '--nologo']);

  command = (given, on) => run('dotnet', [join(this.api, 'bin/Release/net10.0/HvacErp.Api.dll'), ...given], { cwd: this.api, env: this.env(on) });

  async start() {
    await serve('dotnet', ['bin/Release/net10.0/HvacErp.Api.dll'], () => fetch(`${this.url}/health`).then((r) => r.ok), { cwd: this.api, env: this.env() });
  }

  async call(method, path, { company, body, expect = 200 } = {}) {
    const response = await fetch(this.url + path, {
      method,
      headers: {
        authorization: `Bearer ${await token()}`,
        ...(company ? { 'x-tenant-id': String(company) } : {}),
        ...(body ? { 'content-type': 'application/json' } : {}),
      },
      body: body && JSON.stringify(body),
    });
    const text = await response.text();
    let answer = text;
    try {
      answer = text ? JSON.parse(text) : null;
    } catch {
      // not every answer is JSON
    }
    if (expect && Math.floor(response.status / 100) !== Math.floor(expect / 100)) {
      throw new Error(`${this.name}: ${method} ${path} answered ${response.status}: ${text.slice(0, 600)}`);
    }
    return expect ? answer : { status: response.status, answer };
  }
}

/** Starts a server and waits until `ready` says it answers. */
async function serve(command, given, ready, { cwd = root, env = {} } = {}) {
  const child = spawn(command, given, { cwd, env: { ...process.env, ...env }, stdio: ['ignore', 'pipe', 'pipe'] });
  const output = [];
  for (const stream of [child.stdout, child.stderr]) stream.on('data', (d) => output.push(d));
  servers.push(Object.assign(child, { output }));
  for (let i = 0; i < 80 && child.exitCode === null; i++) {
    if (await ready().catch(() => false)) return;
    await new Promise((r) => setTimeout(r, 500));
  }
  throw new Error(`${given[0]} did not start; its output is above.`);
}

/** Asks the stand-in for Supabase, whose certificate only this run knows. */
const askSupabase = (method, path, body) =>
  new Promise((resolve, reject) => {
    https
      .request(supabase + path, { method, ca: readFileSync(certificate) }, async (response) => {
        const chunks = [];
        for await (const chunk of response) chunks.push(chunk);
        resolve(JSON.parse(Buffer.concat(chunks).toString()));
      })
      .on('error', reject)
      .end(body);
  });

const admin = { email: 'admin@upgrade.example.com', password: 'upgrade-test' };
let session;
async function token() {
  session ??= await askSupabase('POST', '/auth/v1/token?grant_type=password', JSON.stringify(admin));
  return session.access_token;
}

// ---------------------------------------------------------------- what is done and read on both

/** One job from the client to the work, saved through the API. Only what both releases take. */
async function sell(release, company, label, day) {
  const call = (method, path, body) => release.call(method, path, { company, body });
  const [unit] = await call('GET', '/api/lookups/products?category=Outdoor');
  const [installer] = await call('GET', '/api/lookups/installers');
  const [labour] = await call('GET', '/api/lookups/service-items');
  const client = await call('POST', '/api/clients', { code: `UP-${label}`, fullName: `Upgrade ${label}`, city: 'Springfield' });
  const order = (notes) => ({
    clientId: client.id, department: 'Store', predisposed: true, vat: 'Reduced10', manualDiscount: 0, installationPositionNotes: notes,
    products: [{ productId: unit.id, role: 'ExternalUnit', quantity: 1 }],
    ductedUnits: [], serviceItems: [{ serviceItemId: labour.id, quantity: 2 }], extras: [], incentives: [],
  });
  const quote = await call('POST', '/api/quotes', order('First floor'));
  await call('PUT', `/api/quotes/${quote.id}`, order('Second floor'));
  await call('POST', `/api/quotes/${quote.id}/confirm`, {});
  const planned = (date, slot) => ({ quoteId: quote.id, date: `${date}T00:00:00Z`, slot, notes: label, installerIds: [installer.id] });
  const installation = await call('POST', '/api/installations', planned(day, 'Morning'));
  await call('PUT', `/api/installations/${installation.id}`, planned(day, 'Afternoon'));
  const repair = await call('POST', '/api/repairs', {
    clientId: client.id, type: 'Repair', description: `Leak ${label}`, urgent: false, predisposed: false, allInclusive: false,
    unitCount: 1, splitCount: 1, rounding: 0, serviceItems: [{ serviceItemId: labour.id, quantity: 1 }],
  });
  await call('POST', `/api/repairs/${repair.id}/schedule`, { installerId: null, date: `${day}T00:00:00Z`, notes: label });
  await call('POST', `/api/repairs/${repair.id}/status`, { status: 'InProgress' });
  return { company, label, client: client.id, quote: quote.id, installation: installation.id, repair: repair.id };
}

/** A job reads back as it was saved, whichever release saved it. */
async function readBack(release, job) {
  const get = (path) => release.call('GET', path, { company: job.company });
  const [client, quote, installation, repair] = [
    await get(`/api/clients/${job.client}`), await get(`/api/quotes/${job.quote}`),
    await get(`/api/installations/${job.installation}`), await get(`/api/repairs/${job.repair}`),
  ];
  const found = {
    client: client.fullName, floor: quote.installationPositionNotes, status: quote.currentStatus, lines: quote.serviceItems.map((s) => s.quantity),
    slot: installation.slot, crew: installation.installers.length, repair: repair.status, visits: repair.scheduleEntries.map((v) => v.notes),
  };
  const saved = {
    client: `Upgrade ${job.label}`, floor: 'Second floor', status: 'Confirmed', lines: [2], slot: 'Afternoon', crew: 1, repair: 'InProgress', visits: [job.label],
  };
  check(isDeepStrictEqual(found, saved), `${release.name} reads job ${job.label} of company ${job.company} as ${JSON.stringify(found)}`);
}

/**
 * Every `GET` of the release that needs no more than an id, for each company: the lists, and what hangs on their first
 * three and last records. What it answers, by path. Not a client's data export: reading it writes to the audit log.
 */
async function readEverything(release, companies) {
  const { paths } = await release.call('GET', '/swagger/v1/swagger.json');
  const readable = Object.entries(paths)
    .filter(([path, { get }]) => get && !path.endsWith('/export') && !(get.parameters ?? []).some((p) => p.in === 'query' && p.required))
    .map(([path]) => path);
  const answers = new Map();
  for (const company of companies) {
    const read = async (path) => {
      const { status, answer } = await release.call('GET', path, { company, expect: null });
      check(status < 500, `${release.name}: GET ${path} (company ${company}) answered ${status}`);
      answers.set(`${company} ${path}`, { status, answer });
      return answer;
    };
    const lists = new Map();
    for (const path of readable.filter((p) => !p.includes('{'))) lists.set(path, await read(path));
    for (const path of readable.filter((p) => p.split('{').length === 2)) {
      const list = lists.get(path.slice(0, path.indexOf('/{')));
      const ids = (Array.isArray(list) ? list : (list?.items ?? [])).map((x) => x.id).filter(Boolean);
      for (const id of new Set([...ids.slice(0, 3), ...ids.slice(-1)])) await read(path.replace(/\{[^}]+\}/, id));
    }
  }
  return answers;
}

// ---------------------------------------------------------------- the upgrade

const previous = new Release(`the previous release (${from})`, join(work, 'previous'), 5411);
const candidate = new Release('this checkout', root, 5412);

async function upgrade() {
  await run('git', ['worktree', 'add', '--quiet', '--detach', join(work, 'previous'), from]);
  await run('openssl', ['req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '2', '-subj', '/CN=localhost', '-addext', 'subjectAltName=DNS:localhost', '-keyout', key, '-out', certificate]);
  await Promise.all([
    previous.build(),
    candidate.build(),
    serve(
      'node',
      ['frontend/e2e/supabase-stub.mjs', new URL(supabase).port, admin.email, admin.password, key, certificate],
      () => askSupabase('GET', '/auth/v1/.well-known/openid-configuration'),
    ),
  ]);
  say('Both releases are built.');

  await sql(
    `DO $$ BEGIN
       IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN CREATE ROLE authenticated NOLOGIN; END IF;
       IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN CREATE ROLE anon NOLOGIN; END IF;
     END $$`, 'postgres');
  for (const name of [database, fresh]) {
    await sql(`CREATE DATABASE ${name}`, 'postgres');
    // What a Supabase project has from the start, so the policies are there to be tested.
    await sql(
      `CREATE SCHEMA auth;
       CREATE FUNCTION auth.uid() RETURNS uuid LANGUAGE sql STABLE AS $f$ SELECT nullif(current_setting('request.jwt.claim.sub', true), '')::uuid $f$;
       GRANT USAGE ON SCHEMA auth, public TO authenticated, anon;
       ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT ALL ON TABLES TO authenticated, anon;
       ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT ALL ON SEQUENCES TO authenticated, anon;`, name);
  }

  // A deployment of the previous release: two companies with the demo's data, and jobs saved through its API.
  await previous.command(['migrate']);
  await previous.command(['seed-demo']);
  await previous.start();
  const { tenantId: first } = await previous.call('GET', '/api/me');
  const { id: second } = await previous.call('POST', '/api/platform/tenants', { body: { name: 'Second Company', firstStoreName: 'Main', adminEmail: admin.email } });
  await previous.command(['seed-demo', '--tenant', String(second)]);
  const companies = [first, second];
  const jobs = [];
  for (const company of companies) jobs.push(await sell(previous, company, `before-${company}`, '2031-03-03'));
  const answered = await readEverything(previous, companies);
  say(`The previous release has filled ${companies.length} companies and answers ${answered.size} reads.`);

  // The rows as they are now, beside the ones the migrations are about to touch.
  await sql(`CREATE SCHEMA before; DO $$ DECLARE t text; BEGIN
    FOR t IN SELECT tablename FROM pg_tables WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory' LOOP
      EXECUTE format('CREATE TABLE before.%1$I AS TABLE public.%1$I', t);
    END LOOP; END $$`);

  // The pre-deploy step, with the previous release still running. Running it again changes nothing.
  await candidate.command(['migrate']);
  const applied = async (on) => (await rows('SELECT migration_id FROM "__EFMigrationsHistory" ORDER BY 1', on)).map((m) => m.migration_id);
  check(isDeepStrictEqual(await applied(), after), 'The database is not at the last migration after `migrate`.');
  check((await candidate.command(['migrate'])).includes('Nothing to apply.'), 'A second `migrate` had something to apply.');
  await compareRows();
  await compareSchema();
  say('Upgraded: rows and schema compared.');

  // The minutes of a deploy: the previous release goes on working, then both do.
  const answeredNow = await readEverything(previous, companies);
  for (const [path, { status, answer }] of answered) {
    const now = answeredNow.get(path);
    if (now?.status >= 500) continue; // said already
    const changed = now?.status === status ? differences(answer, now.answer) : [`answered ${status}, now ${now ? now.status : 'nothing'}`];
    const unmeant = changed.filter((c) => !meant.some((m) => m.answer.test(`${path.slice(path.indexOf(' ') + 1)} ${c.split(':')[0]}`)));
    check(!unmeant.length, `The previous release answers GET ${path} differently after the upgrade: ${unmeant.slice(0, 3).join('; ')}`);
  }
  for (const company of companies) jobs.push(await sell(previous, company, `during-${company}`, '2031-03-04'));
  await candidate.start();
  await readEverything(candidate, companies);
  for (const company of companies) jobs.push(await sell(candidate, company, `after-${company}`, '2031-03-05'));
  for (const job of jobs) for (const release of [previous, candidate]) await readBack(release, job);
  say(`Both releases work on the upgraded database: ${jobs.length} jobs saved, each read by both.`);

  await compareCompanies(companies, jobs);
  say('The companies are apart.');
}

/** Every row the previous release left is still there, with the same values in the columns it knew. */
async function compareRows() {
  const columns = await rows(
    `SELECT b.table_name AS "table", array_agg(b.column_name::text ORDER BY b.ordinal_position) AS "before", array_agg(a.column_name::text) AS "now"
     FROM information_schema.columns b
     LEFT JOIN information_schema.columns a ON a.table_schema = 'public' AND a.table_name = b.table_name AND a.column_name = b.column_name
     WHERE b.table_schema = 'before' GROUP BY 1 ORDER BY 1`);
  for (const { table, before: had, now } of columns) {
    const gone = had.filter((c) => !now.includes(c));
    if (gone.length) problems.push(`${table}: ${gone.length === had.length ? 'the table is' : `${gone.join(', ')} ${gone.length > 1 ? 'are' : 'is'}`} gone, and the previous release still uses it`);
    const kept = had.filter((c) => !gone.includes(c) && !meant.some((m) => m.column === `${table}.${c}`));
    if (!kept.length) continue;
    const row = (schema) => `SELECT jsonb_build_object(${kept.map((c) => `'${c}', "${c}"`).join(', ')}) AS r FROM ${schema}."${table}"`;
    const lost = await rows(`${row('before')} EXCEPT ALL ${row('public')} LIMIT 3`);
    if (lost.length) problems.push(`${table}: rows were changed or lost by the upgrade, such as ${JSON.stringify(lost[0].r).slice(0, 400)}`);
  }
}

/** An upgraded database is the one a new installation gets: a released migration was not edited afterwards. */
async function compareSchema() {
  await candidate.command(['migrate'], fresh);
  // Without the key that recent versions of pg_dump put in, new each time.
  const schema = async (on) =>
    (await run('pg_dump', ['--schema-only', '--schema=public', on], { env: pg })).split('\n').filter((line) => !/^\\(un)?restrict /.test(line));
  const [upgraded, made] = [await schema(database), await schema(fresh)];
  const missing = made.filter((line) => !upgraded.includes(line));
  const extra = upgraded.filter((line) => !made.includes(line));
  check(!missing.length && !extra.length, `The upgraded schema is not that of a new installation:\n${[...missing.map((l) => `    only new:      ${l}`), ...extra.map((l) => `    only upgraded: ${l}`)].slice(0, 20).join('\n')}`);
}

/** Each company sees its own data only: through both APIs, and through the database's own policies. */
async function compareCompanies(companies, jobs) {
  const kinds = { client: 'clients', quote: 'quotes', repair: 'repairs' };
  for (const release of [previous, candidate]) {
    for (const company of companies) {
      for (const table of Object.values(kinds)) {
        const { total } = await release.call('GET', `/api/${table}?size=1`, { company });
        const [{ count }] = await rows(`SELECT count(*)::int FROM ${table} WHERE tenant_id = ${company}`);
        check(total === count, `${release.name} lists ${total} ${table} for company ${company}, which has ${count}`);
      }
      const other = jobs.find((j) => j.company !== company);
      for (const [kind, table] of Object.entries(kinds)) {
        const { status } = await release.call('GET', `/api/${table}/${other[kind]}`, { company, expect: null });
        check(status === 404, `${release.name} answers ${status} to company ${company} for a ${kind} of company ${other.company}`);
      }
    }
  }

  // A colleague who belongs to the second company only, made from the administrator's rows whatever their columns are.
  const [, second] = companies;
  const colleague = '00000000-0000-4000-8000-0000000000c2';
  await sql(
    `INSERT INTO users SELECT (jsonb_populate_record(u, '{"id": "${colleague}", "email": "colleague@upgrade.example.com", "is_platform_admin": false}')).* FROM users u WHERE email = '${admin.email}';
     INSERT INTO tenant_memberships SELECT (jsonb_populate_record(m, jsonb_build_object('user_id', '${colleague}'${(await hasColumn('tenant_memberships', 'id')) ? `, 'id', nextval(pg_get_serial_sequence('tenant_memberships', 'id'))` : ''}))).*
       FROM tenant_memberships m JOIN users u ON u.id = m.user_id WHERE u.email = '${admin.email}' AND m.tenant_id = ${second};`);
  const owned = await rows(
    `SELECT t.relname AS "table" FROM pg_class t JOIN pg_attribute c ON c.attrelid = t.oid AND c.attname = 'tenant_id'
     WHERE t.relnamespace = 'public'::regnamespace AND t.relkind = 'r' AND has_table_privilege('authenticated', t.oid, 'SELECT') ORDER BY 1`);
  const seen = await sql(
    `BEGIN; SET LOCAL ROLE authenticated; SET LOCAL request.jwt.claim.sub = '${colleague}';
     ${owned.map(({ table }) => `SELECT '${table}', count(*) FILTER (WHERE tenant_id = ${second}), count(*) FILTER (WHERE tenant_id <> ${second}) FROM "${table}";`).join('\n')}
     COMMIT;`);
  const visible = new Map(seen.split('\n').map((line) => line.split('|')).map(([table, own, others]) => [table, { own: +own, others: +others }]));
  for (const [table, { others }] of visible) check(others === 0, `Row-level security lets a colleague of company ${second} read ${others} row(s) of ${table} of another company`);
  for (const table of Object.values(kinds)) {
    const [{ count }] = await rows(`SELECT count(*)::int FROM ${table} WHERE tenant_id = ${second}`);
    check(visible.get(table)?.own === count, `Row-level security shows a colleague of company ${second} ${visible.get(table)?.own} of its ${count} ${table}`);
  }
}

const hasColumn = async (table, column) =>
  (await rows(`SELECT 1 FROM information_schema.columns WHERE table_schema = 'public' AND table_name = '${table}' AND column_name = '${column}'`)).length > 0;

/** Where two answers part: `<path>: was …, is …`. The id each request gets is no difference. */
function differences(was, is, path = '') {
  if (isDeepStrictEqual(was, is) || path === 'correlationId') return [];
  if (!was || !is || typeof was !== 'object' || typeof is !== 'object') return [`${path}: was ${JSON.stringify(was)?.slice(0, 200)}, is ${JSON.stringify(is)?.slice(0, 200)}`];
  return [...new Set([...Object.keys(was), ...Object.keys(is)])].flatMap((k) => differences(was[k], is[k], path ? `${path}.${k}` : k));
}

try {
  await upgrade();
} catch (error) {
  problems.push(error.message);
} finally {
  for (const server of servers) server.kill();
  if (problems.length) {
    for (const { output, spawnargs } of servers) {
      const said = Buffer.concat(output).toString().trim();
      if (said) console.log(`\n--- ${spawnargs.join(' ')}\n${said.slice(-4000)}`);
    }
  }
  if (args.includes('--keep')) console.log(`Kept: databases ${database} and ${fresh}.`);
  else for (const name of [database, fresh]) await sql(`DROP DATABASE IF EXISTS ${name} WITH (FORCE)`, 'postgres').catch(() => {});
  await run('git', ['worktree', 'remove', '--force', join(work, 'previous')]).catch(() => {});
  rmSync(work, { recursive: true, force: true });
}

if (problems.length) {
  console.error(`\nThe upgrade from ${from} is not safe:`);
  for (const problem of problems.slice(0, 40)) console.error(`  - ${problem}`);
  if (problems.length > 40) console.error(`  … and ${problems.length - 40} more`);
  process.exit(1);
}
say(`The upgrade from ${from} keeps the data, and both releases work on it.`);
