// The accessibility audit of the roadmap (§8): axe-core (WCAG 2.1 A/AA plus best practices) over
// the main screens of a running dev server, signed in as an Admin against a stubbed API, so no
// backend or Supabase project is needed. Exits 1 when a rule fails. Not run in CI: it needs a
// browser and `npm start`; CI runs the static part, scripts/check-a11y.mjs.
//
// Usage (from frontend/, with `npm start` running):
//   node scripts/a11y-audit.mjs [--dark] [--phone] [--base http://localhost:4200] [route…]
// A route may end in `#search`, `#menu`, `#month`, `#jobs`, `#cities`, `#reserve`, `#new`, `#views`, `#columns`,
// `#select`, `#import`, `#stale` or `#row` to open the search dialog, the phone menu, the calendar's month view, its jobs to
// schedule or its dialog to reserve time, the list's "new" dialog, saved views, the wide table's column
// chooser, by ticking the first row the bulk-actions bar, the import dialog with a file read, what a save says after
// someone else's, or the first row's dialog before the audit.
// Needs Playwright with Chromium (`npx playwright install chromium` once).

import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const require = createRequire(import.meta.url);
const { chromium, devices } = require('playwright');
const root = join(dirname(fileURLToPath(import.meta.url)), '..');
const axeSource = readFileSync(join(root, 'node_modules', 'axe-core', 'axe.min.js'), 'utf8');

const args = process.argv.slice(2);
const flag = (name) => args.includes(`--${name}`);
const baseIndex = args.indexOf('--base');
const base = baseIndex >= 0 ? args[baseIndex + 1] : 'http://localhost:4200';
const routes = args.filter((a, i) => !a.startsWith('--') && args[i - 1] !== '--base');
const ROUTES = [
  '/', '/#search', '/clients', '/clients#new', '/clients#views', ...(flag('phone') ? [] : ['/clients#columns']), '/clients/1', '/clients/1#stale',
  '/quotes', '/quotes/new', '/repairs', '/repairs#select', '/repairs/new',
  '/installations', '/installations#month', '/installations#jobs', '/installations#cities', '/installations#reserve', '/installations/new', '/installations/days-off', '/fgas', '/settings', '/settings/company',
  '/settings/company/members', '/settings/company/pdf-templates', '/settings/company/erp-exports',
  '/settings/company/audit-log', '/settings/company/installers', '/settings/company/installers#row', '/settings/company/crews', '/settings/company/installation-times', '/settings/company/unit-matrices', '/settings/company/unit-matrices#import', '/settings/company/unit-matrices/1', '/settings/deployment/look',
  '/settings/deployment/lookups', '/settings/deployment/lookups#row', '/settings/deployment/jobs', '/account/security',
];

// A signed-in session the SPA accepts (the API is stubbed, so the token is never checked).
const b64 = (o) => Buffer.from(JSON.stringify(o)).toString('base64url');
const exp = Math.floor(Date.now() / 1000) + 3600;
const user = { id: 'u1', aud: 'authenticated', role: 'authenticated', email: 'admin@example.com', app_metadata: {}, user_metadata: {}, factors: [], created_at: '2026-01-01T00:00:00Z' };
const token = `${b64({ alg: 'HS256', typ: 'JWT' })}.${b64({ sub: 'u1', exp, aal: 'aal1', role: 'authenticated', email: user.email })}.sig`;
const session = { access_token: token, refresh_token: 'r', token_type: 'bearer', expires_in: 3600, expires_at: exp, user };

const page1 = (items) => ({ items, total: items.length, page: 1, size: 25 });
const appointments = [
  { id: 3, type: 'Installation', jobId: 5, reference: '12/1', clientName: 'Sample Client', city: 'Springfield', slot: 'Morning', status: 'EnRoute' },
  { id: 4, type: 'Repair', jobId: 9, reference: '#9', clientName: 'Sample Client', city: 'Springfield', slot: null, status: 'NotDone', statusReason: 'Nobody home' },
  { id: 5, type: 'Block', jobId: null, reference: null, clientName: null, city: null, slot: 'Afternoon', notes: 'Van service' },
].map((a) => ({ notes: null, halfDays: null, status: 'Planned', statusReason: null, statusAt: null, ...a, storeId: 1, date: `${new Date().toISOString().slice(0, 10)}T00:00:00Z`, rowVersion: 'v1', installers: [{ id: 1, name: 'Sample Installer' }] }));
const daysOff = [
  { id: 1, installerId: null, installerName: null, name: 'Stocktaking' },
  { id: 2, installerId: 1, installerName: 'Sample Installer', name: null },
].map((d) => ({ ...d, firstDay: appointments[0].date, lastDay: appointments[0].date, slot: null, everyYear: false }));
const api = {
  '/api/me': { email: user.email, role: 'Admin', isPlatformAdmin: true, tenantId: 1, storeId: 1, modules: ['Erp', 'FGas'], tenants: [{ id: 1, name: 'Demo', role: 'Admin', stores: [{ id: 1, name: 'Main', city: null }] }] },
  '/api/clients': page1([{ id: 1, code: 'C0001', fullName: 'Sample Client', city: 'Springfield', phone: '555 0100', mobile: null, sourceName: 'Web' }]),
  '/api/clients/1/overview': {
    client: { id: 1, code: 'C0001', fullName: 'Sample Client', city: 'Springfield', address: '1 Main St', phone: '555 0100', mobile: null, email: 'client@example.com' },
    referredByClientName: null,
    quotes: { total: 1, items: [{ id: 5, number: 12, version: 1, revision: 0, department: 'Store', currentStatus: 'Draft', finalPrice: 2400, createdAt: '2026-12-01T10:00:00Z' }] },
    appointments: { total: 1, items: [{ kind: 'Installation', recordId: 3, reference: '12/1', date: '2099-01-05T00:00:00Z', slot: 'FullDay', halfDays: 3, installers: ['Alex'], notes: null, status: 'NotDone', statusReason: 'No parts' }] },
    repairs: { total: 1, items: [{ id: 9, type: 'Repair', description: 'No cooling', brand: 'Acme', status: 'New', total: 120, insertedAt: '2026-12-01T10:00:00Z' }] },
    fGasRecords: { total: 0, items: [] },
    documents: { total: 1, items: [{ kind: 'QuotePdf', recordId: 5, attachmentId: null, reference: '12/1', fileName: null, date: '2026-12-01T10:00:00Z' }] },
  },
  '/api/quotes': page1([{ id: 5, displayNumber: '12/1', clientName: 'Sample Client', department: 'Store', currentStatus: 'Draft', finalPrice: 2400, createdAt: '2026-12-01T10:00:00Z' }]),
  '/api/repairs': page1([{ id: 9, type: 'Repair', clientName: 'Sample Client', brand: 'Acme', status: 'New', urgent: true, total: 120, insertedAt: '2026-12-01T10:00:00Z' }]),
  '/api/lookups/installers': [{ id: 1, name: 'Sample Installer', crew: 1, active: true, storeId: null, storeName: null }],
  '/api/installations': page1([]),
  '/api/appointments': appointments,
  '/api/appointments/unscheduled': page1([
    { type: 'Repair', jobId: 9, storeId: 1, reference: '#9', clientName: 'Sample Client', city: 'Springfield', urgent: true, since: '2026-12-01T10:00:00Z', description: 'No cooling' },
    { type: 'Installation', jobId: 5, storeId: 1, reference: '12/1', clientName: 'Sample Client', city: 'Springfield', urgent: false, since: '2026-12-01T10:00:00Z', description: null, estimatedHalfDays: 5 },
  ]),
  '/api/days-off': page1(daysOff),
  '/api/days-off/calendar': daysOff,
  '/api/fgas-records/register': page1([{ id: 1, clientName: 'Sample Client', reference: '12/1', quoteId: 5, repairId: null, gasType: 'R32', kilogramsOfGas: 1.2, isRefill: false, hasExtraCharge: true, recordedAt: '2026-12-01T10:00:00Z' }]),
  '/api/fgas-records/register/totals': [{ gasType: 'R32', records: 1, kilograms: 1.2, refillKilograms: 0.2 }],
  '/api/platform/lookups/repair-statuses': [
    { code: 'New', label: 'New', description: null, color: '#1E88E5', sortOrder: 1, active: true, required: true },
    { code: 'Urgent', label: 'Urgent', description: 'Call back today', color: null, sortOrder: 2, active: false, required: false },
  ],
  '/api/audit-entries': page1([]),
  '/api/admin/installers': page1([{ id: 1, name: 'Sample Installer', mobile: null, email: null, department: null, crew: 1, active: true, storeId: null, storeName: null, fGasCertificateNumber: null, fGasCertificateExpiresOn: null, calendarFeedCreatedAt: '2026-12-01T09:00:00Z' }]),
  '/api/admin/installers/1/calendar-feed': { key: 'sample-key-sample-key-sample-key-sample-key', createdAt: '2026-12-23T09:00:00Z' },
  '/api/admin/installation-times': { outdoorUnitHours: 2, indoorUnitHours: 3, preparedIndoorUnitHours: null, airOutletHours: 1, hoursPerDay: 8 },
  '/api/admin/unit-matrices': [{ productId: 1, brand: 'Acme', model: 'OUT-3', active: true, maxIndoorUnits: 3, indoorUnits: 2, combinations: 2, source: 'Data book, p. 12', updatedAt: '2026-12-01T10:00:00Z', updatedBy: 'admin@example.com' }],
  '/api/admin/unit-matrices/import': {
    applied: false,
    outdoorUnits: [
      { productId: 1, brand: 'Acme', model: 'OUT-3', isNew: false, indoorUnits: { added: 2, changed: 0, removed: 1 }, combinations: { added: 0, changed: 4, removed: 0 }, detailsChanged: true },
      { productId: 4, brand: 'Acme', model: 'OUT-2', isNew: true, indoorUnits: { added: 3, changed: 0, removed: 0 }, combinations: { added: 5, changed: 0, removed: 0 }, detailsChanged: false },
    ],
    problems: [], problemCount: 0, ignoredColumns: ['note'],
  },
  '/api/lookups/products': [{ id: 1, brand: 'Acme', model: 'OUT-3', category: 'Outdoor', price: 1000, active: true, discountTiers: [] }],
  '/api/lookups/products/1/matrix': {
    maxIndoorUnits: 3,
    source: 'Data book, p. 12',
    indoorUnits: [
      { productId: 2, brand: 'Acme', model: 'IN-25', active: true, size: '25' },
      { productId: 3, brand: 'Acme', model: 'IN-35', active: false, size: '35' },
    ],
    combinations: [{ sizes: '25+25', coolingKw: 5, heatingKw: 5.6 }, { sizes: '25+35', coolingKw: null, heatingKw: null }],
  },
  '/api/erp-exports': { enabled: true, failed: 0, pending: 0, sent: 0, truncated: false, items: [] },
  '/api/dashboard': { weekStart: '2026-12-14T00:00:00Z', quotes: { awaitingSurvey: 3, awaitingRecall: 2, awaitingConfirmation: 1, confirmedLast30Days: 4, oldestOpen: [] }, openRepairsByStatus: [{ code: 'New', count: 2 }], urgentOpenRepairs: 1, weekInstallations: [], recentActivity: [], erpExportsFailed: 1, followUps: { overdue: 1, today: 0, items: [{ id: 1, quoteId: 5, quoteNumber: '12/1', clientName: 'Sample Client', clientPhone: '555 0100', dueDate: '2026-12-10T00:00:00Z', note: 'Call again' }] }, today: { total: 3, done: 1, notDone: 1, items: appointments } },
};

const browser = await chromium.launch();
const context = await browser.newContext({
  ...(flag('phone') ? devices['iPhone 13'] : { viewport: { width: 1280, height: 900 } }),
});
await context.addInitScript(([s, theme]) => {
  // The SPA's Supabase client keeps its session under `sb-<project>-auth-token`.
  localStorage.setItem('sb-your-project-auth-token', s);
  // The theme is the app's own setting (ThemeService), not the browser's colour scheme.
  localStorage.setItem('hvac-theme', theme);
}, [JSON.stringify(session), flag('dark') ? 'dark' : 'light']);
await context.route('**/*.supabase.co/**', (r) => r.fulfill({ status: 200, contentType: 'application/json', body: '{}' }));
await context.route('**/api/**', (r) => {
  const path = new URL(r.request().url()).pathname;
  if (r.request().method() === 'PUT') {
    const changed = { by: 'colleague@example.com', at: '2026-12-01T10:00:00Z', rowVersion: 'v2' };
    return r.fulfill({ status: 409, contentType: 'application/json', body: JSON.stringify({ changed }) });
  }
  const body = api[path] ?? (path.startsWith('/api/branding') ? {} : []);
  return r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) });
});

const page = await context.newPage();
let failures = 0;
for (const spec of routes.length ? routes : ROUTES) {
  const [route, action] = spec.split('#');
  await page.goto(base + route);
  await page.waitForTimeout(2500);
  if (action === 'search') await page.keyboard.press('Control+k');
  if (action === 'menu') await page.click('.shell__menu-btn');
  if (action === 'month') await page.getByText('Month', { exact: true }).first().click();
  if (action === 'new') await page.locator('.hvac-page__header button').first().click();
  if (action === 'jobs' || action === 'cities') {
    const toggle = page.getByRole('button', { name: 'To schedule' });
    await toggle.waitFor();
    // The app remembers the list open from an earlier route.
    if (!(await page.locator('hvac-unscheduled-jobs').count())) await toggle.click();
  }
  if (action === 'cities') {
    await page.getByLabel('Order', { exact: true }).click();
    await page.getByRole('option', { name: 'By city' }).click();
    await page.locator('.jobs__city').first().waitFor();
  }
  if (action === 'reserve') await page.getByRole('button', { name: 'Reserve time' }).click();
  if (action === 'views') await page.getByRole('button', { name: 'Saved views', exact: true }).click();
  if (action === 'columns') await page.getByRole('button', { name: 'Columns', exact: true }).click();
  if (action === 'select') await page.locator('td mat-checkbox input').first().check();
  if (action === 'import') {
    await page.getByRole('button', { name: 'Import from a file' }).click();
    await page.locator('input[type=file]').setInputFiles({ name: 'units.csv', mimeType: 'text/csv', buffer: Buffer.from('outdoor') });
  }
  if (action === 'stale') {
    await page.getByRole('button', { name: 'Edit' }).first().click();
    await page.locator('mat-dialog-container button[type=submit], mat-dialog-actions button').last().click();
    await page.getByRole('alertdialog').waitFor();
  }
  if (action === 'row') await page.locator('tr.mat-mdc-row').first().click();
  if (action) await page.waitForTimeout(800);

  await page.addScriptTag({ content: axeSource });
  const { violations } = await page.evaluate(() =>
    window.axe.run(document, { runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'best-practice'] }),
  );
  failures += violations.length;
  console.log(`${violations.length ? '✗' : '✓'} ${spec}`);
  for (const v of violations) {
    console.log(`    [${v.impact}] ${v.id}: ${v.help}`);
    for (const node of v.nodes.slice(0, 3)) console.log(`      ${node.target.join(' ')}  ${node.html.slice(0, 160)}`);
  }
}
await browser.close();
console.log(failures ? `\na11y-audit: ${failures} rule(s) failed` : '\na11y-audit: no violations');
process.exit(failures ? 1 : 0);
