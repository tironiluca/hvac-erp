import type { ApiSchemas, Narrow } from '../api/api-types';

/** States of an order sent to the main ERP. */
export type ErpExportStatus = 'Pending' | 'Sent' | 'Failed';

/** Where a sent order stands in the ERP, in ERP-neutral terms (backend `ErpOrderStates`). */
export type ErpOrderState = 'Open' | 'InProgress' | 'Fulfilled' | 'Invoiced' | 'Cancelled';

/** Status-chip variant per ERP order state. */
const ERP_ORDER_STATE_CHIP: Record<ErpOrderState, string> = {
  Open: 'new',
  InProgress: 'in-progress',
  Fulfilled: 'ready',
  Invoiced: 'closed',
  Cancelled: 'on-hold',
};

/** Classes of the status chip for an ERP order state. */
export function erpOrderStateChipClass(state: ErpOrderState): string {
  return `status-chip status-chip--${ERP_ORDER_STATE_CHIP[state]}`;
}

/** True once the order is invoiced or cancelled: the ERP is no longer asked about it. */
export function isFinalErpOrderState(state: ErpOrderState | null | undefined): boolean {
  return state === 'Invoiced' || state === 'Cancelled';
}

/** One export in the admin list (`GET /api/erp-exports`). */
export type ErpExportListItem = Narrow<
  ApiSchemas['ErpExportListItemDto'],
  { status: ErpExportStatus; erpState: ErpOrderState | null }
>;

/** `GET /api/erp-exports` — mirrors the API's ErpExportListDto. */
export type ErpExportList = Narrow<ApiSchemas['ErpExportListDto'], { items: ErpExportListItem[] }>;

/** The field limits the API enforces on a company's ERP connection. */
export const ERP_CONNECTION_LIMITS = { baseUrl: 500, apiKeyHeader: 100, apiKey: 500 } as const;

/**
 * `GET /api/admin/erp-connection` — mirrors the API's ErpConnectionDto. The API key itself never
 * comes back: `hasApiKey` says one is stored, `apiKeyUnreadable` that the server can no longer
 * decrypt it (the encryption key changed), `canStoreApiKey` that the server can store one at all.
 */
export type ErpConnection = ApiSchemas['ErpConnectionDto'];

/**
 * `PUT /api/admin/erp-connection`. A blank `apiKey` keeps the stored one; `removeApiKey` drops it.
 * A blank `apiKeyHeader` means `X-Api-Key`.
 */
export type UpdateErpConnectionRequest = ApiSchemas['UpdateErpConnectionRequest'];

/** One of the outcomes `POST /api/admin/erp-connection/test` reports. */
export type ErpConnectionOutcome =
  | 'ok'
  | 'notConfigured'
  | 'keyUnreadable'
  | 'unreachable'
  | 'keyRefused'
  | 'notFound'
  | 'erpError'
  | 'notSupported';

/** `POST /api/admin/erp-connection/test` — mirrors the API's ErpConnectionTestDto. */
export type ErpConnectionTest = Narrow<
  ApiSchemas['ErpConnectionTestDto'],
  { outcome: ErpConnectionOutcome }
>;
