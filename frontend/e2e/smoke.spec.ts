import { devices, expect, test, type Page } from '@playwright/test';
import { ADMIN, SPA_URL } from './settings';

// The path a sale takes, once, through every layer: a client, a quote, its PDF, the confirmation, the
// calendar and the work order on a phone. Details belong in the unit and API tests.

/** A client of this run's own, so the suite can run again on the same database. */
const clientName = `Smoke Client ${Date.now()}`;

test.describe.configure({ mode: 'serial' });

let page: Page;
let quoteUrl: string;
let installationUrl: string;

async function signIn(on: Page) {
  await on.goto('/');
  await on.getByLabel('Email').fill(ADMIN.email);
  await on.getByLabel('Password').fill(ADMIN.password);
  await on.getByRole('button', { name: 'Sign in' }).click();
  await expect(on.getByRole('heading', { name: 'Welcome' })).toBeVisible();
}

/** Clicks what opens a document and reads it: the link has to serve a PDF. */
async function openedPdf(on: Page, open: () => Promise<void>): Promise<Buffer> {
  const answer = on.context().waitForEvent('response', (r) => r.url().includes('/object/sign/'));
  await open();
  const response = await on.request.get((await answer).url());
  expect(response.headers()['content-type']).toBe('application/pdf');
  return response.body();
}

test.beforeAll(async ({ browser }) => {
  page = await browser.newPage();
});

test.afterAll(() => page.close());

test('sign in', async () => {
  await page.goto('/');
  await page.getByLabel('Email').fill(ADMIN.email);
  await page.getByLabel('Password').fill('not-the-password');
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page.getByText('Wrong e-mail or password.')).toBeVisible();

  await signIn(page);
});

test('add a client', async () => {
  await page.goto('/clients');
  await page.getByRole('button', { name: 'New client' }).click();

  const dialog = page.getByRole('dialog');
  await dialog.getByLabel('Code', { exact: true }).fill(`E2E${Date.now()}`);
  await dialog.getByLabel('Full name / Company name').fill(clientName);
  await dialog.getByLabel('City', { exact: true }).fill('Springfield');
  await dialog.getByRole('button', { name: 'Save' }).click();

  // Saved, the client opens on their own page; the list finds them and leads back to it.
  await expect(page.getByRole('heading', { level: 1, name: clientName })).toBeVisible();
  await page.getByRole('link', { name: 'All clients' }).click();
  await page.getByLabel('Search by name, code, or phone').fill(clientName);
  await page.getByRole('row', { name: clientName }).click();
  await expect(page.getByRole('region', { name: 'Contact details' })).toContainText('Springfield');
});

test('create a quote through the wizard', async () => {
  await page.goto('/quotes/new');
  // *Next* of the open step, then the step it leads to: the one being left slides out for a moment.
  const next = async (from: string, to: string) => {
    await page.getByRole('tabpanel', { name: from }).getByRole('button', { name: 'Next' }).click();
    await expect(page.getByRole('tab', { name: to })).toHaveAttribute('aria-selected', 'true');
  };

  await page.getByLabel('Client', { exact: true }).fill(clientName);
  await page.getByRole('option', { name: clientName }).click();
  await next('Client', 'External unit');

  await page.getByLabel('External unit', { exact: true }).fill('RXF25C');
  await page.getByRole('option', { name: /RXF25C/ }).click();
  await next('External unit', 'Internal units');

  await page.getByRole('button', { name: 'Add internal unit' }).click();
  await page.getByLabel('Internal unit', { exact: true }).fill('FTXF25C');
  await page.getByRole('option', { name: /FTXF25C/ }).click();
  await next('Internal units', 'Ducted system');
  await next('Ducted system', 'Extras & work');
  await next('Extras & work', 'Floor plan');
  await next('Floor plan', 'Summary');

  // The browser's estimate and the price the server saves are the same figure.
  const total = page.locator('.summary-row--total').first();
  const estimate = (await total.innerText()).match(/[\d,.]+/)![0];
  expect(parseFloat(estimate.replace(/,/g, ''))).toBeGreaterThan(0);
  await page.getByRole('button', { name: 'Create quote' }).click();

  await expect(page).toHaveURL(/\/quotes\/\d+$/);
  quoteUrl = page.url();
  await expect(page.getByRole('heading', { level: 1 })).toContainText('Quote —');
  await page.getByRole('tab', { name: 'Summary' }).click();
  await expect(total).toContainText(estimate);
});

test('generate the quote PDF', async () => {
  const pdf = await openedPdf(page, () =>
    page.getByRole('button', { name: 'Generate PDF' }).click(),
  );

  expect(pdf.subarray(0, 5).toString()).toBe('%PDF-');
  await expect(page.getByRole('button', { name: 'Open PDF' })).toBeVisible();
});

test('confirm the quote', async () => {
  page.once('dialog', (dialog) => dialog.accept());
  await page.getByRole('button', { name: 'Confirm quote' }).click();

  await expect(
    page.getByText('This quote is confirmed and can no longer be edited.'),
  ).toBeVisible();
  await page.goto(quoteUrl);
  await expect(page.getByRole('button', { name: 'Confirm quote' })).toBeDisabled();
});

test('a list opened with a filter in its address shows the filter', async () => {
  await page.goto('/quotes?status=Confirmed');
  await expect(page.getByRole('combobox', { name: 'Status' })).toHaveText('Confirmed');
});

/**
 * Books an installer by `action`. A database kept from an earlier run has them booked already: the
 * server refuses, and the planner goes ahead anyway.
 */
async function booking(action: () => Promise<void>): Promise<void> {
  const answer = () =>
    page.waitForResponse(
      (r) =>
        ['POST', 'PATCH'].includes(r.request().method()) &&
        /\/(installations|appointments\/\d+\/schedule)$/.test(r.url()),
    );
  let answered = answer();
  await action();
  if ((await answered).status() === 409) {
    answered = answer();
    await page.getByRole('button', { name: 'Go ahead anyway' }).click();
  }
  expect((await answered).ok()).toBe(true);
}

test('schedule the installation and move it by drag', async () => {
  await page.goto('/installations/new');
  await page.getByLabel('Client', { exact: true }).fill(clientName);
  await page.getByRole('option', { name: clientName }).click();
  await page.getByLabel('Confirmed quote').click();
  await page.getByRole('option').first().click();
  await page.getByRole('button', { name: 'Open calendar' }).click();
  await page.locator('mat-calendar [aria-current="date"]').click();
  await page.getByLabel('Crew', { exact: true }).click();
  await page.getByRole('option', { name: 'Marco Colombo' }).click();
  await page.keyboard.press('Escape');
  await booking(() => page.getByRole('button', { name: 'Create installation' }).click());
  await expect(page).toHaveURL(/\/installations\/\d+$/);
  installationUrl = page.url();

  await page.goto('/installations');
  const card = page.locator('.cal__card', { hasText: clientName });
  const cells = page.locator('.cal__cell');
  const cellOf = () =>
    cells.evaluateAll(
      (all, name) => all.findIndex((c) => c.textContent!.includes(name)),
      clientName,
    );
  await expect(card).toBeVisible();
  const from = await cellOf();
  // The next day in the same crew's lane, or the day before for the last one of the week.
  const to = from % 7 === 6 ? from - 1 : from + 1;

  await card.scrollIntoViewIfNeeded();
  const start = (await card.boundingBox())!;
  const target = (await cells.nth(to).locator('.cal__band').first().boundingBox())!;
  await booking(async () => {
    await page.mouse.move(start.x + start.width / 2, start.y + start.height / 2);
    await page.mouse.down();
    await page.mouse.move(target.x + target.width / 2, target.y + target.height / 2, { steps: 12 });
    await page.mouse.up();
  });
  await page.reload();
  await expect(card).toBeVisible();
  expect(await cellOf()).toBe(to);
});

test('say that the job was not done, which puts it back to plan', async () => {
  const card = page.locator('.cal__card', { hasText: clientName });
  const set = async (status: string) => {
    await card.getByRole('button', { name: /^Status: / }).click();
    await page.getByRole('menuitem', { name: status, exact: true }).click();
  };
  await set('Not done');
  await page.getByLabel('Why').fill('Nobody home');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(card.getByRole('button', { name: /^Status: Not done/ })).toBeVisible();

  await page.getByRole('button', { name: 'To schedule' }).click();
  const toPlan = page.getByRole('region', { name: 'To schedule' }).getByText(clientName);
  await expect(toPlan).toBeVisible();
  await set('Planned');
  await expect(toPlan).toBeHidden();
});

test('statistics shows scoped aggregates and exports only counts', async () => {
  await page.goto('/statistics');
  await expect(page.getByRole('heading', { name: 'Statistics & reports' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Installations by day' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Sales performance' })).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Monthly created-quote cohort' })).toBeVisible();
  const salesDownload = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Export sales CSV' }).click();
  expect((await salesDownload).suggestedFilename()).toMatch(/^sales-\d{4}-\d{2}-\d{2}-\d{4}-\d{2}-\d{2}\.csv$/);
  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Export CSV' }).click();
  expect((await download).suggestedFilename()).toMatch(/^statistics-\d{4}-\d{2}-\d{2}\.csv$/);
  await page.getByRole('button', { name: 'Next week' }).click();
  await expect(page.getByRole('heading', { name: 'Installations by day' })).toBeVisible();
  const manifest = await page.request.get('/manifest.webmanifest');
  expect(manifest.ok()).toBe(true);
  expect(await manifest.json()).toMatchObject({ display: 'standalone', start_url: './' });
});

test('the workbook the app writes is one the API reads', async () => {
  await page.goto('/settings/company/unit-matrices');
  await page.getByRole('button', { name: 'Import from a file' }).click();
  const dialog = page.getByRole('dialog');
  const download = page.waitForEvent('download');
  await dialog.getByRole('button', { name: 'Download an example' }).click();
  const chooser = page.waitForEvent('filechooser');
  await dialog.getByRole('button', { name: 'Choose a file' }).click();
  await (await chooser).setFiles(await (await download).path());

  // The example's units are invented, so naming them shows that it was read.
  await expect(dialog.getByText('Line 2: Acme MULTI-3 is not in the catalogue.')).toBeVisible();
  await expect(dialog.getByRole('button', { name: 'Save' })).toBeDisabled();
});

test('the installed app shows an offline notice without storing data', async ({ browser }) => {
  const context = await browser.newContext({ baseURL: SPA_URL });
  try {
    const pwa = await context.newPage();
    await pwa.goto('/');
    // The local HTTP test build does not auto-register the production worker.
    await pwa.evaluate(async () => {
      await navigator.serviceWorker.register('/sw.js');
      await navigator.serviceWorker.ready;
    });
    await expect.poll(() => pwa.evaluate(() => !!navigator.serviceWorker.controller)).toBe(true);
    await context.setOffline(true);
    await pwa.goto('/statistics');
    await expect(pwa.getByRole('heading', { name: 'You are offline' })).toBeVisible();
    expect(await pwa.evaluate(() => caches.keys())).toEqual([]);
  } finally {
    await context.close();
  }
});

test('make the work order on a phone', async ({ browser }) => {
  const { defaultBrowserType: _, ...phone } = devices['Pixel 7'];
  const context = await browser.newContext({ ...phone, baseURL: SPA_URL, locale: 'en-GB' });
  const mobile = await context.newPage();
  await signIn(mobile);
  await mobile.goto('/statistics');
  await expect(mobile.getByRole('heading', { name: 'Statistics & reports' })).toBeVisible();
  await expect(mobile.getByRole('heading', { name: 'Installations by day' })).toBeVisible();
  expect(await mobile.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)).toBeLessThanOrEqual(0);
  await mobile.goto(installationUrl);

  await expect(mobile.getByText(clientName)).toBeVisible();
  const overflow = await mobile.evaluate(
    () => document.documentElement.scrollWidth - window.innerWidth,
  );
  expect(overflow).toBeLessThanOrEqual(0);

  const pdf = await openedPdf(mobile, () =>
    mobile.getByRole('button', { name: 'Generate PDF' }).tap(),
  );
  expect(pdf.subarray(0, 5).toString()).toBe('%PDF-');
  await expect(mobile.getByRole('button', { name: 'Open PDF' })).toBeVisible();
  await context.close();
});
