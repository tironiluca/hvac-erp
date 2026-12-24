import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { FormGroup } from '@angular/forms';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { AttentionLimits } from '../../../core/models/admin.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { AttentionLimitsComponent } from './attention-limits.component';

const USUAL: AttentionLimits = {
  idleQuoteDays: 30,
  quoteDays: 180,
  appointmentDays: 60,
  stalledExportHours: 24,
};

describe('AttentionLimitsComponent', () => {
  function setup(save = (limits: AttentionLimits) => of(limits), modules = ['Erp']) {
    const admin = { getAttentionLimits: () => of(USUAL), updateAttentionLimits: vi.fn(save) };
    const snackbar = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        AttentionLimitsComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: TenantAdminService, useValue: admin },
        { provide: CurrentUserService, useValue: { modules: signal(new Set(modules)) } },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    const fixture = TestBed.createComponent(AttentionLimitsComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const { form } = fixture.componentInstance as unknown as { form: FormGroup };
    const type = (name: keyof AttentionLimits, value: string) => {
      const input = el.querySelectorAll('input')[Object.keys(USUAL).indexOf(name)];
      input.value = value;
      input.dispatchEvent(new Event('input'));
      fixture.detectChanges();
    };
    const button = (kind: string) => el.querySelector<HTMLButtonElement>(`button[type=${kind}]`)!;
    return { el, form, admin, snackbar, type, button };
  }

  it('saves the limits and goes back to what is saved', () => {
    const { form, admin, snackbar, type, button } = setup();
    expect(button('submit').disabled).toBe(true);
    type('idleQuoteDays', '14');
    button('submit').click();
    expect(admin.updateAttentionLimits).toHaveBeenCalledWith({ ...USUAL, idleQuoteDays: 14 });
    expect(snackbar.success).toHaveBeenCalled();

    type('appointmentDays', '5');
    button('button').click();
    expect(form.value).toEqual({ ...USUAL, idleQuoteDays: 14 });
  });

  it.each([
    ['idleQuoteDays', '0'],
    ['appointmentDays', '731'],
    ['stalledExportHours', '721'],
    ['appointmentDays', '1.5'],
    ['quoteDays', ''],
  ] as const)('takes whole numbers within reason (%s %s)', (name, value) => {
    const { type, button } = setup();
    type(name, value);
    expect(button('submit').disabled).toBe(true);
  });

  it('says at once when a quote would stop counting before it is without news', () => {
    const { el, type, button } = setup();
    type('idleQuoteDays', '180');
    expect(el.querySelector('mat-error')!.textContent).toContain('admin.attentionLimits.tooFew');
    expect(button('submit').disabled).toBe(true);
    type('quoteDays', '181');
    expect(button('submit').disabled).toBe(false);
  });

  it('leaves the orders out where there is no ERP, and keeps their limit', () => {
    const { el, admin, type, button } = setup(undefined, []);
    expect(el.querySelectorAll('input')).toHaveLength(3);
    type('appointmentDays', '10');
    button('submit').click();
    expect(admin.updateAttentionLimits).toHaveBeenCalledWith({ ...USUAL, appointmentDays: 10 });
  });

  it('says why the API refused them', () => {
    const { type, button, snackbar } = setup(() =>
      throwError(() => new HttpErrorResponse({ status: 400, error: { detail: 'Too long.' } })),
    );
    type('appointmentDays', '10');
    button('submit').click();
    expect(snackbar.error).toHaveBeenCalledWith('Too long.');
    expect(button('submit').disabled).toBe(false);
  });
});
