import type { ApiSchemas, Narrow } from '../api/api-types';
import { UserRole } from './branding.model';

/** The current company's identity, as its Admin edits it (`/api/admin/company`). */
export type CompanyDetail = ApiSchemas['CompanyDto'];

export type UpdateCompanyRequest = ApiSchemas['UpdateCompanyRequest'];

/** Column sizes of a company's identity, as the API enforces them. */
export const COMPANY_FIELD_LIMITS = {
  name: 150,
  legalName: 200,
  vatNumber: 30,
  fGasCertificateNumber: 50,
} as const;

/** How long the company's work takes, in a crew's hours (`/api/admin/installation-times`). */
export type InstallationTimes = ApiSchemas['InstallationTimesDto'];

/** From when on something needs attention (`/api/admin/attention-limits`). */
export type AttentionLimits = ApiSchemas['AttentionLimitsDto'];

/** A store of the current company, as its Admin manages it (`/api/admin/stores`). */
export type StoreDetail = ApiSchemas['StoreDto'];

export type UpsertStoreRequest = ApiSchemas['UpsertStoreRequest'];

/** A member of the current company (`/api/admin/members`). */
export type Member = Narrow<ApiSchemas['MemberDto'], { role: UserRole }>;

/** Adds someone by e-mail; a person with no account yet is invited and chooses a password. */
export type AddMemberRequest = ApiSchemas['AddMemberRequest'];

export type UpdateMemberRequest = ApiSchemas['UpdateMemberRequest'];

/** A company, as the platform administrator sees it (`/api/platform/tenants`). */
export type TenantSummary = ApiSchemas['TenantDto'];

/** Creates a company with its first store, the defaults its quotes need and its first Admin. */
export type CreateTenantRequest = ApiSchemas['CreateTenantRequest'];

export type UpdateTenantRequest = ApiSchemas['UpdateTenantRequest'];

/** The roles a member can hold, in the order the UI offers them. */
export const USER_ROLES: readonly UserRole[] = ['Admin', 'Sales', 'Warehouse'];
