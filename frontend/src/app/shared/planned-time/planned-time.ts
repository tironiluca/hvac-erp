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

/** A time band and how many half-days it goes on for. */
export interface PlannedLength {
  slot: DaySlot;
  halfDays: number | null;
}

/** Work of `halfDays` that starts in `slot`, in the one form it is stored in: no length where the band says it all. */
export function lasting(slot: DaySlot, halfDays: number | null | undefined): PlannedLength {
  if (!halfDays || halfDays <= (slot === 'FullDay' ? 2 : 1)) return { slot, halfDays: null };
  const start = startingSlot(slot, halfDays);
  return { slot: start, halfDays: start === 'FullDay' && halfDays === 2 ? null : halfDays };
}

/** The words for a number of half-days, "2½ days": a translation key and what goes in it. */
export function lengthInWords(halfDays: number): { key: string; params: { days: number } } {
  const days = Math.floor(halfDays / 2);
  const half = halfDays % 2 === 1;
  const word =
    days === 0
      ? 'half'
      : days === 1
        ? half
          ? 'oneAndHalf'
          : 'one'
        : half
          ? 'manyAndHalf'
          : 'many';
  return { key: `installations.length.${word}`, params: { days } };
}

function addDays(day: string, days: number): string {
  const date = fromLocalDateIso(day)!;
  date.setDate(date.getDate() + days);
  return toLocalDateIso(date);
}
