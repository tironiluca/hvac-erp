import { Appointment } from '../core/models/appointment.model';
import { AuditEntry } from '../core/models/audit.model';
import { Client } from '../core/models/client.model';
import { DayOff } from '../core/models/day-off.model';
import { ErpExportList } from '../core/models/erp-export.model';
import { FGasRecord } from '../core/models/fgas-record.model';
import { ScheduledInstallation } from '../core/models/installation.model';
import { Product } from '../core/models/lookup.model';
import { QuoteDetail } from '../core/models/quote.model';
import { RepairDetail } from '../core/models/repair.model';

/**
 * What the try-it demo starts from: the API's own answers over its demo seed, recorded by
 * `DemoDataExport` (backend/tests/HvacErp.Api.Tests) into `frontend/demo/data.json`. Every name in
 * it is invented by the seeders.
 */
export interface DemoData {
  /** When the answers were recorded; their dates move forward to the visit (see {@link shiftDates}). */
  recordedAt: string;
  /** Answers that only change through the demo's own handlers, by path (and query). */
  responses: Record<string, unknown>;
  products: Product[];
  clients: Client[];
  quotes: QuoteDetail[];
  repairs: RepairDetail[];
  installations: ScheduledInstallation[];
  /** Time reserved without a job, as the calendar has it. */
  blocks: Appointment[];
  /** Holidays, closures and leave as they were entered. */
  daysOff: DayOff[];
  fgasRecords: FGasRecord[];
  /** The admin reference lists by path segment (`installers`, `service-items`, …), retired rows included. */
  reference: Record<string, ({ id: number; active?: boolean } & Record<string, unknown>)[]>;
  auditEntries: AuditEntry[];
  erpExports: ErpExportList;
}

const DAY = 86_400_000;
const ISO_DATE = /^(\d{4})-(\d{2})-(\d{2})(T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})?)?$/;

/**
 * The whole number of weeks between the recording and `now`: moving every date by it keeps the
 * calendar's bookings on the same weekdays and the dashboard's "this week" full.
 */
export function weeksSince(recordedAt: string, now: Date): number {
  return Math.round((now.getTime() - new Date(recordedAt).getTime()) / (7 * DAY));
}

/** A copy of `value` with every ISO date or date-time string moved forward by `days`. */
export function shiftDates<T>(value: T, days: number): T {
  if (days === 0) return value;
  const shift = (node: unknown): unknown => {
    if (typeof node === 'string') {
      const m = ISO_DATE.exec(node);
      if (!m) return node;
      if (!m[4]) {
        const d = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]) + days * DAY);
        return d.toISOString().slice(0, 10);
      }
      // Keep the original's shape (time zone suffix or none); only the calendar day moves.
      const date = new Date(Date.UTC(+m[1], +m[2] - 1, +m[3]) + days * DAY)
        .toISOString()
        .slice(0, 10);
      return date + node.slice(10);
    }
    if (Array.isArray(node)) return node.map(shift);
    if (node && typeof node === 'object') {
      return Object.fromEntries(Object.entries(node).map(([k, v]) => [k, shift(v)]));
    }
    return node;
  };
  return shift(value) as T;
}
