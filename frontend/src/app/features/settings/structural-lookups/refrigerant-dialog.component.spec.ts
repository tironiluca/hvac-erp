import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { PlatformLookupsService } from '../../../core/services/platform-lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { RefrigerantDialogComponent } from './refrigerant-dialog.component';

describe('RefrigerantDialogComponent', () => {
  function setup(reply: () => unknown = () => of({ code: 'R999' })) {
    const createRefrigerant = vi.fn(reply);
    const close = vi.fn();
    const error = vi.fn();
    TestBed.configureTestingModule({
      imports: [
        RefrigerantDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: MatDialogRef, useValue: { close } },
        { provide: PlatformLookupsService, useValue: { createRefrigerant } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error } },
      ],
    });
    const fixture = TestBed.createComponent(RefrigerantDialogComponent);
    fixture.detectChanges();
    const dialog = fixture.componentInstance as unknown as {
      form: RefrigerantDialogComponent['form'];
      submit(): void;
    };
    return { createRefrigerant, close, error, dialog };
  }

  it('needs a designation and a warming potential, and names the gas by its designation', () => {
    const { dialog, createRefrigerant, close } = setup();
    dialog.submit();
    dialog.form.patchValue({ code: '32', gwp: 5 });
    dialog.submit();
    expect(createRefrigerant).not.toHaveBeenCalled();

    dialog.form.patchValue({ code: ' R-999 ', safetyClass: ' ' });
    dialog.submit();

    expect(createRefrigerant).toHaveBeenCalledWith({
      code: 'R-999',
      label: 'R-999',
      gwp: 5,
      safetyClass: null,
    });
    expect(close).toHaveBeenCalledWith({ code: 'R999' });
  });

  it('stays open and says why the API refuses', () => {
    const refusal = new HttpErrorResponse({ status: 409, error: { detail: 'Already there.' } });
    const { dialog, close, error } = setup(() => throwError(() => refusal));
    dialog.form.patchValue({ code: 'R32', gwp: 675 });
    dialog.submit();

    expect(error).toHaveBeenCalledWith('Already there.');
    expect(close).not.toHaveBeenCalled();
  });
});
