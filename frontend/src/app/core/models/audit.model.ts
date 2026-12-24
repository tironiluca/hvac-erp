import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';

/** What happened to the record; `Exported` is a client's data export, which changes nothing, `Merged` another client made one with it. */
export type AuditAction = 'Created' | 'Updated' | 'Deleted' | 'Exported' | 'Merged';

export const AUDIT_ACTIONS: readonly AuditAction[] = [
  'Created',
  'Updated',
  'Deleted',
  'Exported',
  'Merged',
];

/**
 * The kinds of record the API audits (`AuditedEntities`), in the order the filter offers them. The
 * catalogue and access are audited on every change, business records only when deleted.
 */
export const AUDITED_ENTITIES = [
  'Tenant',
  'Store',
  'TenantMembership',
  'StoreAccess',
  'TenantBranding',
  'TenantErpConnection',
  'PdfTemplate',
  'InstallationTimes',
  'AttentionLimits',
  'Product',
  'OutdoorUnitMatrix',
  'MatrixIndoorUnit',
  'ProductPriceList',
  'PriceListDiscountTier',
  'ServiceItem',
  'ExtraType',
  'IncentiveScheme',
  'ProductType',
  'Installer',
  'Operator',
  'ClientSource',
  'Client',
  'Quote',
  'Repair',
  'ScheduledInstallation',
  'RepairScheduleEntry',
  'TimeBlock',
  'DayOff',
  'FGasRecord',
] as const;

export type AuditedEntity = (typeof AUDITED_ENTITIES)[number];

/** One property's change: old and / or new value, or only that it changed (a secret, a document). */
export interface AuditChange {
  old?: unknown;
  new?: unknown;
  changed?: boolean;
}

/** One entry of the company's audit log (`GET /api/audit-entries`). */
export type AuditEntry = Narrow<
  ApiSchemas['AuditEntryDto'],
  { action: AuditAction; changes: Record<string, AuditChange> }
>;

/** Filters of the audit log, beside paging, sort and search (who, or a record's key). */
export type AuditLogQuery = Narrow<ApiQuery<'/api/audit-entries'>, { action?: AuditAction }>;
