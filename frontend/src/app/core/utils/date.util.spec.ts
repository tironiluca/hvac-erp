import { fromLocalDateIso, localDayStart, toLocalDateIso, toLocalDateTimeIso } from './date.util';

describe('toLocalDateTimeIso', () => {
  it('serializes the local calendar date at midnight, with no offset', () => {
    expect(toLocalDateTimeIso(new Date(2026, 2, 7))).toBe('2026-03-07T00:00:00');
  });

  it('ignores the time of day and keeps the local date even when UTC is a different day', () => {
    // 00:30 local is still the 1st locally, whatever the runner's UTC offset — toISOString() would not be.
    expect(toLocalDateTimeIso(new Date(2026, 0, 1, 0, 30))).toBe('2026-01-01T00:00:00');
    expect(toLocalDateTimeIso(new Date(2026, 11, 31, 23, 59))).toBe('2026-12-31T00:00:00');
  });

  it('zero-pads month and day', () => {
    expect(toLocalDateTimeIso(new Date(2027, 8, 4))).toBe('2027-09-04T00:00:00');
  });
});

describe('toLocalDateIso / fromLocalDateIso', () => {
  it('round-trips a local calendar day without a UTC shift', () => {
    expect(toLocalDateIso(new Date(2026, 0, 1, 0, 30))).toBe('2026-01-01');
    expect(fromLocalDateIso('2026-12-31')).toEqual(new Date(2026, 11, 31));
  });

  it('reads nothing from an absent or malformed day', () => {
    expect(fromLocalDateIso(null)).toBeNull();
    expect(fromLocalDateIso('31/12/2026')).toBeNull();
  });
});

describe('localDayStart', () => {
  it('is the moment the local day begins, across months and years', () => {
    expect(localDayStart('2026-12-31')).toBe(new Date(2026, 11, 31).toISOString());
    expect(localDayStart('2026-12-31', 1)).toBe(new Date(2027, 0, 1).toISOString());
    expect(localDayStart('soon')).toBeUndefined();
  });
});
