/**
 * Serializes a `Date` picked from a date-only control (e.g. a Material datepicker) using its
 * local calendar date, not `Date.prototype.toISOString()` — which converts to UTC and silently
 * shifts the date backward by a day for any positive UTC offset (e.g. CEST, UTC+2: a local
 * midnight becomes 22:00 the previous day), corrupting date-only values the server treats as
 * plain calendar dates (e.g. rejecting a same-day booking as "in the past").
 */
export function toLocalDateTimeIso(date: Date): string {
  return `${toLocalDateIso(date)}T00:00:00`;
}

/** The local calendar day of a `Date` as `yyyy-MM-dd` (a date-only query value), never shifted to UTC. */
export function toLocalDateIso(date: Date): string {
  const year = date.getFullYear();
  const month = String(date.getMonth() + 1).padStart(2, '0');
  const day = String(date.getDate()).padStart(2, '0');
  return `${year}-${month}-${day}`;
}

/** Local midnight of a `yyyy-MM-dd` day, for a datepicker; null when absent or malformed. */
export function fromLocalDateIso(value: string | null | undefined): Date | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value ?? '');
  return match ? new Date(Number(match[1]), Number(match[2]) - 1, Number(match[3])) : null;
}

/**
 * The moment (UTC, ISO) a local `yyyy-MM-dd` day begins, `addDays` later: the bounds of a day range over
 * a column that stores moments. Not for date-only columns, which keep the day itself.
 */
export function localDayStart(value: string, addDays = 0): string | undefined {
  const day = fromLocalDateIso(value);
  day?.setDate(day.getDate() + addDays);
  return day?.toISOString();
}
