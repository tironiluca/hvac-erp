import type { ApiSchemas, Narrow } from '../api/api-types';
import { DaySlot } from './installation.model';

/**
 * Something an installer is already booked for at the time asked. `reference` and `clientName` are left
 * out, and `otherStoreName` says where, when it belongs to a store the user is not working in.
 */
export type ScheduleConflict = Narrow<
  ApiSchemas['ScheduleConflictDto'],
  { kind: 'Installation' | 'Repair'; slot: DaySlot | null }
>;
