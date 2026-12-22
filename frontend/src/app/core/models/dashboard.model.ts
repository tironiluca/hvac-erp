import type { ApiSchemas } from '../api/api-types';
import { QuoteListItem } from './quote.model';

/** `GET /api/dashboard` — mirrors the API's DashboardDto. */
export type Dashboard = ApiSchemas['DashboardDto'];

export type QuotePipeline = ApiSchemas['QuotePipelineDto'];

export type StatusCount = ApiSchemas['StatusCountDto'];

export type DashboardInstallation = ApiSchemas['DashboardInstallationDto'];

export type ActivityItem = ApiSchemas['ActivityItemDto'];
