import { AppModule } from '../../core/models/app-module';

/**
 * Settings, organised the way the product is: the **deployment** (every company, run by a platform
 * administrator) → a **company** (the current tenant, run by its Admins) → its **stores**. Each
 * level lists what is set there; what a lower level does not set, it takes from the one above
 * (a company without its own look uses the deployment's; a store uses its company's look, PDF
 * templates and ERP connection).
 *
 * Routes mirror the tree (`/settings/deployment/…`, `/settings/company/…`,
 * `/settings/company/stores/:id`), so the address, the breadcrumb trail and the screen agree.
 */

export type SettingsLevelKey = 'deployment' | 'company';

export interface SettingsSection {
  /** Path under the level, e.g. `look` → `/settings/company/look`. */
  path: string;
  icon: string;
  /** Translation keys under `settingsTree.sections.<key>`: `title`, `hint`. */
  key: string;
  /** Hidden while the deployment switches this module off. */
  module?: AppModule;
}

export interface SettingsGroup {
  /** Translation key under `settingsTree.groups`. */
  key: string;
  sections: SettingsSection[];
}

export interface SettingsLevel {
  key: SettingsLevelKey;
  icon: string;
  /** `/settings/<key>` */
  route: string;
  groups: SettingsGroup[];
}

export const SETTINGS_ROOT = '/settings';

export const SETTINGS_LEVELS: readonly SettingsLevel[] = [
  {
    key: 'deployment',
    icon: 'dns',
    route: `${SETTINGS_ROOT}/deployment`,
    groups: [
      {
        key: 'identity',
        sections: [{ path: 'look', icon: 'format_paint', key: 'deploymentLook' }],
      },
      {
        key: 'tenancy',
        sections: [{ path: 'companies', icon: 'domain', key: 'companies' }],
      },
      {
        key: 'lists',
        sections: [{ path: 'lookups', icon: 'tune', key: 'structuralLookups' }],
      },
      {
        key: 'operations',
        sections: [{ path: 'jobs', icon: 'schedule', key: 'backgroundJobs' }],
      },
    ],
  },
  {
    key: 'company',
    icon: 'business',
    route: `${SETTINGS_ROOT}/company`,
    groups: [
      {
        key: 'identity',
        sections: [
          { path: 'details', icon: 'badge', key: 'companyDetails' },
          { path: 'look', icon: 'palette', key: 'companyLook' },
          { path: 'pdf-templates', icon: 'picture_as_pdf', key: 'pdfTemplates' },
        ],
      },
      {
        key: 'people',
        sections: [{ path: 'members', icon: 'group', key: 'members' }],
      },
      {
        key: 'lists',
        sections: [
          { path: 'installers', icon: 'engineering', key: 'installers' },
          { path: 'crews', icon: 'groups', key: 'crews' },
          { path: 'installation-times', icon: 'timer', key: 'installationTimes' },
          { path: 'attention-limits', icon: 'notification_important', key: 'attentionLimits' },
          { path: 'operators', icon: 'support_agent', key: 'operators' },
          { path: 'client-sources', icon: 'campaign', key: 'clientSources' },
        ],
      },
      {
        key: 'catalogue',
        sections: [
          { path: 'products', icon: 'ac_unit', key: 'products' },
          { path: 'unit-matrices', icon: 'join_inner', key: 'unitMatrices' },
          { path: 'product-types', icon: 'category', key: 'productTypes' },
          { path: 'service-items', icon: 'handyman', key: 'serviceItems' },
          { path: 'extra-types', icon: 'playlist_add', key: 'extraTypes' },
          { path: 'incentive-schemes', icon: 'savings', key: 'incentiveSchemes' },
          { path: 'price-lists', icon: 'sell', key: 'priceLists' },
        ],
      },
      {
        key: 'erp',
        sections: [
          {
            path: 'erp-connection',
            icon: 'settings_ethernet',
            key: 'erpConnection',
            module: 'Erp',
          },
          { path: 'erp-exports', icon: 'cloud_sync', key: 'erpExports', module: 'Erp' },
        ],
      },
      {
        key: 'history',
        sections: [{ path: 'audit-log', icon: 'history', key: 'auditLog' }],
      },
    ],
  },
];

/** Where a company's stores are listed; each one drills down to `…/stores/:storeId`. */
export const COMPANY_STORES = `${SETTINGS_ROOT}/company/stores`;

/** The store-level settings screen of one store. */
export function storeSettingsLink(storeId: number): string {
  return `${COMPANY_STORES}/${storeId}`;
}

/**
 * The levels a user may open: the deployment for a platform administrator, the company for an
 * Admin of the current one. Being a platform administrator is not a pass into a company: that
 * still takes an Admin membership. `moduleOn` drops the sections of switched-off modules, and a
 * group left empty.
 */
export function visibleSettingsLevels(user: {
  isAdmin: boolean;
  isPlatformAdmin: boolean;
  moduleOn?: (module: AppModule) => boolean;
}): SettingsLevel[] {
  return SETTINGS_LEVELS.filter((level) =>
    level.key === 'deployment' ? user.isPlatformAdmin : user.isAdmin,
  ).map((level) => ({
    ...level,
    groups: level.groups
      .map((group) => ({ ...group, sections: sectionsOn(group.sections, user.moduleOn) }))
      .filter((group) => group.sections.length > 0),
  }));
}

/** `sections` without those of switched-off modules. */
export function sectionsOn(
  sections: readonly SettingsSection[],
  moduleOn: (module: AppModule) => boolean = () => true,
): SettingsSection[] {
  return sections.filter((section) => !section.module || moduleOn(section.module));
}

/** What a store takes from its company today (no per-store override exists yet). */
export const STORE_INHERITS: readonly SettingsSection[] = [
  { path: 'look', icon: 'palette', key: 'companyLook' },
  { path: 'pdf-templates', icon: 'picture_as_pdf', key: 'pdfTemplates' },
  { path: 'erp-connection', icon: 'settings_ethernet', key: 'erpConnection', module: 'Erp' },
];
