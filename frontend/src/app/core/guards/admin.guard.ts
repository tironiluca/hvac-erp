import { inject } from '@angular/core';
import { CanActivateChildFn, CanActivateFn, Router } from '@angular/router';
import { CurrentUserService } from '../services/current-user.service';
import { LANDING_WITHOUT_TENANT, openWithoutTenant } from '../shell/nav-items';

/** Restricts a route to the current tenant's Admins; sends everyone else back to the dashboard. Use after `authGuard`. */
export const adminGuard: CanActivateFn = async () => {
  const currentUser = inject(CurrentUserService);
  const router = inject(Router);

  await currentUser.ensureLoaded();
  return currentUser.isAdmin() ? true : router.createUrlTree(['/']);
};

/** Restricts a route to platform administrators (settings of the whole deployment). Use after `authGuard`. */
export const platformAdminGuard: CanActivateFn = async () => {
  const currentUser = inject(CurrentUserService);
  const router = inject(Router);

  await currentUser.ensureLoaded();
  return currentUser.isPlatformAdmin() ? true : router.createUrlTree(['/']);
};

/**
 * Restricts the settings tree to those who administer something: their company (Admin) or the
 * deployment (platform administrator). Each level below has its own guard. Use after `authGuard`.
 */
export const settingsGuard: CanActivateFn = async () => {
  const currentUser = inject(CurrentUserService);
  const router = inject(Router);

  await currentUser.ensureLoaded();
  return currentUser.isAdmin() || currentUser.isPlatformAdmin()
    ? true
    : router.createUrlTree(['/']);
};

/**
 * Keeps a signed-in user who belongs to no tenant out of the app: every API call would be refused.
 * A platform administrator outside every company still runs the installation, so they reach the
 * settings of the deployment, which need no company, and land on the companies list.
 * A profile that failed to load is let through — the API stays the judge, and a network blip must
 * not lock anyone out. Use after `authGuard`, as both `canActivate` and `canActivateChild` so
 * in-app navigation is checked too.
 */
export const memberGuard: CanActivateFn & CanActivateChildFn = async (_route, state) => {
  const currentUser = inject(CurrentUserService);
  const router = inject(Router);

  await currentUser.ensureLoaded();
  if (currentUser.hasAccess()) {
    return true;
  }
  if (currentUser.isPlatformAdmin()) {
    const path = state.url.split(/[?#]/)[0];
    return openWithoutTenant(path) ? true : router.createUrlTree([LANDING_WITHOUT_TENANT]);
  }
  return router.createUrlTree(['/no-access']);
};
