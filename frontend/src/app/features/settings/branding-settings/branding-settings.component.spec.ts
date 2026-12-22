import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { BrandingService } from '../../../core/services/branding.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { CompanyBranding, PortalBranding } from '../../../core/models/branding.model';
import { BrandingScope, BrandingSettingsComponent } from './branding-settings.component';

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

/** A company that has not been customized yet: the deployment's colours and its own name. */
const fresh: CompanyBranding = {
  customized: false,
  primarySeed: '#0061a4',
  tertiarySeed: '#6b5778',
  neutralSeed: '#5f5e62',
  portalTitle: 'Alfa Clima',
  logoUrl: null,
  logoDarkUrl: null,
  faviconUrl: null,
  updatedAt: null,
};

describe('BrandingSettingsComponent', () => {
  let branding: Record<string, ReturnType<typeof vi.fn>>;

  function setup(
    scope: BrandingScope,
    company: CompanyBranding = fresh,
    inUse: PortalBranding = deployment,
  ) {
    const saved = (request: object): CompanyBranding => ({
      ...company,
      ...request,
      customized: true,
    });
    branding = {
      deployment: vi.fn(() => deployment),
      branding: vi.fn(() => inUse),
      load: vi.fn(() => of(deployment)),
      update: vi.fn((request) => of({ ...deployment, ...request })),
      uploadAsset: vi.fn(() => of({ url: 'https://storage.example/public/x.png' })),
      getCompany: vi.fn(() => of(company)),
      updateCompany: vi.fn((request) => of(saved(request))),
      resetCompany: vi.fn(() => of(undefined)),
      uploadCompanyAsset: vi.fn(() =>
        of({ ...company, customized: true, logoUrl: 'https://storage.example/public/l.png' }),
      ),
      removeCompanyAsset: vi.fn(() => of({ ...company, logoUrl: null })),
      preview: vi.fn(),
      revert: vi.fn(() => of(deployment)),
    };
    TestBed.configureTestingModule({
      imports: [
        BrandingSettingsComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: BrandingService, useValue: branding },
        { provide: ActivatedRoute, useValue: { snapshot: { data: { scope } } } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error: vi.fn(), info: vi.fn() } },
      ],
    });
    // The logic under test is which look is edited and the requests it sends, not the template.
    return TestBed.createComponent(BrandingSettingsComponent).componentInstance as unknown as {
      form: BrandingSettingsComponent['form'];
      assetSlots: { kind: string }[];
      canSave: () => boolean;
      company: ReturnType<typeof signal<CompanyBranding | null>>;
      save(): void;
      onFileSelected(kind: string, event: Event): void;
      removeAsset(kind: string): void;
      useStandardLook(): void;
    };
  }

  const fileEvent = () =>
    ({
      target: { files: [new File(['x'], 'logo.png', { type: 'image/png' })], value: '' },
    }) as unknown as Event;

  afterEach(() => vi.restoreAllMocks());

  it("edits the deployment's look with its four images, the login background included", async () => {
    const component = setup('deployment');

    expect(branding['getCompany']).not.toHaveBeenCalled();
    expect(component.form.getRawValue().portalTitle).toBe('HVAC Portal');
    expect(component.assetSlots.map((s) => s.kind)).toEqual([
      'logo',
      'logo-dark',
      'favicon',
      'login-background',
    ]);

    component.form.patchValue({ portalTitle: 'New title' });
    await new Promise((resolve) => setTimeout(resolve, 150)); // the form value is debounced
    expect(branding['preview']).toHaveBeenLastCalledWith(
      expect.objectContaining({
        portalTitle: 'New title',
        loginBackgroundUrl: deployment.loginBackgroundUrl,
      }),
    );

    component.save();
    expect(branding['update']).toHaveBeenCalledWith(
      expect.objectContaining({ portalTitle: 'New title' }),
    );
    expect(branding['updateCompany']).not.toHaveBeenCalled();
  });

  it("shows the deployment's look while it is edited, even where the app shows a company's", () => {
    setup('deployment', fresh, { ...deployment, portalTitle: 'Example Clima', company: true });
    TestBed.tick();

    expect(branding['preview']).toHaveBeenLastCalledWith(
      expect.objectContaining({
        portalTitle: 'HVAC Portal',
        primarySeed: deployment.primarySeed,
        logoUrl: deployment.logoUrl,
      }),
    );
  });

  it('previews nothing until something changes where the app already shows the look being edited', () => {
    setup('deployment');
    TestBed.tick();

    expect(branding['preview']).not.toHaveBeenCalledWith(
      expect.objectContaining({ portalTitle: 'HVAC Portal' }),
    );
  });

  it("edits the company's look, starting from the deployment's colours and the company's name", () => {
    const component = setup('company');

    expect(branding['getCompany']).toHaveBeenCalled();
    expect(component.form.getRawValue()).toEqual({
      primarySeed: '#0061a4',
      tertiarySeed: '#6b5778',
      neutralSeed: '#5f5e62',
      portalTitle: 'Alfa Clima',
    });
    expect(component.assetSlots.map((s) => s.kind)).toEqual(['logo', 'logo-dark', 'favicon']);
  });

  it('saves an untouched company as is: that is what gives it its own look', () => {
    const component = setup('company');

    expect(component.canSave()).toBe(true);
    component.save();

    expect(branding['updateCompany']).toHaveBeenCalledWith({
      primarySeed: '#0061a4',
      tertiarySeed: '#6b5778',
      neutralSeed: '#5f5e62',
      portalTitle: 'Alfa Clima',
    });
    expect(branding['update']).not.toHaveBeenCalled();
    expect(component.company()?.customized).toBe(true);
    expect(component.canSave()).toBe(false);
  });

  it("uploads and removes the company's images, never the deployment's", () => {
    const component = setup('company', {
      ...fresh,
      customized: true,
      logoUrl: 'https://storage.example/public/l.png',
    });

    component.onFileSelected('logo', fileEvent());
    expect(branding['uploadCompanyAsset']).toHaveBeenCalledWith('logo', expect.any(File));
    expect(branding['uploadAsset']).not.toHaveBeenCalled();

    component.removeAsset('logo');
    expect(branding['removeCompanyAsset']).toHaveBeenCalledWith('logo');
    expect(component.company()?.logoUrl).toBeNull();
  });

  it('goes back to the standard look only once confirmed, then shows the starting point again', () => {
    const confirm = vi
      .spyOn(window, 'confirm')
      .mockReturnValueOnce(false)
      .mockReturnValueOnce(true);
    const component = setup('company', { ...fresh, customized: true });

    component.useStandardLook();
    expect(branding['resetCompany']).not.toHaveBeenCalled();

    component.useStandardLook();
    expect(confirm).toHaveBeenCalledTimes(2);
    expect(branding['resetCompany']).toHaveBeenCalled();
    expect(branding['getCompany']).toHaveBeenCalledTimes(2);
  });
});
