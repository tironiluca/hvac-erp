import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { CompanyBranding, PortalBranding } from '../models/branding.model';
import { AuthService } from './auth.service';
import { BrandingService } from './branding.service';

const DEPLOYMENT_URL = `${environment.apiUrl}/branding`;
const CURRENT_URL = `${environment.apiUrl}/branding/current`;
const COMPANY_URL = `${environment.apiUrl}/admin/branding`;

const deployment: PortalBranding = {
  primarySeed: '#0061a4',
  tertiarySeed: '#6b5778',
  neutralSeed: '#5f5e62',
  portalTitle: 'HVAC Portal',
  logoUrl: 'https://storage.example/public/branding/logo.png',
  logoDarkUrl: null,
  faviconUrl: null,
  loginBackgroundUrl: 'https://storage.example/public/branding/bg.jpg',
  updatedAt: '2026-01-01T00:00:00Z',
  company: false,
};

const companyLook: PortalBranding = {
  primarySeed: '#aa3300',
  tertiarySeed: '#335500',
  neutralSeed: '#444444',
  portalTitle: 'Alfa Clima',
  logoUrl: 'https://storage.example/public/branding/tenants/1/logo.png',
  logoDarkUrl: null,
  faviconUrl: null,
  loginBackgroundUrl: deployment.loginBackgroundUrl,
  updatedAt: '2026-02-01T00:00:00Z',
  company: true,
};

const companyRecord: CompanyBranding = {
  customized: true,
  primarySeed: '#aa3300',
  tertiarySeed: '#335500',
  neutralSeed: '#444444',
  portalTitle: 'Alfa Clima',
  logoUrl: null,
  logoDarkUrl: null,
  faviconUrl: null,
  updatedAt: '2026-02-01T00:00:00Z',
};

describe('BrandingService', () => {
  let service: BrandingService;
  let controller: HttpTestingController;
  let user: ReturnType<typeof signal<{ id: string } | null>>;

  /** Lets effects and promise chains run. */
  const settle = async () => {
    TestBed.tick();
    await new Promise((resolve) => setTimeout(resolve));
    TestBed.tick();
  };

  function setup(signedIn: { id: string } | null) {
    user = signal<{ id: string } | null>(signedIn);
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        {
          provide: AuthService,
          useValue: { currentUser: user, whenReady: () => Promise.resolve() },
        },
      ],
    });
    service = TestBed.inject(BrandingService);
    controller = TestBed.inject(HttpTestingController);
  }

  afterEach(() => {
    controller.verify();
    TestBed.resetTestingModule();
  });

  it("shows the deployment's look, and asks for nothing else, while nobody is signed in", async () => {
    setup(null);

    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await boot;
    await settle();

    controller.expectNone(CURRENT_URL);
    expect(service.branding()).toEqual(deployment);
    expect(service.portalTitle()).toBe('HVAC Portal');
    expect(document.title).toBe('HVAC Portal');
  });

  it("starts someone already signed in on their company's look, before the first paint", async () => {
    setup({ id: 'u1' });

    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await settle();
    controller.expectOne(CURRENT_URL).flush(companyLook);
    await boot;
    await settle();

    expect(service.branding()).toEqual(companyLook);
    expect(service.deployment()).toEqual(deployment);
    expect(service.portalTitle()).toBe('Alfa Clima');
    expect(service.logoUrl()).toBe(companyLook.logoUrl);
  });

  it("keeps the deployment's look for a company without its own", async () => {
    setup({ id: 'u1' });

    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await settle();
    controller.expectOne(CURRENT_URL).flush({ ...deployment, company: false });
    await boot;

    expect(service.branding()).toEqual(deployment);
  });

  it("goes back to the deployment's look on sign-out, and fetches nothing on a token refresh", async () => {
    setup({ id: 'u1' });
    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await settle();
    controller.expectOne(CURRENT_URL).flush(companyLook);
    await boot;

    user.set({ id: 'u1' }); // a refreshed session: same person, new object
    await settle();
    controller.expectNone(CURRENT_URL);

    user.set(null);
    await settle();
    expect(service.branding()).toEqual(deployment);

    user.set({ id: 'u2' });
    await settle();
    controller.expectOne(CURRENT_URL).flush({ ...deployment, company: false });
    await settle();
    expect(service.branding()).toEqual(deployment);
  });

  it('ignores a company look that arrives after its user signed out', async () => {
    setup(null);
    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await boot;

    user.set({ id: 'u1' });
    await settle();
    const pending = controller.expectOne(CURRENT_URL);
    user.set(null);
    await settle();
    pending.flush(companyLook);
    await settle();

    expect(service.branding()).toEqual(deployment);
  });

  it("applies the company's look as soon as its Admin saves it, and drops it on a reset", async () => {
    setup(null);
    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await boot;

    service
      .updateCompany({
        primarySeed: '#aa3300',
        tertiarySeed: '#335500',
        neutralSeed: '#444444',
        portalTitle: 'Alfa Clima',
      })
      .subscribe();
    const put = controller.expectOne(COMPANY_URL);
    expect(put.request.method).toBe('PUT');
    put.flush(companyRecord);

    expect(service.branding()).toMatchObject({
      portalTitle: 'Alfa Clima',
      company: true,
      logoUrl: null,
    });
    expect(service.branding()?.loginBackgroundUrl).toBe(deployment.loginBackgroundUrl);

    service.resetCompany().subscribe();
    const reset = controller.expectOne(COMPANY_URL);
    expect(reset.request.method).toBe('DELETE');
    reset.flush(null);

    expect(service.branding()).toEqual(deployment);
  });

  it('shows a company that is not customized yet with the deployment look', async () => {
    setup(null);
    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await boot;

    service.getCompany().subscribe();
    controller
      .expectOne(COMPANY_URL)
      .flush({ ...companyRecord, customized: false, updatedAt: null });

    expect(service.branding()).toEqual(deployment);
  });

  it('previews unsaved colours over the look in use until the preview is dropped', async () => {
    setup(null);
    const boot = service.loadForBootstrap();
    controller.expectOne(DEPLOYMENT_URL).flush(deployment);
    await boot;

    service.preview({ portalTitle: 'Draft' });
    expect(service.portalTitle()).toBe('Draft');

    service.preview(null);
    expect(service.portalTitle()).toBe('HVAC Portal');
  });
});
