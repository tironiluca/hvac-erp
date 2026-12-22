import { DuctedUnit, QuoteDetail } from '../../../core/models/quote.model';

/** A text to translate, or one that is data (a unit's model, an extra's label). */
export type ComparisonLabel = { key: string; params?: Record<string, unknown> } | { text: string };

/** One quote's side of a row; `null` where the quote does not have it. */
export type ComparisonValue =
  | { kind: 'text'; text: string }
  | { kind: 'key'; key: string }
  | { kind: 'number'; value: number }
  | { kind: 'money'; amount: number }
  | { kind: 'line'; name?: string; quantity: number; unitPrice: number }
  | { kind: 'outlet'; systemType: string; ventCount: number };

export interface ComparisonRow {
  label: ComparisonLabel;
  left: ComparisonValue | null;
  right: ComparisonValue | null;
  changed: boolean;
  /** Right minus left, for an amount that both sides have and that changed. */
  delta?: number;
}

export interface ComparisonSection {
  title: string;
  rows: ComparisonRow[];
}

const money = (amount: number | null | undefined): ComparisonValue | null =>
  amount == null ? null : { kind: 'money', amount };
const text = (value: string | null | undefined): ComparisonValue | null =>
  value?.trim() ? { kind: 'text', text: value.trim() } : null;
const count = (value: number | undefined): ComparisonValue | null =>
  value ? { kind: 'number', value } : null;

function row(
  label: ComparisonLabel,
  left: ComparisonValue | null,
  right: ComparisonValue | null,
): ComparisonRow {
  const changed = JSON.stringify(left) !== JSON.stringify(right);
  return changed && left?.kind === 'money' && right?.kind === 'money'
    ? { label, left, right, changed, delta: Math.round((right.amount - left.amount) * 100) / 100 }
    : { label, left, right, changed };
}

/**
 * Pairs the lines of the two quotes that share a key, in the left quote's order with the right-only
 * ones after. A key that repeats is paired in order: first with first, second with second.
 */
function pair<T>(
  left: readonly T[],
  right: readonly T[],
  key: (line: T) => string | number,
): [T | undefined, T | undefined][] {
  const rest = [...right];
  const pairs = left.map<[T | undefined, T | undefined]>((line) => {
    const at = rest.findIndex((other) => key(other) === key(line));
    return [line, at < 0 ? undefined : rest.splice(at, 1)[0]];
  });
  return [...pairs, ...rest.map<[undefined, T]>((line) => [undefined, line])];
}

/** The rows of lines priced per unit (indoor units, services, extras). */
function lineRows<T>(
  left: readonly T[],
  right: readonly T[],
  key: (line: T) => string | number,
  name: (line: T) => string,
  price: (line: T) => { quantity: number; unitPrice: number },
): ComparisonRow[] {
  const value = (line: T | undefined): ComparisonValue | null =>
    line ? { kind: 'line', ...price(line) } : null;
  return pair(left, right, key).map(([l, r]) => row({ text: name((l ?? r)!) }, value(l), value(r)));
}

function totals(left: QuoteDetail, right: QuoteDetail): ComparisonRow[] {
  const amount = (key: string, of: (q: QuoteDetail) => number) =>
    row({ key }, money(of(left)), money(of(right)));
  return [
    amount('quotes.machinesPrice', (q) => q.machinesPrice),
    amount('quotes.installationPrice', (q) => q.installationPrice),
    amount('quotes.manualDiscount', (q) => q.manualDiscount),
    row(
      { key: 'quotes.vat' },
      { kind: 'key', key: 'quotes.vatOptions.' + left.vat },
      { kind: 'key', key: 'quotes.vatOptions.' + right.vat },
    ),
    amount('quotes.finalPrice', (q) => q.finalPrice),
  ];
}

function units(left: QuoteDetail, right: QuoteDetail): ComparisonRow[] {
  const net = (p: QuoteDetail['products'][number]) => ({
    quantity: p.quantity,
    unitPrice: p.discountedPrice,
  });
  const name = (p: QuoteDetail['products'][number]) => `${p.brand} ${p.model}`.trim();
  const outdoor = (q: QuoteDetail) => q.products.find((p) => p.role === 'ExternalUnit');
  const indoor = (q: QuoteDetail) => q.products.filter((p) => p.role === 'InternalUnit');
  // One outdoor unit per quote: its row compares the models, not two half-empty rows.
  const outdoorValue = (q: QuoteDetail): ComparisonValue | null => {
    const unit = outdoor(q);
    return unit ? { kind: 'line', name: name(unit), ...net(unit) } : null;
  };
  return [
    row({ key: 'quotes.externalUnit' }, outdoorValue(left), outdoorValue(right)),
    ...lineRows(indoor(left), indoor(right), (p) => p.productId, name, net),
  ];
}

function ductedSystem(
  left: DuctedUnit | undefined,
  right: DuctedUnit | undefined,
): ComparisonRow[] {
  const quantity = (key: string, of: (d: DuctedUnit) => number) =>
    row({ key }, count(left && of(left)), count(right && of(right)));
  const outlet = (o: DuctedUnit['outlets'][number] | undefined): ComparisonValue | null =>
    o ? { kind: 'outlet', systemType: o.systemType, ventCount: o.ventCount } : null;
  const leftOutlets = left?.outlets ?? [];
  const rightOutlets = right?.outlets ?? [];
  return [
    ...Array.from({ length: Math.max(leftOutlets.length, rightOutlets.length) }, (_, i) =>
      row(
        { key: 'quotes.compare.outlet', params: { position: i + 1 } },
        outlet(leftOutlets[i]),
        outlet(rightOutlets[i]),
      ),
    ),
    quantity('quotes.ducted.plenumQuantity', (d) => d.plenumQuantity),
    quantity('quotes.ducted.cloudQuantity', (d) => d.cloudQuantity),
    quantity('quotes.ducted.flexibleHoseQuantity', (d) =>
      d.hasFlexibleHose ? d.flexibleHoseQuantity : 0,
    ),
    quantity('quotes.ducted.rigidHoseQuantity', (d) => (d.hasRigidHose ? d.rigidHoseQuantity : 0)),
    quantity('quotes.ducted.remoteQuantity', (d) => d.remoteQuantity),
  ].filter((r) => r.left || r.right);
}

function incentives(left: QuoteDetail, right: QuoteDetail): ComparisonRow[] {
  // An invoice discount compares by what the customer pays with it, the rest by their amount.
  const amount = (i: QuoteDetail['incentives'][number] | undefined) =>
    i ? money((i.kind === 'InvoiceDiscount' ? i.customerAmount : i.amount) ?? 0) : null;
  return pair(left.incentives, right.incentives, (i) => i.incentiveSchemeId).map(([l, r]) => {
    const { kind, label } = (l ?? r)!;
    return row(
      kind === 'InvoiceDiscount'
        ? { key: 'quotes.compare.invoiceDiscount', params: { label } }
        : { text: label },
      amount(l),
      amount(r),
    );
  });
}

function site(left: QuoteDetail, right: QuoteDetail): ComparisonRow[] {
  const both = (key: string, of: (q: QuoteDetail) => ComparisonValue | null) =>
    row({ key }, of(left), of(right));
  const drawn = (q: QuoteDetail): ComparisonValue | null =>
    q.floorPlanSketch ? { kind: 'key', key: 'quotes.compare.drawn' } : null;
  return [
    both('quotes.operator', (q) => text(q.operatorName)),
    both('quotes.department', (q) => ({ kind: 'key', key: 'quotes.departments.' + q.department })),
    both('quotes.predisposed', (q) => ({
      kind: 'key',
      key: q.predisposed ? 'quotes.compare.yes' : 'quotes.compare.no',
    })),
    both('quotes.installationAddress', (q) => text(q.installationAddress)),
    both('quotes.installationCity', (q) => text(q.installationCity)),
    both('quotes.installationPositionNotes', (q) => text(q.installationPositionNotes)),
    // The drawings themselves are not laid side by side: the row says whether they differ.
    {
      ...both('quotes.steps.floorPlan', drawn),
      changed:
        JSON.stringify(left.floorPlanSketch ?? null) !==
        JSON.stringify(right.floorPlanSketch ?? null),
    },
  ].filter((r) => r.left || r.right);
}

/** The content and the prices of two quotes side by side, in the order of the quote form's steps. */
export function compareQuotes(left: QuoteDetail, right: QuoteDetail): ComparisonSection[] {
  const systems = Math.max(left.ductedUnits.length, right.ductedUnits.length);
  return [
    { title: 'quotes.finalPricing', rows: totals(left, right) },
    { title: 'quotes.compare.units', rows: units(left, right) },
    ...Array.from({ length: systems }, (_, i) => ({
      title: 'quotes.steps.ductedUnits',
      rows: ductedSystem(left.ductedUnits[i], right.ductedUnits[i]),
    })),
    {
      title: 'quotes.serviceItems',
      rows: lineRows(
        left.serviceItems,
        right.serviceItems,
        (s) => s.serviceItemId,
        (s) => s.serviceItemName,
        ({ quantity, unitPrice }) => ({ quantity, unitPrice }),
      ),
    },
    {
      title: 'quotes.compare.extras',
      rows: lineRows(
        left.extras,
        right.extras,
        (e) => e.extraTypeId,
        (e) => e.extraTypeLabel,
        ({ quantity, unitPrice }) => ({ quantity, unitPrice }),
      ),
    },
    { title: 'quotes.incentives', rows: incentives(left, right) },
    { title: 'quotes.compare.site', rows: site(left, right) },
  ].filter((section) => section.rows.length > 0);
}

/** The sections with only the rows that differ. */
export function onlyDifferences(sections: readonly ComparisonSection[]): ComparisonSection[] {
  return sections
    .map((s) => ({ ...s, rows: s.rows.filter((r) => r.changed) }))
    .filter((s) => s.rows.length > 0);
}
