import type { ApiSchemas } from '../api/api-types';
import { QuoteListItem } from './quote.model';

/** `GET /api/dashboard` — mirrors the API's DashboardDto. */
export type Dashboard = ApiSchemas['DashboardDto'];

export type QuotePipeline = ApiSchemas['QuotePipelineDto'];

export type StatusCount = ApiSchemas['StatusCountDto'];

export type DashboardInstallation = ApiSchemas['DashboardInstallationDto'];

/** The user's own follow-ups due today or overdue: how many, and the first of them. */
export type DashboardFollowUps = ApiSchemas['DashboardFollowUpsDto'];

export type DashboardFollowUp = ApiSchemas['DashboardFollowUpDto'];

export type ActivityItem = ApiSchemas['ActivityItemDto'];
