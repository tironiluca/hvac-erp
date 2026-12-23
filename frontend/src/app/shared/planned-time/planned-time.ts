import { DaySlot } from '../../core/models/installation.model';
import { fromLocalDateIso, toLocalDateIso } from '../../core/utils/date.util';

/**
 * When an appointment is: the day and time band it starts in and, when it goes on past that band, how many
 * half-days it lasts, one after the other.
 */
export interface PlannedTime {
  date: string;
  slot: string | null;
  halfDays?: number | null;
}

/** A day an appointment takes (`yyyy-MM-dd`), with the time band it takes of it. */
export interface PlannedDay {
  day: string;
  slot: DaySlot | null;
}

/** The longest one appointment may be: 14 days. */
export const MAX_HALF_DAYS = 28;

/** Each day an appointment takes, as `PlannedTime.Days` in the API. */
export function daysOf({ date, slot, halfDays }: PlannedTime): PlannedDay[] {
  const first = date.slice(0, 10);
  const days: PlannedDay[] = [{ day: first, slot: slot as DaySlot | null }];
  // Half-days counted from the morning of the first day.
  const end = halfDays ? halfDays + (slot === 'Afternoon' ? 1 : 0) : 0;
  for (let n = 1; n * 2 < end; n++) {
    days.push({ day: addDays(first, n), slot: n * 2 + 1 === end ? 'Morning' : 'FullDay' });
  }
  return days;
}

/** The last day of an appointment that lasts over several; null for one that does not. */
export function endOf(time: PlannedTime): PlannedDay | null {
  return time.halfDays ? (daysOf(time).at(-1) ?? null) : null;
}

/** The time band an appointment starts in: a morning that goes on is a full day. */
export function startingSlot(slot: DaySlot, halfDays: number | null | undefined): DaySlot {
  return halfDays && slot === 'Morning' ? 'FullDay' : slot;
}

function addDays(day: string, days: number): string {
  const date = fromLocalDateIso(day)!;
  date.setDate(date.getDate() + days);
  return toLocalDateIso(date);
}
