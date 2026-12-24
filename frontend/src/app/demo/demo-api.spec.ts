import { AttentionLimits } from '../core/models/admin.model';
import { Appointment, UnscheduledJob } from '../core/models/appointment.model';
import { InstallationEstimate } from '../core/models/installation.model';
import recorded from '../../../demo/data.json';
import { DemoApi, NOT_IN_DEMO } from './demo-api';
import { DemoData, shiftDates, weeksSince } from './demo-data';
import { UnitMatrix, UnitMatrixListItem } from '../core/models/catalogue.model';
import { Product } from '../core/models/lookup.model';
import type { Attention, AttentionKind, Dashboard } from '../core/models/dashboard.model';
import { AuditEntry } from '../core/models/audit.model';
import {
  Client,
  ClientDuplicate,
  ClientMergePreview,
  ClientOverview,
} from '../core/models/client.model';
import { DayOff } from '../core/models/day-off.model';
import { FGasRegisterItem, FGasTotal } from '../core/models/fgas-record.model';
import { QuoteDetail, UpsertQuoteRequest } from '../core/models/quote.model';
import type {
  FunFacts,
  Operations,
  SalesBreakdown,
  SalesDimension,
  Statistics,
} from '../core/models/statistics.model';
import { PagedResult } from '../core/models/paging.model';
import { toLocalDateIso } from '../core/utils/date.util';

const data = recorded as unknown as DemoData;
/** Installations that can still be moved. */
const PLANNED = data.installations.filter((i) => i.status === 'Planned');

function api(now = new Date(data.recordedAt)): DemoApi {
  return new DemoApi(data, () => now);
}

function call(demo: DemoApi, method: string, url: string, body: unknown = null) {
  const [path, query] = url.split('?');
  return demo.handle({ method, path, params: new URLSearchParams(query ?? ''), body });
}

function get<T>(demo: DemoApi, url: string): T {
  const { status, body } = call(demo, 'GET', url);
  expect(status, url).toBe(200);
  return body as T;
}

/** The request the quote form would send to save `q` unchanged. */
function upsertOf(q: QuoteDetail): UpsertQuoteRequest {
  return {
    clientId: q.clientId,
    operatorId: q.operatorId,
    parentQuoteId: q.parentQuoteId,
    department: q.department,
    predisposed: q.predisposed,
    vat: q.vat,
    manualDiscount: q.manualDiscount,
    incentives: q.incentives.map((i) => ({
      incentiveSchemeId: i.incentiveSchemeId,
      mode: i.mode ?? undefined,
      value: i.value ?? undefined,
    })),
    products: q.products.map((p) => ({
      productId: p.productId,
      role: p.role,
      quantity: p.quantity,
    })),
    ductedUnits: q.ductedUnits,
    serviceItems: q.serviceItems.map((s) => ({
      serviceItemId: s.serviceItemId,
      quantity: s.quantity,
    })),
    extras: q.extras.map((e) => ({ extraTypeId: e.extraTypeId, quantity: e.quantity })),
  };
}

describe('demo dates', () => {
  it('moves dates and date-times by whole days, keeping their shape', () => {
    expect(
      shiftDates(
        {
          a: '2026-12-20',
          b: '2026-12-20T09:30:00Z',
          c: 'x',
          d: [1, '2026-02-27T08:00:00.123+01:00'],
        },
        7,
      ),
    ).toEqual({
      a: '2026-12-27',
      b: '2026-12-27T09:30:00Z',
      c: 'x',
      d: [1, '2026-03-06T08:00:00.123+01:00'],
    });
  });

  it('counts whole weeks since the recording', () => {
    expect(weeksSince('2026-12-20T09:00:00Z', new Date('2026-12-20T10:00:00Z'))).toBe(0);
    expect(weeksSince('2026-12-20T09:00:00Z', new Date('2027-01-04T10:00:00Z'))).toBe(2);
  });

  it('keeps the calendar full on a later visit', () => {
    const later = new Date(new Date(data.recordedAt).getTime() + 90 * 86_400_000);
    const before = get<unknown[]>(api(), '/appointments?from=2026-12-21&to=2026-12-27').length;
    const shifted = get<unknown[]>(
      api(later),
      '/appointments?from=2027-03-22&to=2027-03-28',
    ).length;
    expect(shifted).toBe(before);
  });
});

describe('DemoApi statistics', () => {
  it('counts seeded created quotes and distinct first-confirmation purchases in the requested period', () => {
    const from = data.recordedAt.slice(0, 7) + '-01';
    const to = data.recordedAt.slice(0, 10);
    const start = Date.parse(from);
    const end = Date.parse(to) + 86_400_000;
    const created = data.quotes.filter(
      (q) => Date.parse(q.createdAt) >= start && Date.parse(q.createdAt) < end,
    );
    const count = data.quotes.filter((q) => {
      const first = Math.min(
        ...q.statusEvents
          .filter((e) => e.status === 'Confirmed')
          .map((e) => Date.parse(e.occurredAt)),
      );
      return first >= start && first < end;
    }).length;
    const report = get<Statistics>(api(), `/statistics?from=${from}&to=${to}`);
    expect(report.issuedCount).toBe(created.length);
    expect(report.purchaseCount).toBe(count);
    expect(report.months.reduce((sum, month) => sum + month.issuedCount, 0)).toBe(created.length);
    expect(
      get<Statistics>(api(), `/statistics?from=${from}&to=${to}&storeId=987654`).issuedCount,
    ).toBe(0);
    expect(call(api(), 'GET', '/statistics?from=2026-01-01').status).toBe(400);

    // By any dimension the quotes add up to the report; units count what is on them.
    for (const by of [
      'Agent',
      'Store',
      'Department',
      'Source',
      'PriceRange',
    ] satisfies SalesDimension[]) {
      const { rows, countsUnits } = get<SalesBreakdown>(
        api(),
        `/statistics/breakdown?by=${by}&from=${from}&to=${to}`,
      );
      const sum = (key: 'issuedCount' | 'confirmedCount') =>
        rows.reduce((total, row) => total + row[key], 0);
      expect([by, countsUnits, sum('issuedCount'), sum('confirmedCount')]).toEqual([
        by,
        false,
        report.issuedCount,
        report.cohortConfirmedCount,
      ]);
    }
    const units = get<SalesBreakdown>(
      api(),
      `/statistics/breakdown?by=Brand&from=${from}&to=${to}`,
    );
    expect(units.countsUnits).toBe(true);
    expect(units.rows[0].issuedCount).toBeGreaterThanOrEqual(units.rows[0].confirmedCount);
    const ranges = get<SalesBreakdown>(
      api(),
      `/statistics/breakdown?by=PriceRange&from=${from}&to=${to}`,
    ).rows;
    expect(ranges.map((r) => parseInt(r.name!, 10))).toEqual(
      ranges.map((r) => parseInt(r.name!, 10)).sort((a, b) => a - b),
    );
    // A quote with two incentives is under both, one without any under none.
    const incentives = get<SalesBreakdown>(
      api(),
      `/statistics/breakdown?by=Incentive&from=${from}&to=${to}`,
    ).rows;
    expect(incentives.map((r) => r.name)).toContain(null);
    expect(incentives.reduce((sum, r) => sum + r.issuedCount, 0)).toBeGreaterThanOrEqual(
      report.issuedCount,
    );
    expect(call(api(), 'GET', '/statistics/breakdown?by=Brand&from=2026-01-01').status).toBe(400);

    expect(report.weeks.reduce((sum, w) => sum + w.issuedCount, 0)).toBe(report.issuedCount);
    expect(report.weeks.reduce((sum, w) => sum + w.purchaseCount, 0)).toBe(report.purchaseCount);
    expect(report.weeks.every((w) => new Date(w.monday).getUTCDay() === 1)).toBe(true);
    expect(report.purchaseUnitsValue).toBeGreaterThan(report.purchaseInstallationValue);

    const { cycle } = report;
    expect(cycle.closedCount).toBeGreaterThan(0);
    expect(cycle.closedCount).toBeLessThanOrEqual(count);
    expect(cycle.closedWithin7Days).toBeLessThanOrEqual(cycle.closedWithin30Days);
    expect(cycle.recalledConfirmedCount).toBeLessThanOrEqual(
      Math.min(cycle.recalledCount, report.cohortConfirmedCount),
    );
    expect(cycle.open.map((age) => age.fromDays)).toEqual([0, 8, 31, 91]);
    // The same whatever the period, and nothing without a quote.
    expect(get<Statistics>(api(), '/statistics?from=2020-01-01&to=2020-01-31').cycle).toMatchObject(
      { closedCount: 0, medianDays: null, open: cycle.open },
    );
  });
});

describe('DemoApi fun facts', () => {
  it('finds the records of the period, each with its quote', () => {
    const [from, to] = ['2026-01-01', '2026-12-23'];
    const facts = get<FunFacts>(api(), `/statistics/fun-facts?from=${from}&to=${to}`);
    const { cycle } = get<Statistics>(api(), `/statistics?from=${from}&to=${to}`);
    expect(facts.favouriteWeekday!.total).toBe(cycle.closedCount);
    expect(facts.favouriteWeekday!.count).toBeGreaterThanOrEqual(cycle.closedCount / 7);
    expect(facts.recordDay!.count).toBeLessThanOrEqual(cycle.closedCount);
    expect(facts.fastestYes!.hours).toBeLessThanOrEqual(cycle.medianDays! * 24);
    const quote = data.quotes.find((q) => q.id === facts.fastestYes!.quoteId)!;
    expect(facts.fastestYes!.reference.startsWith(`${quote.number}/`)).toBe(true);
    expect(facts.installed!.btu / facts.installed!.units).toBeGreaterThanOrEqual(7000);
    expect(facts.lowGwpShare).toBe(1); // every unit of the demo has R32
    const { from: first, to: last, days } = facts.longestStreak!;
    expect((Date.parse(last) - Date.parse(first)) / 86_400_000).toBeGreaterThanOrEqual(days - 1);

    expect(get<FunFacts>(api(), `/statistics/fun-facts?from=${from}&to=${to}&storeId=404`)).toEqual(
      {
        from,
        to,
        installed: null,
        favouriteWeekday: null,
        recordDay: null,
        longestStreak: null,
        fastestYes: null,
        mostRemade: null,
        lowGwpShare: null,
      },
    );
    expect(call(api(), 'GET', '/statistics/fun-facts?from=2026-01-01').status).toBe(400);
  });
});

describe('DemoApi operations', () => {
  it('tells how the work goes', () => {
    const [from, to] = ['2026-01-01', '2026-12-31'];
    const { installations, repairs, jobs } = get<Operations>(
      api(),
      `/statistics/operations?from=${from}&to=${to}&operatorId=404`,
    );
    expect(installations.count).toBeGreaterThan(0);
    expect(installations.within30Days).toBeLessThanOrEqual(installations.count);
    expect(repairs.map((r) => r.type)).toEqual(['Repair', 'Revision']);
    expect(repairs[0].closedCount).toBeGreaterThan(0);
    expect(repairs[0].medianDays).toBeGreaterThan(0);
    expect(Math.min(jobs.done, jobs.notDone, jobs.open)).toBeGreaterThan(0);

    // As every crew of the demo has two people and works for every store.
    const { crews } = get<Operations>(
      api(),
      '/statistics/operations?from=2026-12-07&to=2026-12-13',
    );
    expect(crews.map((c) => c.crew)).toEqual([...crews.map((c) => c.crew)].sort());
    for (const crew of crews) {
      expect(crew.installers).toBe(2);
      expect(crew.availableHalfDays).toBeLessThanOrEqual(20);
      expect(crew.bookedHalfDays).toBeLessThanOrEqual(crew.availableHalfDays);
    }
    expect(Math.max(...crews.map((c) => c.bookedHalfDays))).toBeGreaterThan(0);

    const nowhere = get<Operations>(
      api(),
      `/statistics/operations?from=${from}&to=${to}&storeId=404`,
    );
    expect(nowhere).toMatchObject({
      installations: { count: 0, medianDays: null },
      jobs: { done: 0, notDone: 0, open: 0 },
    });
    expect(call(api(), 'GET', '/statistics/operations?from=2026-01-01').status).toBe(400);
  });
});

describe('DemoApi lists', () => {
  it('gives an installer a store, on the calendar too', () => {
    const demo = api();
    type InstallerRow = { id: number; storeId: number | null; storeName: string | null };
    const lookup = () => get<InstallerRow[]>(demo, '/lookups/installers');
    const [{ id }] = lookup();
    const store = get<{ id: number; name: string }[]>(demo, '/admin/stores')[0];
    expect(call(demo, 'PUT', `/admin/installers/${id}`, { storeId: store.id }).status).toBe(200);
    expect(lookup().find((i) => i.id === id)).toMatchObject({
      storeId: store.id,
      storeName: store.name,
    });
  });

  it('reassigns and unassigns a crew in both installer lists', () => {
    const demo = api();
    type InstallerRow = { id: number; crew: number | null };
    const lookup = () => get<InstallerRow[]>(demo, '/lookups/installers');
    const installer = lookup()[0];
    const url = `/admin/installers/${installer.id}/crew`;
    expect(call(demo, 'PUT', url, { crew: 100 }).status).toBe(400);
    expect(call(demo, 'PUT', '/admin/installers/999999/crew', { crew: 2 }).status).toBe(404);
    for (const crew of [installer.crew === 2 ? 3 : 2, null]) {
      expect(call(demo, 'PUT', url, { crew }).body).toMatchObject({ id: installer.id, crew });
      expect(lookup().find((row) => row.id === installer.id)?.crew).toBe(crew);
      const reference = get<PagedResult<InstallerRow>>(demo, '/admin/installers?size=100');
      expect(reference.items.find((row) => row.id === installer.id)?.crew).toBe(crew);
    }
  });

  it('pages, sorts and searches clients as the API does', () => {
    const demo = api();
    const first = get<PagedResult<{ fullName: string }>>(demo, '/clients?page=1&size=10');
    expect(first.total).toBe(data.clients.length);
    expect(first.items).toHaveLength(10);
    const names = first.items.map((c) => c.fullName);
    expect(names).toEqual([...names].sort((a, b) => a.localeCompare(b)));

    const term = data.clients[0].fullName.split(' ')[0].toLowerCase();
    const found = get<PagedResult<{ fullName: string }>>(demo, `/clients?search=${term}&size=100`);
    expect(found.total).toBeGreaterThan(0);
  });

  it('defaults quotes to the newest first and filters by status', () => {
    const demo = api();
    const page = get<PagedResult<{ createdAt: string; currentStatus: string }>>(
      demo,
      '/quotes?status=Draft&size=100',
    );
    expect(page.items.every((q) => q.currentStatus === 'Draft')).toBe(true);
    const dates = page.items.map((q) => q.createdAt);
    expect(dates).toEqual([...dates].sort().reverse());
  });

  it('answers 400 to an unknown sort or a page too large', () => {
    const demo = api();
    expect(call(demo, 'GET', '/repairs?sort=nope').status).toBe(400);
    expect(call(demo, 'GET', '/repairs?size=101').status).toBe(400);
  });

  it('serves the admin reference lists', () => {
    const page = get<PagedResult<{ name: string }>>(api(), '/admin/installers?size=100');
    expect(page.total).toBe(data.reference['installers'].length);
    const schemes = get<PagedResult<{ code: string; quotes: number }>>(
      api(),
      '/admin/incentive-schemes',
    );
    expect(schemes.items[0]).toMatchObject({ code: 'ENERGY_TAX_DEDUCTION', quotes: 65 });
  });

  it('keeps the products and offers a new one to the quote wizard', () => {
    const demo = api();
    const outdoor = get<PagedResult<{ category: string; brand: string }>>(
      demo,
      '/admin/products?category=Outdoor&size=100',
    );
    expect(outdoor.total).toBe(data.products.filter((p) => p.category === 'Outdoor').length);

    const priceListId = data.reference['price-lists'][0].id;
    const { body } = call(demo, 'POST', '/admin/products', {
      priceListId,
      brand: 'Zephyr',
      model: 'Z-35',
      category: 'Outdoor',
      price: 900,
      active: true,
    });
    const added = body as { id: number; priceList: string; hasPhoto: boolean };
    expect(added).toMatchObject({
      priceList: data.reference['price-lists'][0]['description'],
      hasPhoto: false,
    });
    expect(
      get<unknown[]>(demo, '/lookups/products?category=Outdoor&search=z-35 zephyr'),
    ).toHaveLength(1);

    call(demo, 'PUT', `/admin/products/${added.id}`, { ...added, price: 950 });
    call(demo, 'PUT', `/admin/products/${added.id}`, { ...added, price: 950, active: false });
    const prices = (id: number) =>
      get<{ price: number }[]>(demo, `/admin/products/${id}/prices`).map((p) => p.price);
    expect(prices(added.id)).toEqual([950, 900]);
    expect(prices(data.products[0].id)[0]).toBe(data.products[0].price);
    expect(get<unknown[]>(demo, '/lookups/products?search=zephyr')).toHaveLength(0);
    expect(
      get<PagedResult<unknown>>(demo, '/admin/products?search=35 zephyr&active=false').total,
    ).toBe(1);

    const onQuote = data.quotes.find((q) => q.products.length > 0)!.products[0].productId;
    expect(call(demo, 'DELETE', `/admin/products/${onQuote}`).status).toBe(409);
    expect(call(demo, 'DELETE', `/admin/products/${added.id}`).status).toBe(204);
  });
});

describe('DemoApi screens', () => {
  it('adds up the dashboard from the data', () => {
    const demo = api();
    const dashboard = get<{
      quotes: { awaitingSurvey: number; oldestOpen: unknown[] };
      recentActivity: unknown[];
    }>(demo, '/dashboard');
    expect(dashboard.quotes.awaitingSurvey).toBe(
      data.quotes.filter((q) => q.currentStatus === 'Draft').length,
    );
    expect(dashboard.quotes.oldestOpen).toHaveLength(5);
    expect(dashboard.recentActivity).toHaveLength(10);
  });

  it('signs the visitor in as an administrator of the deployment', () => {
    const me = get<{ role: string; isPlatformAdmin: boolean; tenants: unknown[] }>(api(), '/me');
    expect(me.role).toBe('Admin');
    expect(me.isPlatformAdmin).toBe(true);
    expect(me.tenants).toHaveLength(1);
  });

  it('finds a client in the global search', () => {
    const name = data.clients[0].fullName;
    const result = get<{ clients: { items: { fullName: string }[] } }>(
      api(),
      `/search?q=${encodeURIComponent(name)}`,
    );
    expect(result.clients.items.map((c) => c.fullName)).toContain(name);
  });
});

describe('DemoApi attention', () => {
  it('counts what its lists hold', () => {
    const demo = api();
    const today = new Date(data.recordedAt).toISOString().slice(0, 10);
    const lists: Partial<Record<AttentionKind, string>> = {
      IdleQuotes: '/quotes',
      OverdueFollowUps: '/quotes',
      LateInstallations: '/installations',
      LateVisits: '/repairs',
    };
    const found = get<Attention[]>(demo, `/dashboard/attention?today=${today}`);
    expect(found.filter((a) => a.count > 0).map((a) => a.kind)).toEqual([
      'IdleQuotes',
      'OverdueFollowUps',
      'LateInstallations',
    ]);
    for (const [kind, path] of Object.entries(lists)) {
      expect(
        get<PagedResult<unknown>>(demo, `${path}?attention=${kind}&today=${today}`).total,
      ).toBe(found.find((a) => a.kind === kind)!.count);
    }
  });

  it('follows the limits its Admin sets', () => {
    const demo = api();
    const idle = () =>
      get<Attention[]>(demo, '/dashboard/attention').find((a) => a.kind === 'IdleQuotes')!;
    const before = idle();
    const limits = get<AttentionLimits>(demo, '/admin/attention-limits');
    expect(
      call(demo, 'PUT', '/admin/attention-limits', { ...limits, idleQuoteDays: limits.quoteDays })
        .status,
    ).toBe(400);
    call(demo, 'PUT', '/admin/attention-limits', { ...limits, idleQuoteDays: 3 });
    expect(idle().limit).toBe(3);
    expect(idle().count).toBeGreaterThan(before.count);
  });
});

describe('DemoApi edits', () => {
  it('proposes clients entered twice, forgets a pair said to be different, and merges one', () => {
    const demo = api();
    const pairs = () => get<PagedResult<ClientDuplicate>>(demo, '/clients/duplicates').items;
    const [strong, weak] = pairs();
    expect(pairs().map((p) => [p.first.code, p.second.code, p.same, p.strong])).toEqual([
      ['DEMO0007', 'DEMO0122', ['TaxCode', 'Phone'], true],
      ['DEMO0002', 'DEMO0034', ['Phone'], false],
    ]);

    call(demo, 'PUT', '/clients/duplicates/distinct', {
      firstId: weak.second.id,
      secondId: weak.first.id,
      distinct: true,
    });
    expect(pairs()).toHaveLength(1);

    const { keep, remove } = get<ClientMergePreview>(
      demo,
      `/clients/${strong.second.id}/merge/${strong.first.id}`,
    );
    expect([keep.repairs, remove.repairs]).toEqual([0, 1]);
    const { status } = call(demo, 'POST', `/clients/${keep.client.id}/merge`, {
      removeId: remove.client.id,
      keepVersion: '',
      removeVersion: '',
      take: ['Phone'],
    });
    expect(status).toBe(200);

    expect(pairs()).toEqual([]);
    const page = get<ClientOverview>(demo, `/clients/${keep.client.id}/overview`);
    expect([page.formerCodes, page.client.phone, page.client.fullName, page.repairs.total]).toEqual(
      [['DEMO0007'], remove.client.phone, 'Giordano Francesca', 1],
    );
    expect(call(demo, 'GET', `/clients/${remove.client.id}`).status).toBe(404);
    expect(
      get<PagedResult<Client>>(demo, '/clients?search=demo0007').items.map((c) => c.code),
    ).toEqual(['DEMO0122']);
    expect(get<PagedResult<AuditEntry>>(demo, '/audit-entries?action=Merged').total).toBe(1);
  });

  it('follows quotes up: due on the dashboard and in the list until done', () => {
    type FollowUps = {
      followUps: { overdue: number; today: number; items: { id: number; quoteId: number }[] };
    };
    const demo = api();
    const today = toLocalDateIso(new Date(data.recordedAt));
    const dashboard = () => get<FollowUps>(demo, `/dashboard?today=${today}`).followUps;
    const listed = (mine: boolean) =>
      get<PagedResult<{ id: number }>>(
        demo,
        `/quotes?followUpBy=${today}&followUpMine=${mine}`,
      ).items.map((q) => q.id);
    expect(dashboard()).toMatchObject({ overdue: 1, today: 2 });

    // A recall with a day to call again adds one; given to somebody else, it is no longer mine.
    const quote = data.quotes.find((q) => !q.confirmed && !listed(false).includes(q.id))!;
    call(demo, 'POST', `/quotes/${quote.id}/recall`, { notes: 'No answer', followUpDate: today });
    expect(listed(true)).toContain(quote.id);
    const [added] = get<{ followUps: { id: number }[] }>(demo, `/quotes/${quote.id}`).followUps;
    const path = `/quotes/${quote.id}/follow-ups/${added.id}`;
    const owners = get<{ id: string; name: string }[]>(
      demo,
      `/quotes/${quote.id}/follow-ups/owners`,
    );
    call(demo, 'PUT', path, {
      dueDate: today,
      ownerId: owners.find((o) => o.name === 'Sales colleague')!.id,
    });
    expect(listed(true)).not.toContain(quote.id);
    expect(listed(false)).toContain(quote.id);

    call(demo, 'POST', `${path}/done`);
    expect(listed(false)).not.toContain(quote.id);
    const [first] = dashboard().items;
    call(demo, 'POST', `/quotes/${first.quoteId}/follow-ups/${first.id}/done`);
    expect(dashboard()).toMatchObject({ overdue: 0, today: 2 });
  });

  it("prices a saved quote with the form's own estimate", () => {
    // The seed's prices are invented; a save re-prices, as the API's QuotePricingService does.
    const demo = api();
    const q = data.quotes.find((x) => x.products.length > 0 && x.incentives.length === 0)!;
    const request = upsertOf(q);
    const first = call(demo, 'PUT', `/quotes/${q.id}`, request).body as QuoteDetail;
    expect(first.finalPrice).toBeGreaterThan(0);
    const again = call(demo, 'PUT', `/quotes/${q.id}`, request).body as QuoteDetail;
    expect(again.finalPrice).toBe(first.finalPrice);

    const extra = data.quotes
      .flatMap((x) => x.extras)
      .find((e) => !request.extras.some((r) => r.extraTypeId === e.extraTypeId));
    const more = call(demo, 'PUT', `/quotes/${q.id}`, {
      ...request,
      extras: [...request.extras, { extraTypeId: extra!.extraTypeId, quantity: 1 }],
    }).body as QuoteDetail;
    expect(more.finalPrice).toBeGreaterThan(first.finalPrice);
  });

  it('numbers a new quote after the last one', () => {
    const demo = api();
    const q = data.quotes[0];
    const created = call(demo, 'POST', '/quotes', { ...upsertOf(q), parentQuoteId: undefined })
      .body as QuoteDetail;
    expect(created.number).toBe(Math.max(...data.quotes.map((x) => x.number)) + 1);
    expect(created.version).toBe(1);
    expect(created.currentStatus).toBe('Draft');
  });

  it('numbers a revision, a version and a duplicate as the API does', () => {
    const demo = api();
    const first = data.quotes.find(
      (q) => q.confirmed && data.quotes.some((x) => x.parentQuoteId === q.id),
    )!;
    const other = data.clients.find((c) => c.id !== first.clientId)!;
    const copy = (path: string, body = {}) =>
      call(demo, 'POST', `/quotes/${first.id}/${path}`, body).body as QuoteDetail;

    const revision = copy('revisions');
    const version = copy('versions');
    const duplicate = copy('duplicates', { clientId: other.id });

    expect(revision).toMatchObject({
      number: first.number,
      version: 1,
      revision: 1,
      currentStatus: 'Draft',
      parentQuoteId: first.id,
    });
    expect(revision.products.map((p) => p.productId)).toEqual(
      first.products.map((p) => p.productId),
    );
    expect(version).toMatchObject({ number: first.number, version: 3, revision: 0 });
    expect(duplicate.number).toBe(Math.max(...data.quotes.map((x) => x.number)) + 1);
    expect(duplicate).toMatchObject({ clientId: other.id, clientName: other.fullName });
    expect(
      get<QuoteDetail[]>(demo, `/quotes/${version.id}/series`).map((q) => [q.version, q.revision]),
    ).toEqual([
      [1, 0],
      [1, 1],
      [2, 0],
      [3, 0],
    ]);
    expect(call(demo, 'DELETE', `/quotes/${first.id}`).status).toBe(400);
  });

  it('moves a quote through its workflow and logs it', () => {
    const demo = api();
    const draft = data.quotes.find((q) => q.currentStatus === 'Draft')!;
    expect(call(demo, 'POST', `/quotes/${draft.id}/survey`).status).toBe(204);
    expect(get<QuoteDetail>(demo, `/quotes/${draft.id}`).currentStatus).toBe('SurveyDone');
    const audit = get<PagedResult<{ entity: string; entityKey: string }>>(demo, '/audit-entries');
    expect(audit.items[0]).toMatchObject({ entity: 'Quote', entityKey: String(draft.id) });
  });

  it('creates, edits and deletes a client', () => {
    const demo = api();
    const created = call(demo, 'POST', '/clients', { code: 'DEMO1', fullName: 'Zeta Test' })
      .body as { id: number };
    expect(get<{ fullName: string }>(demo, `/clients/${created.id}`).fullName).toBe('Zeta Test');
    call(demo, 'PUT', `/clients/${created.id}`, { code: 'DEMO1', fullName: 'Zeta Renamed' });
    expect(get<{ fullName: string }>(demo, `/clients/${created.id}`).fullName).toBe('Zeta Renamed');
    expect(call(demo, 'DELETE', `/clients/${created.id}`).status).toBe(204);
    expect(call(demo, 'GET', `/clients/${created.id}`).status).toBe(404);
  });

  it("answers a client's page with their records and nobody else's", () => {
    const demo = api();
    const id = data.installations.map(
      (i) => data.quotes.find((q) => q.id === i.quoteId)!.clientId,
    )[0];
    const page = get<ClientOverview>(demo, `/clients/${id}/overview`);

    expect(page.client.id).toBe(id);
    expect(page.quotes.total).toBe(data.quotes.filter((q) => q.clientId === id).length);
    expect(page.quotes.items.every((q) => q.clientId === id)).toBe(true);
    expect(page.appointments.items.some((a) => a.kind === 'Installation')).toBe(true);
    const dates = page.appointments.items.map((a) => a.date);
    expect(dates).toEqual([...dates].sort().reverse());
    expect(call(demo, 'GET', '/clients/999999/overview').status).toBe(404);
  });

  it('refuses to delete a client with quotes', () => {
    const demo = api();
    expect(call(demo, 'DELETE', `/clients/${data.quotes[0].clientId}`).status).toBe(409);
  });

  it('reschedules an installation and refuses a stale one', () => {
    const demo = api();
    const [i] = PLANNED;
    const moved = call(demo, 'PATCH', `/appointments/${i.id}/schedule`, {
      date: '2027-01-05',
      slot: 'Morning',
      installerIds: [],
      rowVersion: i.rowVersion,
    });
    expect(moved.status).toBe(200);
    const again = call(demo, 'PATCH', `/appointments/${i.id}/schedule`, {
      date: '2027-01-06',
      slot: 'Morning',
      installerIds: [],
      rowVersion: i.rowVersion,
    });
    expect(again.status).toBe(409);
  });

  it('has repair visits on the calendar and moves them', () => {
    const demo = api();
    const repair = data.repairs.find((r) => r.scheduleEntries.some((v) => v.status === 'Planned'))!;
    const visit = repair.scheduleEntries.find((v) => v.status === 'Planned')!;
    const on = (date: string) =>
      get<Appointment[]>(
        demo,
        `/appointments?from=${date.slice(0, 10)}&to=${date.slice(0, 10)}`,
      ).find((a) => a.id === visit.id);
    expect(on(visit.date)).toMatchObject({
      type: 'Repair',
      jobId: repair.id,
      reference: `#${repair.id}`,
      slot: visit.slot,
    });

    const url = `/appointments/${visit.id}/schedule`;
    const moved = { date: '2027-06-04T00:00:00', slot: null, installerIds: [] };
    expect(call(demo, 'PATCH', url, { ...moved, slot: 'Morning' }).body).toMatchObject({
      slot: 'Morning',
    });
    expect(call(demo, 'PATCH', url, moved).body).toMatchObject({
      id: visit.id,
      date: moved.date,
      installers: [],
    });
    expect(on(moved.date)).toMatchObject({ notes: visit.notes });
  });

  it('lists the jobs to plan, and plans them', () => {
    const demo = api();
    const list = (query = '') =>
      get<PagedResult<UnscheduledJob>>(demo, `/appointments/unscheduled?size=100${query}`);
    const { items, total } = list();
    expect(items.map((j) => j.urgent)).toEqual(items.map((j) => j.urgent).sort((a, b) => +b - +a));
    const quote = items.find((j) => j.type === 'Installation')!;
    const repair = items.find((j) => j.type === 'Repair')!;
    expect(
      list(`&type=Repair&search=${encodeURIComponent(repair.reference)}`).items.map((j) => j.jobId),
    ).toContain(repair.jobId);

    const plan = (job: UnscheduledJob, slot: string | null) =>
      call(demo, 'POST', '/appointments', {
        type: job.type,
        jobId: job.jobId,
        date: '2027-06-03T00:00:00',
        slot,
        installerIds: [],
      });
    expect(plan(quote, null).status).toBe(400);
    expect(plan(quote, 'Morning').body).toMatchObject({
      type: 'Installation',
      jobId: quote.jobId,
      slot: 'Morning',
    });
    expect(plan(repair, 'Afternoon').body).toMatchObject({
      type: 'Repair',
      jobId: repair.jobId,
      slot: 'Afternoon',
    });
    expect(plan(quote, 'Morning').status).toBe(400); // one more is planned from the installation
    expect(list().total).toBe(total - 2);
  });

  it('has longer jobs on every day they take, and more than one per quote when asked', () => {
    const demo = api();
    const { quoteId } = PLANNED[0];
    const who = 986;
    const create = (over: object) =>
      call(demo, 'POST', '/installations', {
        quoteId,
        date: '2027-06-08T00:00:00',
        slot: 'Afternoon',
        halfDays: 4,
        installerIds: [who],
        ...over,
      });
    expect(create({}).status).toBe(400);
    const { id } = create({ another: true }).body as { id: number };
    const of = get<PagedResult<{ id: number }>>(
      demo,
      `/installations?quoteId=${quoteId}&from=2027-06-10&size=100`,
    );
    expect(of.items.map((i) => i.id)).toEqual([id]);

    const on = (date: string) =>
      get<Appointment[]>(demo, `/appointments?from=${date}&to=${date}`).some((a) => a.id === id);
    expect(['2027-06-07', '2027-06-08', '2027-06-09', '2027-06-10', '2027-06-11'].map(on)).toEqual([
      false,
      true,
      true,
      true,
      false,
    ]);

    // It is over at noon of the last day.
    const last = { another: true, date: '2027-06-10T00:00:00', halfDays: null };
    expect(create({ ...last, slot: 'Morning' }).body).toMatchObject({
      conflicts: [{ installerId: who, halfDays: 4 }],
    });
    expect(create({ ...last, slot: 'Afternoon' }).status).toBe(200);
    const move = { date: '2027-07-05T00:00:00', slot: 'Morning', installerIds: [who] };
    expect(call(demo, 'PATCH', `/appointments/${id}/schedule`, move).body).toMatchObject({
      slot: 'FullDay',
      halfDays: 4,
    });
  });

  it('refuses a double booking until it is accepted, and lets a repair visit be changed and removed', () => {
    const demo = api();
    const [first, second] = PLANNED;
    const repair = data.repairs[0];
    const who = 987;
    const plan = (i: typeof first, slot: string, acceptConflicts = false) =>
      call(demo, 'PATCH', `/appointments/${i.id}/schedule`, {
        date: '2027-06-01T00:00:00',
        slot,
        installerIds: [who],
        acceptConflicts,
      });
    expect(plan(first, 'Morning').status).toBe(200);
    expect(plan(second, 'Afternoon').status).toBe(200);
    const refused = plan(second, 'FullDay');
    expect(refused.status).toBe(409);
    expect(refused.body).toMatchObject({
      conflicts: [
        { installerId: who, kind: 'Installation', slot: 'Morning', reference: first.quoteNumber },
      ],
    });

    const url = `/repairs/${repair.id}/schedule`;
    const visit = { installerId: who, date: '2027-06-01T00:00:00' };
    const added = call(demo, 'POST', url, visit); // fits around two half days
    expect(added.status).toBe(200);
    const { id } = added.body as { id: number };
    expect(plan(second, 'FullDay', true).status).toBe(200);
    expect(call(demo, 'POST', url, visit).status).toBe(409);
    expect(call(demo, 'PUT', `${url}/${id}`, { ...visit, notes: 'AM' }).body).toMatchObject({
      id,
      notes: 'AM',
    });
    expect(call(demo, 'DELETE', `${url}/${id}`).status).toBe(204);
    expect(call(demo, 'DELETE', `${url}/${id}`).status).toBe(404);
  });

  it('reserves time without a job, which then stands in the way of one', () => {
    const demo = api();
    const who = 988;
    const course = {
      notes: ' Course ',
      date: '2027-06-15T00:00:00',
      slot: 'FullDay',
      halfDays: 4,
      installerIds: [who],
    };
    expect(call(demo, 'POST', '/appointments/blocks', { ...course, notes: ' ' }).status).toBe(400);
    expect(call(demo, 'POST', '/appointments/blocks', { ...course, installerIds: [] }).status).toBe(
      400,
    );
    const block = call(demo, 'POST', '/appointments/blocks', course).body as Appointment;
    expect(block).toMatchObject({ type: 'Block', notes: 'Course', jobId: null, halfDays: 4 });
    const on = (date: string) =>
      get<Appointment[]>(demo, `/appointments?from=${date}&to=${date}`).some(
        (a) => a.id === block.id,
      );
    expect(['2027-06-14', '2027-06-15', '2027-06-16', '2027-06-17'].map(on)).toEqual([
      false,
      true,
      true,
      false,
    ]);

    const job = { date: '2027-06-16T00:00:00', slot: 'Morning', installerIds: [who] };
    expect(call(demo, 'PATCH', `/appointments/${PLANNED[0].id}/schedule`, job).body).toMatchObject({
      conflicts: [{ kind: 'Block', reference: 'Course', clientName: null }],
    });

    const moved = call(demo, 'PATCH', `/appointments/${block.id}/schedule`, {
      ...job,
      rowVersion: block.rowVersion,
    }).body as Appointment;
    expect(moved).toMatchObject({ slot: 'FullDay', halfDays: 4, notes: 'Course' });
    const url = `/appointments/blocks/${block.id}`;
    expect(call(demo, 'PUT', url, { ...course, rowVersion: 'old' }).status).toBe(409);
    expect(
      call(demo, 'PUT', url, { ...course, halfDays: null, rowVersion: moved.rowVersion }).body,
    ).toMatchObject({ halfDays: null });
    expect(call(demo, 'DELETE', url).status).toBe(204);
    expect(call(demo, 'DELETE', url).status).toBe(404);
  });

  it('has the holidays of every year on their own dates, whenever it is opened', () => {
    const demo = api(new Date('2030-08-05T09:00:00Z'));
    const names = (from: string, to: string) =>
      get<DayOff[]>(demo, `/days-off/calendar?from=${from}T00:00:00&to=${to}T00:00:00`)
        .filter((d) => d.everyYear)
        .map((d) => [d.name, d.firstDay]);
    expect(names('2030-08-14', '2030-08-20')).toEqual([['Ferragosto', '2030-08-15T00:00:00Z']]);
    expect(names('2030-12-26', '2031-01-03')).toEqual([
      ['Capodanno', '2031-01-01T00:00:00Z'],
      ['Santo Stefano', '2030-12-26T00:00:00Z'],
    ]);
    expect(names('2019-12-20', '2020-01-10')).toEqual([]);
    const upcoming = get<PagedResult<DayOff>>(demo, '/days-off?from=2030-08-05&size=100').items;
    expect(upcoming.every((d) => d.everyYear || d.lastDay >= '2030-08-05')).toBe(true);
  });

  it('asks before planning on a day off, and before giving leave to someone booked', () => {
    const demo = api();
    const who = 986;
    const day = '2027-06-21T00:00:00';
    const plan = (date: string, installerIds: number[]) =>
      call(demo, 'PATCH', `/appointments/${PLANNED[0].id}/schedule`, {
        date,
        slot: 'Morning',
        installerIds,
      });
    expect(
      call(demo, 'POST', '/days-off', { installerId: null, name: ' ', firstDay: day }).status,
    ).toBe(400);
    expect(
      call(demo, 'POST', '/days-off', {
        installerId: who,
        name: null,
        firstDay: day,
        lastDay: '2027-06-01T00:00:00',
      }).status,
    ).toBe(400);
    const closed = call(demo, 'POST', '/days-off', {
      installerId: null,
      name: 'Stocktaking',
      firstDay: day,
      slot: 'Morning',
    }).body as DayOff;
    expect(plan(day, []).body).toMatchObject({
      conflicts: [{ kind: 'Holiday', reference: 'Stocktaking', installerId: null }],
    });
    expect(call(demo, 'DELETE', `/days-off/${closed.id}`).status).toBe(204);
    expect(plan(day, [who]).status).toBe(200);

    const leave = {
      installerId: who,
      name: null,
      firstDay: '2027-06-18T00:00:00',
      lastDay: '2027-06-22T00:00:00',
    };
    expect(call(demo, 'POST', '/days-off', leave).body).toMatchObject({
      conflicts: [{ kind: 'Installation', installerId: who }],
    });
    const given = call(demo, 'POST', '/days-off', { ...leave, acceptConflicts: true })
      .body as DayOff;
    expect(plan('2027-06-22T00:00:00', [who]).body).toMatchObject({
      conflicts: [{ kind: 'Leave', installerId: who, halfDays: 10 }],
    });
    expect(plan('2027-06-22T00:00:00', []).status).toBe(200);
    expect(
      call(demo, 'PUT', `/days-off/${given.id}`, { ...leave, lastDay: null }).body,
    ).toMatchObject({ id: given.id, lastDay: leave.firstDay });
  });

  it('says how far a job is: not done, it is to plan again and its crew is free', () => {
    const demo = api();
    const who = 989;
    const [other] = PLANNED;
    const plan = { date: '2027-06-22T00:00:00', slot: 'Morning', installerIds: [who] };
    const move = (one: number, over = {}) =>
      call(demo, 'PATCH', `/appointments/${one}/schedule`, { ...plan, ...over });
    const say = (status: string, over = {}) =>
      call(demo, 'PATCH', `/appointments/${id}/status`, { status, ...over });
    const jobs = () =>
      get<PagedResult<UnscheduledJob>>(demo, '/appointments/unscheduled?type=Installation&size=100')
        .items;
    const [job] = jobs();
    const estimate = () =>
      get<InstallationEstimate>(demo, `/quotes/${job.jobId}/installation-estimate`);
    expect(estimate().halfDays).toBe(job.estimatedHalfDays);
    expect(estimate().hours).toBeGreaterThan(0);
    const toPlan = () => jobs().some((j) => j.jobId === job.jobId);
    const { id } = call(demo, 'POST', '/appointments', {
      ...plan,
      type: job.type,
      jobId: job.jobId,
    }).body as Appointment;
    expect(say('EnRoute').body).toMatchObject({ status: 'EnRoute', statusReason: null });
    // Another day: nobody is on the way any more.
    expect(move(id, { date: '2027-06-23T00:00:00' }).body).toMatchObject({
      status: 'Planned',
      statusAt: null,
    });
    expect(move(id).status).toBe(200);

    expect(say('NotDone', { reason: ' ' }).status).toBe(400);
    expect(toPlan()).toBe(false);
    expect(say('NotDone', { reason: ' Rain ' }).body).toMatchObject({
      status: 'NotDone',
      statusReason: 'Rain',
    });
    expect(toPlan()).toBe(true);
    expect(move(id, { slot: 'Afternoon' }).status).toBe(400);
    expect(
      get<PagedResult<{ id: number }>>(
        demo,
        `/installations?status=NotDone&quoteId=${job.jobId}`,
      ).items.map((x) => x.id),
    ).toEqual([id]);

    expect(move(other.id).status).toBe(200);
    expect(say('Planned').body).toMatchObject({
      conflicts: [{ installerId: who, reference: other.quoteNumber }],
    });
    expect(say('Planned', { acceptConflicts: true }).body).toMatchObject({
      status: 'Planned',
      statusReason: null,
    });
    expect(say('Done', { rowVersion: 'old' }).status).toBe(409);
  });

  it('has today on the dashboard, what is still to do first', () => {
    const demo = api();
    const { today } = get<Dashboard>(demo, '/dashboard');
    const jobs = today.items.filter((a) => a.type !== 'Block');
    expect(jobs.length).toBeGreaterThan(1);
    expect(today.total).toBeGreaterThanOrEqual(jobs.length);
    const [first] = jobs;
    expect(call(demo, 'PATCH', `/appointments/${first.id}/status`, { status: 'Done' }).status).toBe(
      200,
    );
    const after = get<Dashboard>(demo, '/dashboard').today;
    expect(after).toMatchObject({
      total: today.total,
      done: today.done + 1,
      notDone: today.notDone,
    });
    expect(after.items.map((a) => a.id).indexOf(first.id)).toBeGreaterThan(0);
  });

  it('lists the F-Gas register and adds it up by gas', () => {
    const demo = api();
    const url = '/fgas-records/register';
    const all = get<PagedResult<FGasRegisterItem>>(demo, url);
    const totals = get<FGasTotal[]>(demo, `${url}/totals?gasType=R290`);

    expect(all.total).toBe(data.fgasRecords.length);
    expect(all.items[0]).toMatchObject({
      clientName: expect.stringMatching(/./),
      reference: expect.stringMatching(/^(#\d+|\d+\/\d.*)$/),
    });
    expect(totals.length).toBeGreaterThan(1);
    expect(totals.reduce((sum, t) => sum + t.records, 0)).toBe(all.total);
    const gas = totals[0];
    expect(
      get<PagedResult<FGasRegisterItem>>(demo, `${url}?gasType=${gas.gasType.toLowerCase()}`).total,
    ).toBe(gas.records);
  });

  it('voids an F-Gas record instead of deleting it', () => {
    const demo = api();
    const totals = () =>
      get<FGasTotal[]>(demo, '/fgas-records/register/totals').reduce(
        (sum, t) => sum + t.records,
        0,
      );
    const before = totals();
    const record = data.fgasRecords.find((f) => f.repairId)!;

    const { body } = call(demo, 'POST', `/fgas-records/${record.id}/void`, { reason: 'Wrong gas' });

    expect(body).toMatchObject({ id: record.id, void: { reason: 'Wrong gas' } });
    expect(call(demo, 'POST', `/fgas-records/${record.id}/void`, { reason: 'Again' }).status).toBe(
      409,
    );
    expect(totals()).toBe(before - 1);
    expect(get<PagedResult<FGasRegisterItem>>(demo, '/fgas-records/register').total).toBe(before);
    expect(
      get<PagedResult<FGasRegisterItem>>(demo, '/fgas-records/register?voided=true').items.map(
        (f) => f.id,
      ),
    ).toEqual([record.id]);
    expect(call(demo, 'DELETE', `/repairs/${record.repairId}`).status).toBe(400);
  });

  it('records what was done with the certificates valid that day, and counts gas taken out apart', () => {
    const demo = api();
    const quoteId = data.quotes[0].id;
    const technicians = get<PagedResult<{ id: number; fGasCertificateNumber: string | null }>>(
      demo,
      '/admin/installers?size=100',
    ).items;
    const certified = data.fgasRecords.find((f) => f.signature?.technicianCertificate)!.signature!;
    const total = () =>
      get<FGasTotal[]>(demo, '/fgas-records/register/totals').find((t) => t.gasType === 'R32')!;
    const before = total();
    const post = (extra: object) =>
      call(demo, 'POST', '/fgas-records', {
        quoteId,
        gasType: 'R32',
        type: 'Recovery',
        kilogramsOfGas: 2,
        hasExtraCharge: false,
        technicianId: certified.technicianId,
        ...extra,
      });

    expect(
      technicians.some((t) => t.fGasCertificateNumber === certified.technicianCertificate),
    ).toBe(true);
    expect(post({}).body).toMatchObject({ co2EquivalentTonnes: 1.35, signature: certified });
    expect(total().kilograms).toBe(before.kilograms);
    expect(total().recoveredKilograms).toBeCloseTo(before.recoveredKilograms + 2);
    expect(post({ gasType: 'R999' }).status).toBe(400);

    expect(
      call(demo, 'POST', '/platform/lookups/refrigerants', { code: 'r-999', label: 'R999', gwp: 1 })
        .status,
    ).toBe(200);
    expect(post({ gasType: 'R999' }).status).toBe(200);
  });

  it('keeps each visit to itself', () => {
    const repair = data.repairs.find((r) => !data.fgasRecords.some((f) => f.repairId === r.id))!;
    expect(call(api(), 'DELETE', `/repairs/${repair.id}`).status).toBe(204);
    expect(call(api(), 'GET', `/repairs/${repair.id}`).status).toBe(200);
  });

  it("keeps to the outdoor unit's matrix, and changes it", () => {
    const demo = api();
    const [listed] = get<UnitMatrixListItem[]>(demo, '/admin/unit-matrices');
    const url = `/lookups/products/${listed.productId}/matrix`;
    const { indoorUnits, combinations } = get<UnitMatrix>(demo, url);
    expect([indoorUnits.length, combinations.length]).toEqual([
      listed.indoorUnits,
      listed.combinations,
    ]);
    const [first] = indoorUnits;
    const stranger = get<Product[]>(demo, '/lookups/products?category=Indoor&limit=200').find(
      (p) => !indoorUnits.some((u) => u.productId === p.id),
    )!;
    expect(
      get<Product[]>(
        demo,
        `/lookups/products?category=Indoor&within=${first.productId}&within=${listed.productId}`,
      ).map((p) => p.id),
    ).toEqual([first.productId]);

    const draft = get<QuoteDetail>(
      demo,
      `/quotes/${data.quotes.find((q) => q.currentStatus === 'Draft')!.id}`,
    );
    const save = (productId: number) =>
      call(demo, 'PUT', `/quotes/${draft.id}`, {
        ...upsertOf(draft),
        products: [
          { productId: listed.productId, role: 'ExternalUnit', quantity: 1 },
          { productId, role: 'InternalUnit', quantity: 1 },
        ],
      });
    expect(save(stranger.id)).toMatchObject({
      status: 400,
      body: { detail: expect.stringContaining('does not take these indoor units') },
    });

    const put = {
      maxIndoorUnits: 1,
      source: 'Mine',
      indoorUnits: [{ productId: stranger.id, size: '25' }],
      combinations: [],
    };
    expect(call(demo, 'PUT', `/admin/unit-matrices/${listed.productId}`, put).status).toBe(200);
    expect(save(stranger.id).status).toBe(200);
    expect(save(first.productId).status).toBe(400);
    expect(
      get<UnitMatrixListItem[]>(demo, '/admin/unit-matrices').find(
        (m) => m.productId === listed.productId,
      ),
    ).toMatchObject({ source: 'Mine', indoorUnits: 1 });

    expect(call(demo, 'DELETE', `/admin/unit-matrices/${listed.productId}`).status).toBe(204);
    expect(get<UnitMatrix>(demo, url).indoorUnits).toEqual([]);
    expect(save(first.productId).status).toBe(200);
  });

  it('says what needs the real API', () => {
    const demo = api();
    for (const [method, url] of [
      ['POST', `/quotes/${data.quotes[0].id}/pdf`],
      ['GET', `/repairs/${data.repairs[0].id}/pdf-url`],
      ['POST', '/branding/assets/logo'],
    ]) {
      expect(call(demo, method, url)).toEqual({
        status: 400,
        body: expect.objectContaining({ detail: NOT_IN_DEMO }),
      });
    }
  });
});
