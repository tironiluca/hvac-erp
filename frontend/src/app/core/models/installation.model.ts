import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import type { AppointmentStatus } from './appointment.model';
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
export type InstallationListItem = Narrow<
  ApiSchemas['InstallationListItemDto'],
  { slot: DaySlot; status: AppointmentStatus }
>;

export type ScheduledInstallation = Narrow<
  ApiSchemas['ScheduledInstallationDto'],
  { slot: DaySlot; status: AppointmentStatus; floorPlanSketch: FloorPlanSketch | null }
>;

export type UpsertScheduledInstallationRequest = Narrow<
  ApiSchemas['UpsertScheduledInstallationRequest'],
  { slot: DaySlot; floorPlanSketch?: FloorPlanSketch | null }
>;

export type InstallationPdfResponse = ApiSchemas['InstallationPdfResponse'];

/** How long the installation of a quote takes a crew (`GET /api/quotes/{id}/installation-estimate`); null when unknown. */
export type InstallationEstimate = ApiSchemas['InstallationEstimateDto'];
