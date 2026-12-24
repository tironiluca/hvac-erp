import { monthKey, rate, salesRows, validSalesRange } from './sales-report';

describe('period sales report', () => {
  it('does not present a zero denominator as a conversion rate', () => {
    expect(rate(0, 0)).toBeNull();
    expect(rate(1, 4)).toBe(0.25);
    expect(monthKey(2027, 1)).toBe('2027-01');
  });

  it('validates inclusive dates and leap days', () => {
    expect(validSalesRange('2024-02-29', '2024-02-29')).toBe(true);
    expect(validSalesRange('2024-01-01', '2024-12-31')).toBe(true);
    expect(validSalesRange('2024-01-01', '2025-01-01')).toBe(false);
    expect(validSalesRange('2026-02-30', '2026-03-01')).toBe(false);
    expect(validSalesRange('2026-01-02', '2026-01-01')).toBe(false);
  });

  it('exports separate cohort conversions and purchases', () => {
    const rows = salesRows(
      {
        from: '2026-12-01',
        to: '2026-12-31',
        issuedCount: 4,
        issuedValue: 400,
        cohortConfirmedCount: 1,
        cohortConfirmedValue: 100,
        purchaseCount: 2,
        purchaseValue: 600,
        purchaseUnitsValue: 450,
        purchaseInstallationValue: 150,
        weeks: [{ monday: '2026-11-30', issuedCount: 4, purchaseCount: 2 }],
        months: [
          {
            year: 2026,
            month: 12,
            issuedCount: 4,
            issuedValue: 400,
            confirmedCount: 1,
            confirmedValue: 100,
          },
        ],
        cycle: {
          closedCount: 0,
          medianDays: null,
          closedWithin7Days: 0,
          closedWithin30Days: 0,
          averageRemakes: null,
          recalledCount: 2,
          recalledConfirmedCount: 1,
          open: [
            { fromDays: 0, toDays: 7, count: 3, value: 300 },
            { fromDays: 91, toDays: null, count: 1, value: 50 },
          ],
        },
      },
      (key) => key,
    );
    expect(rows).toContainEqual([
      'statistics.countConversionPercent',
      '2026-12-01 – 2026-12-31',
      25,
    ]);
    expect(rows).toContainEqual(['statistics.purchases', '2026-12-01 – 2026-12-31', 2]);
    expect(rows).toContainEqual(['statistics.averageOrder', '2026-12-01 – 2026-12-31', 300]);
    expect(rows).toContainEqual(['statistics.weeks.purchases', '2026-11-30', 2]);
    expect(rows).toContainEqual(['statistics.cycle.medianDays', '2026-12-01 – 2026-12-31', '']);
    expect(rows).toContainEqual(['statistics.cycle.openCount', '0–7', 3]);
    expect(rows).toContainEqual(['statistics.cycle.openValue', '91+', 50]);
  });
});
