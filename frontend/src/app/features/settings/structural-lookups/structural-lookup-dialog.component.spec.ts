import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { StructuralLookup } from '../../../core/models/lookup.model';
import { PlatformLookupsService } from '../../../core/services/platform-lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import {
  StructuralLookupDialogComponent,
  StructuralLookupDialogData,
} from './structural-lookup-dialog.component';
import { STRUCTURAL_LOOKUPS } from './structural-lookups';

const urgent: StructuralLookup = {
  code: 'Urgent',
  label: 'Urgent',
  description: null,
  color: '#E53935',
  sortOrder: 2,
  active: true,
  required: false,
  gwp: null,
};

describe('StructuralLookupDialogComponent', () => {
  let update: ReturnType<typeof vi.fn>;
  let close: ReturnType<typeof vi.fn>;
  let error: ReturnType<typeof vi.fn>;

  function setup(row: StructuralLookup, reply = of(row), kind = STRUCTURAL_LOOKUPS[0]) {
    update = vi.fn(() => reply);
    close = vi.fn();
    error = vi.fn();
    const data: StructuralLookupDialogData = { kind, row };
    TestBed.configureTestingModule({
      imports: [
        StructuralLookupDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: MatDialogRef, useValue: { close } },
        { provide: PlatformLookupsService, useValue: { update } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error, info: vi.fn() } },
      ],
    });
    const fixture = TestBed.createComponent(StructuralLookupDialogComponent);
    fixture.detectChanges();
    return {
      fixture,
      dialog: fixture.componentInstance as unknown as {
        form: StructuralLookupDialogComponent['form'];
        submit(): void;
        pick(value: string): void;
        clearColor(): void;
        pickerValue(): string;
      },
    };
  }

  it('sends the row trimmed, blank description and colour as null, the colour in capitals', () => {
    const { dialog } = setup(urgent);
    dialog.form.patchValue({ label: '  Very urgent ', description: '  ', sortOrder: 5 });
    dialog.pick('#ff0000');
    dialog.submit();

    expect(update).toHaveBeenCalledWith('repair-statuses', 'Urgent', {
      label: 'Very urgent',
      description: null,
      color: '#FF0000',
      sortOrder: 5,
      active: true,
      gwp: null,
    });
    expect(close).toHaveBeenCalledWith(urgent);

    dialog.clearColor();
    expect(dialog.pickerValue()).toBe('#000000');
  });

  it('refuses a colour that is not #RRGGBB, an empty label and an order out of range', () => {
    const { dialog } = setup(urgent);
    for (const patch of [
      { color: 'red' },
      { label: ' ' },
      { sortOrder: 10000 },
      { sortOrder: -1 },
    ]) {
      dialog.form.reset();
      dialog.form.patchValue({ label: ' ', ...patch });
      if (!('label' in patch)) dialog.form.patchValue({ label: 'Urgent' });
      dialog.submit();
    }
    expect(update).not.toHaveBeenCalled();
  });

  it('keeps a code the application relies on offered', () => {
    const { dialog, fixture } = setup({ ...urgent, code: 'New', required: true });

    expect(dialog.form.controls.active.disabled).toBe(true);
    dialog.submit();
    expect(update.mock.calls[0][2].active).toBe(true);
    expect(fixture.nativeElement.textContent).toContain('structuralLookups.requiredHint');
  });

  it('edits the warming potential of a refrigerant, instead of a colour', () => {
    const refrigerants = STRUCTURAL_LOOKUPS.find((k) => k.refrigerants)!;
    const r32 = { ...urgent, code: 'R32', color: null, gwp: 675 };
    const { dialog, fixture } = setup(r32, of(r32), refrigerants);
    expect(fixture.nativeElement.querySelector('.lookup-color')).toBeNull();

    dialog.form.patchValue({ gwp: -1 });
    dialog.submit();
    expect(update).not.toHaveBeenCalled();

    dialog.form.patchValue({ gwp: 677 });
    dialog.submit();
    expect(update).toHaveBeenCalledWith(
      'refrigerants',
      'R32',
      expect.objectContaining({ gwp: 677 }),
    );
  });

  it('stays open and shows the reason when the API refuses', () => {
    const { dialog } = setup(
      urgent,
      throwError(() => ({ status: 400, error: { detail: 'No.' } })),
    );
    dialog.submit();

    expect(close).not.toHaveBeenCalled();
    expect(error).toHaveBeenCalled();
    expect(dialog.form.enabled).toBe(true);
  });
});
