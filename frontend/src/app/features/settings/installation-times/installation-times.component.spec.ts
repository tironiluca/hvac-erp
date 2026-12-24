import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FormGroup } from '@angular/forms';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { InstallationTimes } from '../../../core/models/admin.model';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { InstallationTimesComponent } from './installation-times.component';

const NONE: InstallationTimes = {
  outdoorUnitHours: 0,
  indoorUnitHours: 0,
  preparedIndoorUnitHours: null,
  airOutletHours: 0,
  hoursPerDay: 8,
};

describe('InstallationTimesComponent', () => {
  function setup(save = (times: InstallationTimes) => of(times)) {
    const admin = { getInstallationTimes: () => of(NONE), updateInstallationTimes: vi.fn(save) };
    const snackbar = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        InstallationTimesComponent,
        TranslocoTestingModule.forRoot({
          langs: {
            en: {
              admin: { installationTimes: { example: '{{hours}} h, {{length}}' } },
              installations: { length: { oneAndHalf: '1½ days' } },
            },
          },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        { provide: TenantAdminService, useValue: admin },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    const fixture = TestBed.createComponent(InstallationTimesComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const { form } = fixture.componentInstance as unknown as { form: FormGroup };
    const type = (values: Partial<InstallationTimes>) => {
      form.patchValue(values);
      form.markAsDirty();
      fixture.detectChanges();
    };
    const button = (kind: string) => el.querySelector<HTMLButtonElement>(`button[type=${kind}]`)!;
    return { el, form, admin, snackbar, type, button, fixture };
  }

  it('says there is no estimate, then what the hours typed make of a small job', () => {
    const { el, type } = setup();
    expect(el.querySelector('.times__note')!.textContent).toContain('admin.installationTimes.none');
    type({ outdoorUnitHours: 2, indoorUnitHours: 3 });
    expect(el.querySelector('.times__note')!.textContent).toContain('11 h, 1½ days');
  });

  it('saves the hours, an empty prepared one as none of its own, and goes back to what is saved', () => {
    const { form, admin, snackbar, type, button } = setup();
    expect(button('submit').disabled).toBe(true);
    type({ outdoorUnitHours: 2, indoorUnitHours: 3.25 });
    button('submit').click();
    expect(admin.updateInstallationTimes).toHaveBeenCalledWith({
      ...NONE,
      outdoorUnitHours: 2,
      indoorUnitHours: 3.25,
    });
    expect(snackbar.success).toHaveBeenCalled();

    type({ outdoorUnitHours: 9 });
    button('button').click();
    expect(form.value).toEqual({ ...NONE, outdoorUnitHours: 2, indoorUnitHours: 3.25 });
  });

  it.each([
    { outdoorUnitHours: -1 },
    { indoorUnitHours: 101 },
    { airOutletHours: 1.255 },
    { hoursPerDay: 0 },
    { hoursPerDay: 25 },
  ])('takes hours within reason (%o)', (wrong) => {
    const { type, button } = setup();
    type(wrong);
    expect(button('submit').disabled).toBe(true);
  });

  it('says why the API refused them', () => {
    const { type, button, snackbar } = setup(() =>
      throwError(() => new HttpErrorResponse({ status: 400, error: { detail: 'Too long.' } })),
    );
    type({ outdoorUnitHours: 2 });
    button('submit').click();
    expect(snackbar.error).toHaveBeenCalledWith('Too long.');
    expect(button('submit').disabled).toBe(false);
  });
});
