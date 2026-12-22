import { QuoteDetail } from '../../../core/models/quote.model';
import { compareQuotes, ComparisonRow, onlyDifferences } from './quote-comparison';

function quote(overrides: Partial<QuoteDetail> = {}): QuoteDetail {
  return {
    id: 1,
    number: 12,
    version: 1,
    revision: 0,
    clientId: 9,
    clientName: 'Sample',
    department: 'Store',
    createdAt: '2026-01-01T00:00:00Z',
    currentStatus: 'Draft',
    surveyDone: false,
    recalled: false,
    confirmed: false,
    predisposed: true,
    vat: 'Standard22',
    manualDiscount: 0,
    machinesPrice: 1000,
    installationPrice: 200,
    rounding: 0,
    finalPrice: 1500.1,
    incentives: [],
    hasPdf: false,
    products: [
      {
        id: 1,
        productId: 1,
        brand: 'Daikin',
        model: 'EXT',
        role: 'ExternalUnit',
        quantity: 1,
        price: 1000,
        discountedPrice: 900,
      },
      {
        id: 2,
        productId: 2,
        brand: 'Daikin',
        model: 'INT',
        role: 'InternalUnit',
        quantity: 2,
        price: 300,
        discountedPrice: 280,
      },
    ],
    ductedUnits: [],
    serviceItems: [
      { id: 1, serviceItemId: 5, serviceItemName: 'Labour', quantity: 3, unitPrice: 40 },
    ],
    extras: [],
    statusEvents: [],
    followUps: [],
    attachments: [],
    ...overrides,
  } as QuoteDetail;
}

const label = (r: ComparisonRow) => ('key' in r.label ? r.label.key : r.label.text);
const changes = (left: QuoteDetail, right: QuoteDetail) =>
  onlyDifferences(compareQuotes(left, right)).flatMap((s) =>
    s.rows.map((r) => [s.title, label(r)]),
  );

describe('compareQuotes', () => {
  it('finds nothing between a quote and its fresh copy, whose ids, dates and status differ', () => {
    const copy = quote({
      id: 2,
      revision: 1,
      createdAt: '2026-06-01T00:00:00Z',
      currentStatus: 'Confirmed',
    });
    copy.products = copy.products.map((p) => ({ ...p, id: p.id + 50 }));
    copy.serviceItems = copy.serviceItems.map((s) => ({ ...s, id: 99 }));

    expect(changes(quote(), copy)).toEqual([]);
  });

  it('gives the difference of an amount, in cents', () => {
    const [totals] = onlyDifferences(compareQuotes(quote(), quote({ finalPrice: 1400.3 })));

    expect(totals.rows).toHaveLength(1);
    expect(totals.rows[0]).toMatchObject({ label: { key: 'quotes.finalPrice' }, delta: -99.8 });
  });

  it('compares the outdoor units in one row, and pairs the other lines by what they are', () => {
    const [outdoor, indoor] = quote().products;
    const right = quote({
      products: [
        { ...outdoor, productId: 7, model: 'EXT-XL', discountedPrice: 1100 },
        { ...indoor, productId: 8, model: 'INT-B', quantity: 1 },
        { ...indoor, quantity: 1 },
      ],
      serviceItems: [],
    });

    const sections = onlyDifferences(compareQuotes(quote(), right));

    const units = sections.find((s) => s.title === 'quotes.compare.units')!.rows;
    expect(units.map(label)).toEqual(['quotes.externalUnit', 'Daikin INT', 'Daikin INT-B']);
    expect(units[0].left).toMatchObject({ name: 'Daikin EXT', unitPrice: 900 });
    expect(units[0].right).toMatchObject({ name: 'Daikin EXT-XL', unitPrice: 1100 });
    expect(units[1]).toMatchObject({ left: { quantity: 2 }, right: { quantity: 1 } });
    expect(units[2].left).toBeNull();
    expect(sections.find((s) => s.title === 'quotes.serviceItems')!.rows[0].right).toBeNull();
  });

  it('pairs repeated lines in order', () => {
    const line = quote().serviceItems[0];
    const twice = quote({ serviceItems: [line, { ...line, quantity: 1 }] });

    const rows = compareQuotes(twice, quote()).find((s) => s.title === 'quotes.serviceItems')!.rows;

    expect(rows.map((r) => r.changed)).toEqual([false, true]);
    expect(rows[1].right).toBeNull();
  });

  it('compares ducted systems outlet by outlet, leaving out what neither has', () => {
    const system = {
      id: 1,
      cloudQuantity: 0,
      plenumQuantity: 1,
      hasFlexibleHose: false,
      flexibleHoseQuantity: 4,
      hasRigidHose: false,
      rigidHoseQuantity: 0,
      remoteQuantity: 0,
      outlets: [{ id: 1, position: 1, systemType: 'Standard' as const, ventCount: 2 }],
    };
    const more = {
      ...system,
      hasFlexibleHose: true,
      outlets: [
        ...system.outlets,
        { id: 2, position: 2, systemType: 'Airzone' as const, ventCount: 3 },
      ],
    };

    const rows = compareQuotes(
      quote({ ductedUnits: [system] }),
      quote({ ductedUnits: [more] }),
    ).find((s) => s.title === 'quotes.steps.ductedUnits')!.rows;

    expect(rows.map((r) => [label(r), r.changed])).toEqual([
      ['quotes.compare.outlet', false],
      ['quotes.compare.outlet', true],
      ['quotes.ducted.plenumQuantity', false],
      ['quotes.ducted.flexibleHoseQuantity', true],
    ]);
  });

  it('compares an invoice discount by what the customer pays, and tells apart two drawings', () => {
    const discount = {
      incentiveSchemeId: 3,
      code: 'D',
      label: 'Discount',
      kind: 'InvoiceDiscount' as const,
      mode: null,
      value: null,
      amount: 3000,
      customerAmount: 1500,
      requiresConfirmation: true,
      confirmed: true,
    };
    const sketch = (width: number) =>
      ({ version: 1, width, height: 10, sheets: [] }) as unknown as QuoteDetail['floorPlanSketch'];
    const left = quote({ incentives: [discount], floorPlanSketch: sketch(10) });
    const right = quote({
      incentives: [{ ...discount, customerAmount: 1450, confirmed: false }],
      floorPlanSketch: sketch(20),
    });

    const sections = onlyDifferences(compareQuotes(left, right));

    expect(sections[0].rows[0]).toMatchObject({
      delta: -50,
      label: { params: { label: 'Discount' } },
    });
    expect(sections[1].rows.map(label)).toEqual(['quotes.steps.floorPlan']);
  });
});
