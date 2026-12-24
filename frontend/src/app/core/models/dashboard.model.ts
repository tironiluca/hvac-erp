import type { ApiSchemas, Narrow } from '../api/api-types';
import type { Appointment } from './appointment.model';
import { QuoteListItem } from './quote.model';

/** `GET /api/dashboard` — mirrors the API's DashboardDto. */
export type Dashboard = Narrow<ApiSchemas['DashboardDto'], { today: DashboardToday }>;

/** Everything on today's calendar: how many jobs, how many are over, and the first of them. */
export type DashboardToday = Narrow<ApiSchemas['DashboardTodayDto'], { items: Appointment[] }>;

export type QuotePipeline = ApiSchemas['QuotePipelineDto'];

export type StatusCount = ApiSchemas['StatusCountDto'];

export type DashboardInstallation = ApiSchemas['DashboardInstallationDto'];

/** The user's own follow-ups due today or overdue: how many, and the first of them. */
export type DashboardFollowUps = ApiSchemas['DashboardFollowUpsDto'];

export type DashboardFollowUp = ApiSchemas['DashboardFollowUpDto'];

/** A kind of thing that needs someone to step in (backend `Attention`). */
export type AttentionKind =
  | 'IdleQuotes'
  | 'OverdueFollowUps'
  | 'LateInstallations'
  | 'LateVisits'
  | 'FailedExports'
  | 'StalledExports';

/** How many there are of one kind. */
export type Attention = Narrow<ApiSchemas['AttentionDto'], { kind: AttentionKind }>;

export type ActivityItem = ApiSchemas['ActivityItemDto'];
