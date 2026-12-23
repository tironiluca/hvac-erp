import type { ApiSchemas, Narrow } from '../api/api-types';
import { DaySlot } from './installation.model';

/** What an appointment is for: the installation of a quote, or a visit of a repair. */
export type AppointmentType = 'Installation' | 'Repair';

/**
 * Work planned on a day, as the calendar shows it whatever its type: `jobId` is the quote or the repair,
 * and a repair visit has a day but no `slot`.
 */
export type Appointment = Narrow<
  ApiSchemas['AppointmentDto'],
  { type: AppointmentType; slot: DaySlot | null }
>;

/** `PATCH /api/appointments/{id}/schedule`: another day, time band or people. */
export type RescheduleAppointmentRequest = Narrow<
  ApiSchemas['RescheduleAppointmentRequest'],
  { slot: DaySlot | null }
>;
