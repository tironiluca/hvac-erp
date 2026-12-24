import type { ApiQuery, ApiSchemas } from '../api/api-types';

export type Statistics = ApiSchemas['StatisticsDto'];
export type StatisticsMonth = ApiSchemas['StatisticsMonthDto'];
export type SalesCycle = ApiSchemas['SalesCycleDto'];
export type OpenQuotesAge = ApiSchemas['OpenQuotesAgeDto'];
export type StatisticsQuery = ApiQuery<'/api/statistics'>;
