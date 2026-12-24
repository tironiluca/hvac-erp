import { AppModule } from '../models/app-module';

export interface NavItem {
  labelKey: string;
  icon: string;
  route?: string; // undefined until the module's phase ships
  /** Works without a company: open to a platform administrator who is a member of none. */
  withoutTenant?: boolean;
  /** Hidden unless the user administers something: their company, or the deployment. */
  settings?: boolean;
  /** Hidden while the deployment switches this module off. */
  module?: AppModule;
}

export const NAV_ITEMS: NavItem[] = [
  { labelKey: 'nav.dashboard', icon: 'dashboard', route: '/' },
  { labelKey: 'nav.statistics', icon: 'bar_chart', route: '/statistics' },
  { labelKey: 'nav.clients', icon: 'people', route: '/clients' },
  { labelKey: 'nav.quotes', icon: 'description', route: '/quotes' },
  { labelKey: 'nav.repairs', icon: 'build', route: '/repairs' },
  { labelKey: 'nav.installations', icon: 'event', route: '/installations' },
  { labelKey: 'nav.fgas', icon: 'eco', route: '/fgas', module: 'FGas' },
  // Every setting, drilled down from the deployment to a company to one of its stores.
  {
    labelKey: 'nav.settings',
    icon: 'settings',
    route: '/settings',
    settings: true,
    withoutTenant: true,
  },
];

/**
 * The entries a user may open: one rule for the side navigation and the dashboard shortcuts.
 * `hasTenant` is false for a platform administrator who belongs to no company: only the entries
 * that need none are left. `moduleOn` drops the entries of switched-off modules.
 */
export function visibleNavItems(user: {
  isAdmin: boolean;
  isPlatformAdmin: boolean;
  hasTenant: boolean;
  moduleOn?: (module: AppModule) => boolean;
}): NavItem[] {
  return NAV_ITEMS.filter(
    (item) =>
      (!item.settings || user.isAdmin || user.isPlatformAdmin) &&
      (user.hasTenant || item.withoutTenant) &&
      (!item.module || (user.moduleOn?.(item.module) ?? true)),
  );
}

/** The settings of the whole deployment: the only ones that need no company. */
export const DEPLOYMENT_SETTINGS = '/settings/deployment';

/**
 * Whether a platform administrator outside every company may open `path` (no query string): the
 * settings overview, which then shows the deployment level alone, and everything under it.
 */
export function openWithoutTenant(path: string): boolean {
  return (
    path === '/settings' ||
    path === DEPLOYMENT_SETTINGS ||
    path.startsWith(`${DEPLOYMENT_SETTINGS}/`)
  );
}

/** Where a platform administrator outside every company lands: the companies list. */
export const LANDING_WITHOUT_TENANT = `${DEPLOYMENT_SETTINGS}/companies`;
