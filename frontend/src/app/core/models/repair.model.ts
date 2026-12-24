import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import { FloorPlanSketch } from './floor-plan-sketch.model';
import type { AppointmentStatus } from './appointment.model';
import { DaySlot } from './installation.model';

export type RepairType = ApiSchemas['RepairType'];

// The 10 legacy RipRev.Stato labels at their real ordinals 0–9 (Phase 8a / 8c). Backed by the
// DB-driven `repair_statuses` lookup table server-side.
export type RepairStatus =
  | 'New'
  | 'Urgent'
  | 'Scheduled'
  | 'InProgress'
  | 'AwaitingPayment'
  | 'PendingOffSeason'
  | 'ClosedByInstallers'
  | 'Closed'
  | 'AssistanceRequested'
  | 'AssistanceContacted';

/**
 * A page of repairs: `search` matches the number, the client's name or code, the brand or the
 * description; sortable by `insertedAt` (the default, newest first), `type`, `client`, `brand`,
 * `status`, `total` and `store`; `storeId` narrows to one of the user's stores.
 */
export type RepairListQuery = Narrow<ApiQuery<'/api/repairs'>, { status?: RepairStatus }>;

export type RepairListItem = Narrow<ApiSchemas['RepairListItemDto'], { status: RepairStatus }>;

export type RepairServiceItemLine = ApiSchemas['RepairServiceItemDto'];

export type RepairScheduleEntry = Narrow<
  ApiSchemas['RepairScheduleEntryDto'],
  { slot: DaySlot | null; status: AppointmentStatus }
>;

export type RepairDetail = Narrow<
  ApiSchemas['RepairDetailDto'],
  {
    status: RepairStatus;
    floorPlanSketch: FloorPlanSketch | null;
    scheduleEntries: RepairScheduleEntry[];
  }
>;

export type RepairServiceItemInput = ApiSchemas['RepairServiceItemInput'];

export type UpsertRepairRequest = Narrow<
  ApiSchemas['UpsertRepairRequest'],
  { floorPlanSketch?: FloorPlanSketch | null }
>;

export type ChangeRepairStatusRequest = Narrow<
  ApiSchemas['ChangeRepairStatusRequest'],
  { status: RepairStatus }
>;

/** Moves the listed repairs (at most 500) to one status: `POST /api/repairs/status`. */
export type ChangeRepairStatusesRequest = Narrow<
  ApiSchemas['ChangeRepairStatusesRequest'],
  { status: RepairStatus }
>;

/** What a bulk status change did: repairs moved, and those already in the status. */
export type BulkStatusChangeResult = ApiSchemas['BulkStatusChangeResult'];

export type SaveRepairScheduleEntryRequest = Narrow<
  ApiSchemas['SaveRepairScheduleEntryRequest'],
  { slot?: DaySlot | null }
>;

export type RepairPdfResponse = ApiSchemas['RepairPdfResponse'];
