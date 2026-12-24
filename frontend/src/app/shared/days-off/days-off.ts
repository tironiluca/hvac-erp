import { DayOff, HalfDay } from '../../core/models/day-off.model';
import { daysOf, PlannedTime } from '../planned-time/planned-time';

const DAY = 86_400_000;

/** The time days off take, as an appointment would: `DaysOff.TimeOf` in the API. */
export function timeOff({
  firstDay,
  lastDay,
  slot,
}: Pick<DayOff, 'firstDay' | 'lastDay' | 'slot'>): PlannedTime {
  const days =
    Math.round((Date.parse(lastDay.slice(0, 10)) - Date.parse(firstDay.slice(0, 10))) / DAY) + 1;
  return { date: firstDay, slot: slot ?? 'FullDay', halfDays: days > 1 ? days * 2 : null };
}

/** Who is off on a day, or why the company is closed; `slot` when only for half of it. */
export interface OffThatDay {
  name: string;
  closed: boolean;
  slot: HalfDay | null;
}

/** What is off on each day (`yyyy-MM-dd`), closures first. */
export function offByDay(entries: readonly DayOff[]): Map<string, OffThatDay[]> {
  const byDay = new Map<string, OffThatDay[]>();
  for (const entry of entries) {
    const closed = entry.installerId === null;
    const off = {
      name: (closed ? entry.name : entry.installerName) ?? '',
      closed,
      slot: entry.slot,
    };
    for (const { day } of daysOf(timeOff(entry))) {
      const there = byDay.get(day) ?? [];
      byDay.set(day, closed ? [off, ...there] : [...there, off]);
    }
  }
  return byDay;
}
