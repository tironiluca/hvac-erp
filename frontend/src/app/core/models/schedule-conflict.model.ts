import type { ApiSchemas, Narrow } from '../api/api-types';
import { AppointmentType } from './appointment.model';
import { DaySlot } from './installation.model';

/**
 * What is in the way at the time asked: something an installer is already booked for, their leave, or a day the
 * company is closed (`Holiday`, with no installer and its name as `reference`). The `reference` of reserved time is
 * what it is for. `reference` and `clientName` are left out, and `otherStoreName` says where, when it belongs to a store
 * the user is not working in.
 */
export type ScheduleConflict = Narrow<
  ApiSchemas['ScheduleConflictDto'],
  { kind: AppointmentType | 'Leave' | 'Holiday'; slot: DaySlot | null }
>;
