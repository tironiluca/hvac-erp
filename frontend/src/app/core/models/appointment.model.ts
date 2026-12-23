import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import { DaySlot } from './installation.model';

/** What an appointment is for: the installation of a quote, or a visit of a repair. */
export type AppointmentType = 'Installation' | 'Repair';

/**
 * Work planned on the calendar, whatever its type: `jobId` is the quote or the repair. A repair visit without a
 * `slot` is some time that day; `halfDays` is the length of what goes on past the time band it starts in.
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

/** Work nobody has planned yet: a confirmed quote to install, or an open repair to visit; `jobId` is either's. */
export type UnscheduledJob = Narrow<ApiSchemas['UnscheduledJobDto'], { type: AppointmentType }>;

/** What `GET /api/appointments/unscheduled` lists. */
export type UnscheduledJobQuery = Omit<ApiQuery<'/api/appointments/unscheduled'>, 'type'> & {
  type?: AppointmentType | null;
};

/** `POST /api/appointments`: plans a job. A repair visit may do without a `slot`, and has no `halfDays`. */
export type ScheduleJobRequest = Narrow<
  ApiSchemas['ScheduleJobRequest'],
  { type: AppointmentType; slot: DaySlot | null }
>;
