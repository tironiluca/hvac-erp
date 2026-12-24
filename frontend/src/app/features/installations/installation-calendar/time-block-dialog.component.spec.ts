import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FormGroup } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialog, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { NEVER, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Appointment } from '../../../core/models/appointment.model';
import { AppointmentsService } from '../../../core/services/appointments.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { anInstaller } from '../../../testing/api-fixtures';
import { TimeBlockDialogComponent } from './time-block-dialog.component';

const COURSE: Appointment = {
  id: 7,
  type: 'Block',
  storeId: 1,
  jobId: null,
  reference: null,
  clientName: null,
  city: null,
  date: '2027-01-08T00:00:00Z',
  slot: 'FullDay',
  halfDays: 4,
  notes: 'Course',
  rowVersion: 'v1',
  status: 'Planned',
  statusReason: null,
  statusAt: null,
  installers: [{ id: 4, name: 'Dario' }],
};

describe('TimeBlockDialogComponent', () => {
  const saveBlock = vi.fn();
  const deleteBlock = vi.fn();
  const close = vi.fn();
  const error = vi.fn();
  const open = vi.fn();

  function setup(block: Appointment | null, editable = true) {
    [saveBlock, deleteBlock, close, error, open].forEach((mock) => mock.mockReset());
    saveBlock.mockReturnValue(of(COURSE));
    deleteBlock.mockReturnValue(of(undefined));
    TestBed.configureTestingModule({
      imports: [
        TimeBlockDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        {
          provide: MAT_DIALOG_DATA,
          useValue: { block, storeId: 1, installers: [anInstaller({ id: 3 })], editable },
        },
        { provide: MatDialogRef, useValue: { close } },
        { provide: MatDialog, useValue: { open } },
        { provide: LookupsService, useValue: { getDaySlots: () => of([]) } },
        { provide: AppointmentsService, useValue: { saveBlock, deleteBlock } },
        { provide: SnackbarService, useValue: { error } },
      ],
    });
    const fixture = TestBed.createComponent(TimeBlockDialogComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const dialog = fixture.componentInstance as unknown as {
      form: FormGroup;
      submit(): void;
      remove(b: Appointment): void;
    };
    return {
      el,
      form: dialog.form,
      submit: () => dialog.submit(),
      remove: (b: Appointment) => dialog.remove(b),
    };
  }
  const refused = (status: number, body: object = {}) =>
    throwError(() => new HttpErrorResponse({ status, error: body }));

  it('reserves time once it is said what for, when and whose', () => {
    const { form, submit } = setup(null);
    submit();
    form.patchValue({ notes: '  ', date: new Date(2027, 0, 8), installerIds: [3] });
    submit();
    form.patchValue({ notes: ' Van service ', installerIds: [] });
    submit();
    expect(saveBlock).not.toHaveBeenCalled();

    form.patchValue({ installerIds: [3], slot: 'Afternoon' });
    submit();
    expect(saveBlock).toHaveBeenCalledExactlyOnceWith(null, {
      notes: 'Van service',
      date: '2027-01-08T00:00:00',
      slot: 'Afternoon',
      halfDays: null,
      installerIds: [3],
      rowVersion: null,
      acceptConflicts: false,
    });
    expect(close).toHaveBeenCalledExactlyOnceWith({ saved: COURSE });
  });

  it('changes what is reserved, from what it is', () => {
    const { form, submit } = setup(COURSE);
    form.patchValue({ notes: 'Course, day two' });
    submit();
    expect(saveBlock).toHaveBeenCalledWith(
      7,
      expect.objectContaining({
        notes: 'Course, day two',
        date: '2027-01-08T00:00:00',
        slot: 'FullDay',
        halfDays: 4,
        installerIds: [4],
        rowVersion: 'v1',
      }),
    );
  });

  it('stays open, with what was typed, when the planner leaves a double booking or saving fails', () => {
    const { form, submit } = setup(COURSE);
    form.patchValue({ notes: 'Fair' });
    saveBlock.mockReturnValue(refused(409, { conflicts: [{ installerName: 'Dario' }] }));
    open.mockReturnValue({ afterClosed: () => of(false) });
    submit();
    expect(open).toHaveBeenCalledTimes(1);

    saveBlock.mockReturnValue(refused(400, { detail: 'A full day is two half-days.' }));
    submit();
    expect(error).toHaveBeenCalledExactlyOnceWith('A full day is two half-days.');
    expect(close).not.toHaveBeenCalled();
    expect(form.value.notes).toBe('Fair');
  });

  it.each([404, 409])('says so when someone else removed or changed it first (%s)', (status) => {
    const { submit } = setup(COURSE);
    saveBlock.mockReturnValue(refused(status));
    submit();
    expect(close).toHaveBeenCalledExactlyOnceWith('outdated');
  });

  it('is not saved twice', () => {
    const { submit } = setup(COURSE);
    saveBlock.mockReturnValue(NEVER);
    submit();
    submit();
    expect(saveBlock).toHaveBeenCalledTimes(1);
  });

  it('is removed once confirmed', () => {
    const { remove } = setup(COURSE);
    const confirm = vi
      .spyOn(window, 'confirm')
      .mockReturnValueOnce(false)
      .mockReturnValueOnce(true);
    remove(COURSE);
    expect(deleteBlock).not.toHaveBeenCalled();
    remove(COURSE);
    expect(deleteBlock).toHaveBeenCalledExactlyOnceWith(7);
    expect(close).toHaveBeenCalledExactlyOnceWith({ removed: 7 });
    confirm.mockRestore();
  });

  it('only shows it to who cannot plan', () => {
    const { el, form } = setup(COURSE, false);
    expect(form.disabled).toBe(true);
    expect(
      [...el.querySelectorAll('mat-dialog-actions button')].map((b) => b.textContent!.trim()),
    ).toEqual(['common.close']);
  });
});
