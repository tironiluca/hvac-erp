import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { CompanyDetail } from '../../../core/models/admin.model';
import { CompanySettingsComponent } from './company-settings.component';

const company: CompanyDetail = {
  id: 1,
  name: 'Alfa',
  legalName: 'Alfa S.r.l.',
  vatNumber: null,
  fGasCertificateNumber: 'C-1',
  fGasCertificateExpiresOn: '2030-06-30T00:00:00Z',
};

describe('CompanySettingsComponent', () => {
  let admin: { getCompany: ReturnType<typeof vi.fn>; updateCompany: ReturnType<typeof vi.fn> };
  let refresh: ReturnType<typeof vi.fn>;
  let snackbar: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };

  function setup() {
    admin = {
      getCompany: vi.fn(() => of(company)),
      updateCompany: vi.fn((request) => of({ id: 1, ...request })),
    };
    refresh = vi.fn(() => Promise.resolve(null));
    snackbar = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        CompanySettingsComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: TenantAdminService, useValue: admin },
        { provide: CurrentUserService, useValue: { refresh } },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    // The logic under test is form state and the request it sends, not the template.
    return TestBed.createComponent(CompanySettingsComponent).componentInstance as unknown as {
      form: CompanySettingsComponent['form'];
      save(): void;
      revert(): void;
    };
  }

  it('shows the stored company, untouched', () => {
    const component = setup();

    expect(component.form.getRawValue()).toEqual({
      name: 'Alfa',
      legalName: 'Alfa S.r.l.',
      vatNumber: '',
      fGasCertificateNumber: 'C-1',
      fGasCertificateExpiresOn: new Date(2030, 5, 30),
    });
    expect(component.form.pristine).toBe(true);
  });

  it('saves trimmed values, blanks as nothing, and refreshes the name shown in the switcher', () => {
    const component = setup();
    component.form.patchValue({
      name: '  Alfa Clima ',
      legalName: '   ',
      vatNumber: ' IT01234567890 ',
    });
    component.form.markAsDirty();

    component.save();

    expect(admin.updateCompany).toHaveBeenCalledWith({
      name: 'Alfa Clima',
      legalName: null,
      vatNumber: 'IT01234567890',
      fGasCertificateNumber: 'C-1',
      fGasCertificateExpiresOn: '2030-06-30T00:00:00',
    });
    expect(refresh).toHaveBeenCalled();
    expect(snackbar.success).toHaveBeenCalled();
    expect(component.form.getRawValue()).toEqual({
      name: 'Alfa Clima',
      legalName: '',
      vatNumber: 'IT01234567890',
      fGasCertificateNumber: 'C-1',
      fGasCertificateExpiresOn: new Date(2030, 5, 30),
    });
    expect(component.form.pristine).toBe(true);
  });

  it('forgets the expiry with the certificate', () => {
    const component = setup();
    component.form.patchValue({ fGasCertificateNumber: ' ' });
    component.form.markAsDirty();

    component.save();

    expect(admin.updateCompany).toHaveBeenCalledWith(
      expect.objectContaining({ fGasCertificateNumber: null, fGasCertificateExpiresOn: null }),
    );
  });

  it('sends nothing without a name or without a change', () => {
    const component = setup();
    component.save();
    component.form.patchValue({ name: '' });
    component.form.markAsDirty();
    component.save();

    expect(admin.updateCompany).not.toHaveBeenCalled();
  });

  it("keeps the edit and shows the server's reason when the name is taken", () => {
    const component = setup();
    admin.updateCompany.mockReturnValue(
      throwError(
        () =>
          new HttpErrorResponse({
            status: 409,
            error: { detail: "A company called 'Beta' already exists." },
          }),
      ),
    );
    component.form.patchValue({ name: 'Beta' });
    component.form.markAsDirty();

    component.save();

    expect(snackbar.error).toHaveBeenCalledWith("A company called 'Beta' already exists.");
    expect(component.form.controls.name.value).toBe('Beta');
    expect(refresh).not.toHaveBeenCalled();
  });

  it('reverts to the stored company', () => {
    const component = setup();
    component.form.patchValue({ name: 'Something else', vatNumber: 'IT1' });
    component.form.markAsDirty();

    component.revert();

    expect(component.form.getRawValue()).toEqual({
      name: 'Alfa',
      legalName: 'Alfa S.r.l.',
      vatNumber: '',
      fGasCertificateNumber: 'C-1',
      fGasCertificateExpiresOn: new Date(2030, 5, 30),
    });
    expect(component.form.pristine).toBe(true);
  });
});
