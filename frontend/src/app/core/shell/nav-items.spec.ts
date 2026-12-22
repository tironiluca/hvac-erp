import { LANDING_WITHOUT_TENANT, openWithoutTenant, visibleNavItems } from './nav-items';

const labels = (user: { isAdmin: boolean; isPlatformAdmin: boolean; hasTenant?: boolean }) =>
  visibleNavItems({ hasTenant: true, ...user }).map((item) => item.labelKey);

describe('visibleNavItems', () => {
  it('gathers every setting under one entry, hidden from those who administer nothing', () => {
    const sales = labels({ isAdmin: false, isPlatformAdmin: false });
    expect(sales).toContain('nav.quotes');
    expect(sales).toContain('nav.statistics');
    expect(sales).not.toContain('nav.settings');
  });

  it("shows the settings to a company's Admin and to a platform administrator", () => {
    expect(labels({ isAdmin: true, isPlatformAdmin: false })).toContain('nav.settings');
    expect(labels({ isAdmin: false, isPlatformAdmin: true })).toContain('nav.settings');
  });

  it('drops the entry of a module the deployment switches off', () => {
    const fgasOff = visibleNavItems({
      isAdmin: true,
      isPlatformAdmin: false,
      hasTenant: true,
      moduleOn: (module) => module !== 'FGas',
    }).map((item) => item.labelKey);
    expect(labels({ isAdmin: true, isPlatformAdmin: false })).toContain('nav.fgas');
    expect(fgasOff).not.toContain('nav.fgas');
    expect(fgasOff).toContain('nav.quotes');
  });

  it('leaves a platform administrator outside every company only the settings', () => {
    expect(labels({ isAdmin: false, isPlatformAdmin: true, hasTenant: false })).toEqual([
      'nav.settings',
    ]);
  });
});

describe('openWithoutTenant', () => {
  it('opens the overview and the deployment level, nothing of a company', () => {
    expect(openWithoutTenant('/settings')).toBe(true);
    expect(openWithoutTenant('/settings/deployment')).toBe(true);
    expect(openWithoutTenant(LANDING_WITHOUT_TENANT)).toBe(true);
    expect(openWithoutTenant('/settings/deployment/look')).toBe(true);
    expect(openWithoutTenant('/settings/company')).toBe(false);
    expect(openWithoutTenant('/settings/company/members')).toBe(false);
    expect(openWithoutTenant('/settings/deploymentX')).toBe(false);
    expect(openWithoutTenant('/')).toBe(false);
  });
});
