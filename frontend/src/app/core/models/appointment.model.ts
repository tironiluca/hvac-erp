import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import { DaySlot } from './installation.model';

/** A job to plan: the installation of a quote, or a visit of a repair. */
export type JobType = 'Installation' | 'Repair';

/** What is on the calendar: a job, or time reserved without one. */
export type AppointmentType = JobType | 'Block';

/** How far an appointment has come; `NotDone` has a reason. Reserved time stays `Planned`. */
export type AppointmentStatus = 'Planned' | 'EnRoute' | 'InProgress' | 'Done' | 'NotDone';

/** `PATCH /api/appointments/{id}/status`. */
export type SetAppointmentStatusRequest = Narrow<
  ApiSchemas['SetAppointmentStatusRequest'],
  { status: AppointmentStatus }
>;

/**
 * Work planned on the calendar, whatever its type: `jobId` is the quote or the repair. Reserved time has no job, and
 * says in `notes` what it is for. A repair visit without a `slot` is some time that day; `halfDays` is the length of
 * what goes on past the time band it starts in.
 */
export type Appointment = Narrow<
  ApiSchemas['AppointmentDto'],
  { type: AppointmentType; slot: DaySlot | null; status: AppointmentStatus }
>;

/** `PATCH /api/appointments/{id}/schedule`: another day, time band or people. */
export type RescheduleAppointmentRequest = Narrow<
  ApiSchemas['RescheduleAppointmentRequest'],
  { slot: DaySlot | null }
>;

/** Work nobody has planned yet: a confirmed quote to install, or an open repair to visit; `jobId` is either's. */
export type UnscheduledJob = Narrow<ApiSchemas['UnscheduledJobDto'], { type: JobType }>;

/** What `GET /api/appointments/unscheduled` lists. */
export type UnscheduledJobQuery = Omit<ApiQuery<'/api/appointments/unscheduled'>, 'type'> & {
  type?: JobType | null;
};

/** `POST /api/appointments`: plans a job. A repair visit may do without a `slot`, and has no `halfDays`. */
export type ScheduleJobRequest = Narrow<
  ApiSchemas['ScheduleJobRequest'],
  { type: JobType; slot: DaySlot | null }
>;

/** `POST /api/appointments/blocks`, and `PUT` with the `rowVersion` last seen: time reserved without a job. */
export type SaveTimeBlockRequest = Narrow<ApiSchemas['SaveTimeBlockRequest'], { slot: DaySlot }>;
