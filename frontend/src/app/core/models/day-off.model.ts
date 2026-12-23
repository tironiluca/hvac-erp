import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import { DaySlot } from './installation.model';

/** The half of a single day that can be off instead of all of it. */
export type HalfDay = Exclude<DaySlot, 'FullDay'>;

/**
 * Days on which nobody should be booked: the company is closed (`installerId` null, `name` says why) or an
 * installer is on leave, which is entered without a reason.
 */
export type DayOff = Narrow<ApiSchemas['DayOffDto'], { slot: HalfDay | null }>;

/** `POST /api/days-off`, and `PUT` to change them. */
export type SaveDayOffRequest = Narrow<ApiSchemas['SaveDayOffRequest'], { slot: HalfDay | null }>;

/** What `GET /api/days-off` lists: with `from`, only those not over before that day. */
export type DayOffQuery = ApiQuery<'/api/days-off'>;
