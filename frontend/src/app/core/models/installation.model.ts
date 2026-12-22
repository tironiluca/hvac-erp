import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import { FloorPlanSketch } from './floor-plan-sketch.model';

export type DaySlot = 'Morning' | 'Afternoon' | 'FullDay';

export type InstallerSummary = ApiSchemas['InstallerSummaryDto'];

/** A user currently viewing the shared calendar (SignalR presence). Includes this client. */
export interface CalendarPresenceUser {
  id: string;
  name: string;
}

/**
 * A page of installations: `search` matches the quote number or the client's name or code; `from` and
 * `to` are inclusive days (`yyyy-MM-dd`); sortable by `date` (the default, latest first), `client` and
 * `store`; `storeId` narrows to one of the user's stores.
 */
export type InstallationListQuery = ApiQuery<'/api/installations'>;

/** An installation row of the list. */
export type InstallationListItem = Narrow<ApiSchemas['InstallationListItemDto'], { slot: DaySlot }>;

export type ScheduledInstallation = Narrow<
  ApiSchemas['ScheduledInstallationDto'],
  { slot: DaySlot; floorPlanSketch: FloorPlanSketch | null }
>;

export type UpsertScheduledInstallationRequest = Narrow<
  ApiSchemas['UpsertScheduledInstallationRequest'],
  { slot: DaySlot; floorPlanSketch?: FloorPlanSketch | null }
>;

/** `PATCH /api/installations/{id}/schedule` — drag-and-drop reschedule (date / slot / crew only). */
export type RescheduleInstallationRequest = Narrow<
  ApiSchemas['RescheduleInstallationRequest'],
  { slot: DaySlot }
>;

export type InstallationPdfResponse = ApiSchemas['InstallationPdfResponse'];
