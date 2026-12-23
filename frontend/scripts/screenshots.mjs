// The screenshots of the README and docs/features.md (docs/screenshots/), taken from a running dev server against a stubbed API
// filled with invented demo data, so they need no backend, no Supabase project and no customer data.
// Every name, city and amount below is made up; keep it that way (CONTRIBUTING.md: no customer identity).
//
// Usage (from frontend/, with `npm start` running):
//   node scripts/screenshots.mjs [--base http://localhost:4200] [--out ../docs/screenshots]
// Needs Playwright with Chromium (`npx playwright install chromium` once).

import { mkdirSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const require = createRequire(import.meta.url);
const { chromium, devices } = require('playwright');
const root = join(dirname(fileURLToPath(import.meta.url)), '..');

const args = process.argv.slice(2);
const option = (name, fallback) => {
  const i = args.indexOf(`--${name}`);
  return i >= 0 ? args[i + 1] : fallback;
};
const base = option('base', 'http://localhost:4200');
const out = resolve(option('out', join(root, '..', 'docs', 'screenshots')));
mkdirSync(out, { recursive: true });

// ---- Dates: the pictures are of this week's Monday, so its five weekdays are all ahead --------------
const DAY = 86_400_000;
const today = new Date();
today.setHours(0, 0, 0, 0);
today.setDate(today.getDate() - ((today.getDay() + 6) % 7));
const weekdays = [0, 1, 2, 3, 4, 5, 6]
  .map((offset) => new Date(today.getTime() + offset * DAY))
  .filter((d) => d.getDay() !== 0 && d.getDay() !== 6);
const iso = (d) => {
  const pad = (n) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}T00:00:00`;
};
/** The n-th weekday of the week on screen (0–4). */
const day = (n) => iso(weekdays[n]);
const ago = (days, hours = 0) => new Date(today.getTime() + 9 * 3_600_000 - days * DAY - hours * 3_600_000).toISOString();

// ---- Demo data (invented) ----------------------------------------------------------------------
const clients = [
  ['C0001', 'Giulia Ferri', 'Bergamo', 'Website'],
  ['C0002', 'Marco Valli', 'Brescia', 'Referral'],
  ['C0003', 'Elena Conti', 'Lecco', 'Trade fair'],
  ['C0004', 'Paolo Neri', 'Como', 'Website'],
  ['C0005', 'Sara Galli', 'Monza', 'Walk-in'],
  ['C0006', 'Luca Ricci', 'Bergamo', 'Referral'],
  ['C0007', 'Anna Bruni', 'Cremona', 'Website'],
  ['C0008', 'Davide Costa', 'Lodi', 'Walk-in'],
].map(([code, fullName, city, sourceName], i) => ({
  id: i + 1,
  code,
  fullName,
  city,
  phone: `035 55${String(i).padStart(2, '0')} 1${i}0`,
  mobile: null,
  sourceName,
}));
const name = (id) => clients[id - 1].fullName;
const city = (id) => clients[id - 1].city;

const quoteRows = [
  [101, 1, 'Store', 'Confirmed', 4280, 1],
  [102, 2, 'Field', 'SurveyDone', 6950, 2],
  [103, 3, 'Store', 'Draft', 2390, 2],
  [104, 4, 'Field', 'Recalled', 8120, 4],
  [105, 5, 'Store', 'Confirmed', 3175, 6],
  [106, 6, 'Store', 'Draft', 1890, 7],
  [107, 7, 'Field', 'SurveyDone', 5420, 9],
  [108, 8, 'Store', 'Confirmed', 2960, 11],
];
const quotes = quoteRows.map(([number, clientId, department, currentStatus, finalPrice, age], i) => ({
  id: i + 1,
  number,
  version: 1,
  revision: 0,
  displayNumber: `${number}/1`,
  clientId,
  clientName: name(clientId),
  clientCode: clients[clientId - 1].code,
  department,
  createdAt: ago(age, 3),
  currentStatus,
  finalPrice,
}));

const repairRows = [
  ['Repair', 'New', 1, 'Polar', 'No cooling on the upper floor', true, 0, 0],
  ['Revision', 'Scheduled', 3, 'Acme', 'Yearly service, two indoor units', false, 1, 180],
  ['Repair', 'InProgress', 5, 'Nordic', 'Outdoor unit noisy at start-up', false, 2, 240],
  ['Repair', 'AwaitingPayment', 6, 'Polar', 'Refrigerant top-up', false, 4, 310],
  ['Revision', 'Closed', 7, 'Acme', 'Filter and coil cleaning', false, 8, 120],
  ['Repair', 'Urgent', 8, 'Nordic', 'Water leaking from indoor unit', true, 0, 0],
];
const repairs = repairRows.map(([type, status, clientId, brand, description, urgent, age, total], i) => ({
  id: 20 + i,
  type,
  status,
  clientId,
  clientName: name(clientId),
  brand,
  description,
  urgent,
  insertedAt: ago(age, 2),
  total,
}));

const installers = [
  ['Andrea', 1],
  ['Matteo', 1],
  ['Stefano', 2],
  ['Simone', 2],
  ['Fabio', 3],
].map(([n, crew], i) => ({ id: i + 1, name: n, crew, active: true, storeId: null, storeName: null }));
const crew = (c) => installers.filter((i) => i.crew === c).map(({ id, name: n }) => ({ id, name: n }));

const bookings = [
  [0, 'Morning', 1, 1, 1],
  [0, 'Afternoon', 5, 5, 2],
  [1, 'FullDay', 4, 4, 1],
  [1, 'Morning', 2, 2, 3],
  [2, 'Morning', 8, 8, 2],
  [2, 'Afternoon', 7, 7, 3],
  [3, 'FullDay', 2, 2, 2],
  [3, 'Morning', 6, 6, 1],
  [4, 'Afternoon', 3, 3, 1],
  [4, 'Morning', 1, 1, 2],
  [3, 'FullDay', 3, 3, 3, 3],
];
const said = (status) => ({ status, statusReason: null, statusAt: null });
const calendar = bookings.map(([offset, slot, quoteId, clientId, crewNo, halfDays = null], i) => ({
  id: 40 + i,
  storeId: 1,
  quoteId,
  quoteNumber: quotes[quoteId - 1].displayNumber,
  clientName: name(clientId),
  city: city(clientId),
  date: day(offset),
  slot,
  halfDays,
  hasReportPdf: i % 3 === 0,
  rowVersion: `v${i}`,
  ...said(offset === 0 && slot === 'Morning' ? 'Done' : offset === 0 ? 'InProgress' : 'Planned'),
  installers: crew(crewNo),
}));

const visits = [
  [0, 1, 3, 'Morning'],
  [2, 2, 1, null],
  [4, 4, 3, null],
].map(([offset, row, installerId, slot], i) => ({
  id: 80 + i,
  type: 'Repair',
  storeId: 1,
  jobId: repairs[row].id,
  reference: `#${repairs[row].id}`,
  clientName: repairs[row].clientName,
  city: city(repairs[row].clientId),
  date: day(offset),
  slot,
  halfDays: null,
  notes: null,
  rowVersion: `r${i}`,
  ...said(offset === 0 ? 'EnRoute' : 'Planned'),
  installers: installers.filter((x) => x.id === installerId).map(({ id, name: n }) => ({ id, name: n })),
}));
const reserved = [[1, 'Morning', 3, 'Van service'], [4, 'Afternoon', 5, 'F-Gas course']].map(([offset, slot, installerId, notes], i) => ({
  id: 90 + i,
  type: 'Block',
  storeId: 1,
  jobId: null,
  reference: null,
  clientName: null,
  city: null,
  date: day(offset),
  slot,
  halfDays: null,
  notes,
  rowVersion: `b${i}`,
  ...said('Planned'),
  installers: installers.filter((x) => x.id === installerId).map(({ id, name: n }) => ({ id, name: n })),
}));
const appointments = [
  ...calendar.map(({ quoteId, quoteNumber, hasReportPdf, ...c }) => ({ ...c, type: 'Installation', jobId: quoteId, reference: quoteNumber, notes: null })),
  ...visits,
  ...reserved,
];

const daysOff = [
  { id: 70, installerId: null, installerName: null, name: 'Stocktaking', firstDay: day(4), lastDay: day(4), slot: 'Afternoon', everyYear: false },
  { id: 71, installerId: 5, installerName: 'Fabio', name: null, firstDay: day(0), lastDay: day(0), slot: null, everyYear: false },
];

const branding = {
  primarySeed: '#2B6CB0', tertiarySeed: '#DD6B20', neutralSeed: '#5F6368', portalTitle: 'HVAC ERP',
  logoUrl: null, logoDarkUrl: null, faviconUrl: null, loginBackgroundUrl: null, updatedAt: '', company: false,
};

const page = (items) => ({ items, total: items.length, page: 1, size: 25 });
const lookup = (codes) => codes.map((code, i) => ({ code, label: code, sortOrder: i + 1, active: true }));

const api = {
  '/api/me': {
    email: 'admin@example.com',
    role: 'Admin',
    isPlatformAdmin: true,
    tenantId: 1,
    storeId: 1,
    modules: ['Erp', 'FGas'],
    tenants: [{ id: 1, name: 'Demo Climate Co.', role: 'Admin', stores: [{ id: 1, name: 'Main store', city: 'Bergamo' }] }],
  },
  '/api/dashboard': {
    weekStart: iso(today),
    quotes: {
      awaitingSurvey: 2,
      awaitingRecall: 2,
      awaitingConfirmation: 1,
      confirmedLast30Days: 3,
      oldestOpen: quotes.filter((q) => q.currentStatus !== 'Confirmed').slice(0, 4),
    },
    openRepairsByStatus: [
      { status: 'New', count: 3 },
      { status: 'Urgent', count: 1 },
      { status: 'Scheduled', count: 4 },
      { status: 'InProgress', count: 2 },
      { status: 'AwaitingPayment', count: 1 },
    ],
    urgentOpenRepairs: 2,
    weekInstallations: calendar.slice(0, 6).map((c) => ({
      id: c.id,
      quoteId: c.quoteId,
      quoteNumber: c.quoteNumber,
      clientName: c.clientName,
      city: c.city,
      date: c.date,
      slot: c.slot,
      halfDays: c.halfDays,
      installers: c.installers.map((i) => i.name),
      status: c.status,
    })),
    today: {
      total: 3,
      done: 1,
      notDone: 0,
      items: appointments.filter((a) => a.date === day(0)).sort((a, b) => (a.status === 'Done') - (b.status === 'Done')),
    },
    recentActivity: [
      { kind: 'Quote', entityId: 1, reference: '101/1', clientName: name(1), status: 'Confirmed', occurredAt: ago(0, 1), changedBy: 'Sales' },
      { kind: 'Repair', entityId: 20, reference: '#20', clientName: name(1), status: 'New', occurredAt: ago(0, 2), changedBy: 'Sales' },
      { kind: 'Quote', entityId: 2, reference: '102/1', clientName: name(2), status: 'SurveyDone', occurredAt: ago(0, 5), changedBy: 'Field' },
      { kind: 'Repair', entityId: 22, reference: '#22', clientName: name(5), status: 'InProgress', occurredAt: ago(1, 1), changedBy: 'Andrea' },
    ],
    erpExportsFailed: 0,
    followUps: {
      overdue: 0,
      today: 1,
      items: [{ id: 1, quoteId: 3, quoteNumber: '103/1', clientName: name(3), clientPhone: '555 0103', dueDate: iso(today), note: 'Call again about the indoor unit' }],
    },
  },
  '/api/clients': page(clients),
  '/api/quotes': page(quotes),
  '/api/repairs': page(repairs),
  '/api/installations': page(calendar),
  '/api/appointments/unscheduled': page(
    quotes.slice(3, 6).map((q) => ({
      type: 'Installation', jobId: q.id, storeId: 1, reference: `${q.number}/1`, clientName: q.clientName, city: city(q.clientId),
      urgent: false, since: q.createdAt, description: null,
    })),
  ),
  '/api/appointments': appointments,
  '/api/days-off/calendar': daysOff,
  '/api/lookups/installers': installers,
  '/api/lookups/day-slots': lookup(['Morning', 'Afternoon', 'FullDay']),
  '/api/lookups/repair-statuses': lookup([
    'New', 'Urgent', 'Scheduled', 'InProgress', 'AwaitingPayment', 'PendingOffSeason',
    'ClosedByInstallers', 'Closed', 'AssistanceRequested', 'AssistanceContacted',
  ]),
  '/api/platform/lookups/repair-statuses': [
    ['New', 'New', '#1E88E5', true],
    ['Urgent', 'Urgent', '#E53935', false],
    ['Scheduled', 'Assigned', '#8E24AA', false],
    ['InProgress', 'In progress', '#FB8C00', false],
    ['AwaitingPayment', 'Awaiting payment', '#6D4C41', false],
    ['Closed', 'Closed', '#43A047', false],
  ].map(([code, label, color, required], i) => ({ code, label, description: null, color, sortOrder: i + 1, active: true, required })),
};

// ---- Browser -------------------------------------------------------------------------------------
const b64 = (o) => Buffer.from(JSON.stringify(o)).toString('base64url');
const exp = Math.floor(Date.now() / 1000) + 3600;
const user = { id: 'u1', aud: 'authenticated', role: 'authenticated', email: 'admin@example.com', app_metadata: {}, user_metadata: {}, factors: [], created_at: '2026-01-01T00:00:00Z' };
const token = `${b64({ alg: 'HS256', typ: 'JWT' })}.${b64({ sub: 'u1', exp, aal: 'aal1', role: 'authenticated', email: user.email })}.sig`;
const session = { access_token: token, refresh_token: 'r', token_type: 'bearer', expires_in: 3600, expires_at: exp, user };

const SHOTS = [
  { file: 'dashboard.png', route: '/' },
  { file: 'installation-calendar.png', route: '/installations' },
  { file: 'quotes.png', route: '/quotes' },
  { file: 'repairs-bulk-actions.png', route: '/repairs', action: 'select' },
  { file: 'settings-lookups.png', route: '/settings/deployment/lookups' },
  { file: 'dashboard-dark.png', route: '/', dark: true },
  { file: 'phone-repairs.png', route: '/repairs', phone: true },
];

const browser = await chromium.launch();
for (const shot of SHOTS) {
  const context = await browser.newContext({
    ...(shot.phone ? { ...devices['iPhone 13'], deviceScaleFactor: 2 } : { viewport: { width: 1600, height: 960 }, deviceScaleFactor: 1 }),
    colorScheme: shot.dark ? 'dark' : 'light',
    locale: 'en-GB',
  });
  await context.clock.setFixedTime(new Date(today.getTime() + 9 * 3_600_000));
  await context.addInitScript(
    ([s, dark]) => {
      localStorage.setItem('sb-your-project-auth-token', s);
      localStorage.setItem('hvac-theme', dark ? 'dark' : 'light');
    },
    [JSON.stringify(session), !!shot.dark],
  );
  await context.route('**/*.supabase.co/**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '{}' }));
  await context.route('**/hubs/**', (r) => r.abort());
  await context.route('**/api/**', (r) => {
    const path = new URL(r.request().url()).pathname;
    const body = api[path] ?? (path.startsWith('/api/branding') ? branding : []);
    return r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });
  });
  const tab = await context.newPage();
  await tab.goto(base + shot.route);
  await tab.waitForTimeout(2500);
  if (shot.action === 'select') {
    const boxes = tab.locator('td mat-checkbox input');
    await boxes.nth(0).check();
    await boxes.nth(2).check();
    await tab.waitForTimeout(600);
  }
  await tab.screenshot({ path: join(out, shot.file) });
  console.log(`✓ ${shot.file}`);
  await context.close();
}
await browser.close();
