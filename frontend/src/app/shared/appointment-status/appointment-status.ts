import { AppointmentStatus } from '../../core/models/appointment.model';

/** Every status, in the order an appointment goes through them. */
export const APPOINTMENT_STATUSES: readonly AppointmentStatus[] = [
  'Planned',
  'EnRoute',
  'InProgress',
  'Done',
  'NotDone',
];

export const APPOINTMENT_STATUS_ICONS: Readonly<Record<AppointmentStatus, string>> = {
  Planned: 'schedule',
  EnRoute: 'local_shipping',
  InProgress: 'engineering',
  Done: 'check_circle',
  NotDone: 'cancel',
};

/** What of an appointment its status is shown and set with, whichever list it comes from. */
export interface WithStatus {
  id: number;
  /** The day it starts (`yyyy-MM-dd…`): work cannot have begun before it. */
  date: string;
  status: string;
  statusReason: string | null;
  rowVersion: string;
}

/** Done or not done: it keeps its time and people. */
export function isOver(appointment: { status: string } | null | undefined): boolean {
  return appointment?.status === 'Done' || appointment?.status === 'NotDone';
}
