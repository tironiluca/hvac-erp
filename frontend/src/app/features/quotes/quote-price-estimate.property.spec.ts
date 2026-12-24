import * as fc from 'fast-check';
import { fromLocalDateIso, toLocalDateIso } from '../../core/utils/date.util';
import { DiscountTier } from '../../core/models/lookup.model';
import { anIncentiveScheme } from '../../testing/api-fixtures';
import {
  applyDiscountLadder,
  invoiceDiscountRate,
  invoiceDiscountTotal,
} from './quote-price-estimate';

// Rules that hold for any price, checked with random ones. The worked examples that mirror the server
// are in quote-price-estimate.spec.ts; fast-check prints the failing case and its seed.
const cents = (max: number) => fc.integer({ min: 0, max: max * 100 }).map((value) => value / 100);

describe('discount ladder, for any price and tiers', () => {
  const tiers = fc
    .array(cents(100), { maxLength: 5 })
    .map((percentages) =>
      percentages.map((percentage, i) => ({ tierOrder: i + 1, percentage }) as DiscountTier),
    );

  it('stays between nothing and the list price', () => {
    fc.assert(
      fc.property(cents(100_000), tiers, (list, ladder) => {
        const net = applyDiscountLadder(list, ladder);
        expect(net).toBeGreaterThanOrEqual(0);
        expect(net).toBeLessThanOrEqual(list);
      }),
    );
  });

  it('does not depend on the order the tiers arrive in', () => {
    fc.assert(
      fc.property(cents(100_000), tiers, (list, ladder) => {
        expect(applyDiscountLadder(list, [...ladder].reverse())).toBe(
          applyDiscountLadder(list, ladder),
        );
      }),
    );
  });
});

describe('invoice discount, for any basis and scheme', () => {
  it('ends on a rounding step, above the grossed-up basis by at most one step', () => {
    const rate = fc.integer({ min: 100, max: 200 }).map((value) => value / 100);
    fc.assert(
      fc.property(
        cents(100_000),
        rate,
        rate,
        cents(50_000),
        fc.constantFrom(0.01, 0.5, 1, 5, 10, 100),
        (basis, below, above, threshold, step) => {
          const scheme = anIncentiveScheme({
            threshold,
            rateBelowThreshold: below,
            rateAboveThreshold: above,
            roundingStep: step,
          });
          const total = invoiceDiscountTotal(scheme, basis);
          const steps = total / step;
          expect(Math.abs(steps - Math.round(steps))).toBeLessThan(1e-6);
          const raised = total - basis * invoiceDiscountRate(scheme, basis);
          expect(raised).toBeGreaterThan(0);
          expect(raised).toBeLessThanOrEqual(step + 1e-6);
        },
      ),
    );
  });
});

describe('calendar days', () => {
  it('come back as they were sent', () => {
    const day = fc.date({
      min: new Date(1950, 0, 1),
      max: new Date(2150, 0, 1),
      noInvalidDate: true,
    });
    fc.assert(
      fc.property(day, (date) => {
        const iso = toLocalDateIso(date);
        expect(toLocalDateIso(fromLocalDateIso(iso)!)).toBe(iso);
      }),
    );
  });
});
