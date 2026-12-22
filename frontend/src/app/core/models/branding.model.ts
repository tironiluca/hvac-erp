import type { ApiSchemas, Narrow } from '../api/api-types';
import { AppModule } from './app-module';

/** Mirrors the backend `PortalBrandingDto` (`GET /api/branding`). */
export type PortalBranding = ApiSchemas['PortalBrandingDto'];

/**
 * Mirrors the backend `CompanyBrandingDto` (`GET /api/admin/branding`): the current company's own
 * look. `customized` is false while the company uses the deployment's look; the values are then
 * the starting point a first save would store (the deployment's colours, the company's name).
 */
export type CompanyBranding = ApiSchemas['CompanyBrandingDto'];

/** `PUT /api/branding` — seeds + title only; assets are set through their own upload endpoint. */
export type UpdatePortalBrandingRequest = ApiSchemas['UpdatePortalBrandingRequest'];

export type BrandingAssetKind = 'logo' | 'logo-dark' | 'favicon' | 'login-background';

/** The images a company can set: the login page, which nobody has signed in to yet, is the deployment's. */
export type CompanyAssetKind = Exclude<BrandingAssetKind, 'login-background'>;

export type BrandingAsset = ApiSchemas['BrandingAssetDto'];

export type UserRole = ApiSchemas['UserRole'];

/** A store of a tenant, as listed in the switcher. */
export type StoreSummary = ApiSchemas['StoreSummaryDto'];

/** A tenant (company) the signed-in user belongs to, with the stores they may work in. */
export type TenantAccess = Narrow<ApiSchemas['TenantAccessDto'], { role: UserRole }>;

/**
 * `GET /api/me` — who the caller is, what this session works in and what else they can switch to.
 * `role`, `tenantId` and `storeId` are null for someone who has not been given access to any
 * company yet; `storeId` is also null when several stores are open and none is selected.
 */
export type CurrentUser = Narrow<
  ApiSchemas['CurrentUserDto'],
  { role: UserRole | null; tenants: TenantAccess[]; modules: AppModule[] }
>;
