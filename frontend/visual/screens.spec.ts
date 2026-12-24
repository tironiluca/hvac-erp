import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test, type Page } from '@playwright/test';

// The key screens, each as people see it: on a desktop or a phone, light or dark, in English or Italian. Invented data
// (data.json, a copy of the demo's that changes only on purpose) and a clock that starts when it was recorded.
const data = join(__dirname, 'data.json');
const recordedAt = new Date(
  (JSON.parse(readFileSync(data, 'utf8')) as { recordedAt: string }).recordedAt,
);

interface Look {
  phone?: boolean;
  dark?: boolean;
  italian?: boolean;
}

interface Screen {
  name: string;
  route: string;
  looks: Look[];
  /** What to do on the screen before its picture is taken. */
  open?: (page: Page) => Promise<void>;
}

const desktop: Look = {};
const phone: Look = { phone: true };
const dark: Look = { dark: true };
const phoneDark: Look = { phone: true, dark: true };
const italian: Look = { italian: true };
const phoneItalian: Look = { phone: true, italian: true };

/** Asks the sales report for another first day, and waits for it: for a moment after the click the old one is still there. */
async function reportFrom(page: Page, from: string): Promise<void> {
  await page.locator('input[name=from]').fill(from);
  await page.locator('.sales__filters button[type=submit]').click();
  await page.getByText(`${from} – `).waitFor();
}

const SCREENS: Screen[] = [
  { name: 'dashboard', route: '/', looks: [desktop, dark, italian, phone, phoneDark] },
  { name: 'clients', route: '/clients', looks: [desktop, phone] },
  { name: 'client', route: '/clients/1', looks: [desktop] },
  {
    name: 'client-dialog',
    route: '/clients',
    looks: [phone, dark],
    open: async (page) => {
      await page.getByRole('button', { name: 'New client' }).click();
      await expect(page.getByRole('dialog')).toBeVisible();
    },
  },
  { name: 'quotes', route: '/quotes', looks: [desktop, dark, phoneItalian] },
  { name: 'quote-wizard', route: '/quotes/new', looks: [desktop, italian, phone] },
  {
    // The tax code and number of a client who is there already.
    name: 'client-known',
    route: '/clients',
    looks: [desktop, { phone: true, dark: true, italian: true }],
    open: async (page) => {
      await page.getByRole('button', { name: /New client|Nuovo cliente/ }).click();
      await page.getByLabel(/^(Tax code|Codice fiscale)/).fill('mrt mrc63h12l484f');
      await page.getByLabel(/^(Phone|Telefono)/).fill('+39 02 4837560');
      await page.locator('.client-matches').scrollIntoViewIfNeeded();
    },
  },
  {
    name: 'quotes-idle',
    route: '/quotes?attention=IdleQuotes',
    looks: [desktop, { phone: true, dark: true, italian: true }],
  },
  {
    name: 'attention-limits',
    route: '/settings/company/attention-limits',
    looks: [desktop, { phone: true, dark: true, italian: true }],
  },
  { name: 'client-duplicates', route: '/clients/duplicates', looks: [desktop, phone] },
  {
    name: 'client-merge',
    route: '/clients/duplicates',
    looks: [desktop, { phone: true, dark: true, italian: true }],
    open: async (page) => {
      await page.getByText('Giordano Francesca').click();
      await page.locator('.merge__row').first().waitFor();
    },
  },
  {
    name: 'quote-summary',
    route: '/quotes/22',
    looks: [desktop, phoneDark],
    open: async (page) => {
      await page
        .getByRole('tab', { name: 'Summary' })
        .or(page.getByRole('button', { name: 'Summary' }))
        .click();
      await page.mouse.move(0, 0);
      await page
        .getByText('Final price')
        .first()
        .evaluate((price) => price.scrollIntoView({ block: 'center' }));
    },
  },
  { name: 'repairs', route: '/repairs', looks: [desktop, phoneItalian] },
  { name: 'repair-form', route: '/repairs/new', looks: [desktop, phoneDark] },
  { name: 'calendar-week', route: '/installations', looks: [desktop, dark, italian, phone] },
  { name: 'statistics', route: '/statistics', looks: [desktop, dark, phone] },
  {
    name: 'statistics-weeks',
    route: '/statistics',
    looks: [desktop, { phone: true, dark: true, italian: true }],
    open: async (page) => {
      await reportFrom(page, '2026-01-01');
      await page.locator('hvac-sales-weeks tbody tr').nth(11).waitFor();
      await page.locator('hvac-sales-weeks').evaluate((section) => section.scrollIntoView({ block: 'start' }));
    },
  },
  {
    name: 'statistics-won',
    route: '/statistics',
    looks: [desktop, { phone: true, dark: true, italian: true }],
    open: async (page) => page.locator('.sales__age').last().scrollIntoViewIfNeeded(),
  },
  {
    name: 'statistics-by',
    route: '/statistics',
    looks: [desktop, { phone: true, dark: true, italian: true }],
    open: async (page) => {
      await reportFrom(page, '2026-07-01');
      await page.locator('hvac-sales-breakdown select').selectOption('Brand');
      // Not the table of the agents, which stays until this one is there.
      await page.locator('hvac-sales-breakdown table[aria-busy=false] th', { hasText: 'Daikin' }).waitFor();
      // To the top, whatever was scrolled before: "if needed" ended a pixel off now and then.
      await page.locator('hvac-sales-breakdown').evaluate((section) => section.scrollIntoView({ block: 'start' }));
    },
  },
  {
    name: 'statistics-work',
    route: '/statistics',
    looks: [desktop, { phone: true, dark: true, italian: true }],
    open: async (page) => {
      await reportFrom(page, '2026-07-01');
      await page.locator('hvac-sales-breakdown table[aria-busy=false]').waitFor();
      await page.locator('hvac-operations-report strong').first().waitFor();
      await page.locator('hvac-fun-facts li').first().waitFor();
      await page.locator('hvac-operations-report').evaluate((section) => section.scrollIntoView({ block: 'start' }));
    },
  },
  {
    name: 'statistics-fun',
    route: '/statistics',
    looks: [desktop, { phone: true, dark: true, italian: true }],
    open: async (page) => {
      await reportFrom(page, '2026-01-01');
      await page.locator('hvac-sales-breakdown table[aria-busy=false]').waitFor();
      await page.locator('hvac-operations-report strong').first().waitFor();
      await page.locator('hvac-fun-facts li').first().waitFor();
      await page.locator('hvac-fun-facts').evaluate((section) => section.scrollIntoView({ block: 'start' }));
    },
  },
  { name: 'fgas', route: '/fgas', looks: [desktop] },
  { name: 'settings', route: '/settings', looks: [desktop, phone] },
];

for (const { name, route, looks, open } of SCREENS) {
  for (const look of looks) {
    const picture = [name, look.phone && 'phone', look.dark && 'dark', look.italian && 'italian']
      .filter(Boolean)
      .join('-');

    test.describe(() => {
      test.use({
        viewport: look.phone ? { width: 390, height: 844 } : { width: 1280, height: 900 },
        isMobile: !!look.phone,
        hasTouch: !!look.phone,
        locale: look.italian ? 'it-IT' : 'en-GB',
      });

      test(picture, async ({ page }) => {
        const errors: string[] = [];
        page.on('pageerror', (error) => errors.push(error.message));
        await page.clock.install({ time: recordedAt });
        await page.route('**/demo/data.json', (route) => route.fulfill({ path: data }));
        await page.addInitScript(
          ([theme, language]) => {
            localStorage.setItem('hvac-theme', theme);
            localStorage.setItem('hvac-lang', language);
          },
          [look.dark ? 'dark' : 'light', look.italian ? 'it' : 'en'],
        );

        await page.goto(`/#${route}`);
        await expect(page.getByRole('heading', { level: 1 }).first()).toBeVisible();
        await expect(page.getByRole('progressbar')).toHaveCount(0);
        await open?.(page);

        await expect(page).toHaveScreenshot(`${picture}.png`);
        expect(errors).toEqual([]);
      });
    });
  }
}
