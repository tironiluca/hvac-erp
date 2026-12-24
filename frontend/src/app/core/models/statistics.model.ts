import type { ApiQuery, ApiSchemas } from '../api/api-types';

export type Statistics = ApiSchemas['StatisticsDto'];
export type StatisticsMonth = ApiSchemas['StatisticsMonthDto'];
export type StatisticsWeek = ApiSchemas['StatisticsWeekDto'];
export type CrewUse = ApiSchemas['CrewUseDto'];
export type SalesCycle = ApiSchemas['SalesCycleDto'];
export type OpenQuotesAge = ApiSchemas['OpenQuotesAgeDto'];
export type SalesDimension = ApiSchemas['SalesDimension'];
export type SalesBreakdown = ApiSchemas['SalesBreakdownDto'];
export type Operations = ApiSchemas['OperationsDto'];
export type FunFacts = ApiSchemas['FunFactsDto'];
export type OperationsQuery = ApiQuery<'/api/statistics/operations'>;
export type SalesBreakdownQuery = ApiQuery<'/api/statistics/breakdown'>;
export type StatisticsQuery = ApiQuery<'/api/statistics'>;
