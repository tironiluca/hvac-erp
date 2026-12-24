import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { FormGroup } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialog, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { NEVER, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { DayOff } from '../../../core/models/day-off.model';
import { DaysOffService } from '../../../core/services/days-off.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { anInstaller } from '../../../testing/api-fixtures';
import { DayOffDialogComponent } from './day-off-dialog.component';

const LEAVE: DayOff = {
  id: 7,
  installerId: 4,
  installerName: 'Dario',
  name: null,
  firstDay: '2027-02-10T00:00:00Z',
  lastDay: '2027-02-12T00:00:00Z',
  slot: null,
  everyYear: false,
};

describe('DayOffDialogComponent', () => {
  const save = vi.fn();
  const remove = vi.fn();
  const close = vi.fn();
  const error = vi.fn();
  const open = vi.fn();

  function setup(entry: DayOff | null, editable = true) {
    [save, remove, close, error, open].forEach((mock) => mock.mockReset());
    save.mockReturnValue(of(LEAVE));
    remove.mockReturnValue(of(undefined));
    TestBed.configureTestingModule({
      imports: [
        DayOffDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        {
          provide: MAT_DIALOG_DATA,
          useValue: {
            entry,
            installers: [anInstaller({ id: 3 }), anInstaller({ id: 4 })],
            editable,
          },
        },
        { provide: MatDialogRef, useValue: { close } },
        { provide: MatDialog, useValue: { open } },
        { provide: DaysOffService, useValue: { save, delete: remove } },
        { provide: SnackbarService, useValue: { error } },
      ],
    });
    const fixture = TestBed.createComponent(DayOffDialogComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const dialog = fixture.componentInstance as unknown as {
      form: FormGroup;
      submit(): void;
      remove(entry: DayOff): void;
    };
    const submit = () => {
      dialog.submit();
      fixture.detectChanges();
    };
    const labels = () => {
      fixture.detectChanges();
      return [...el.querySelectorAll('mat-label, mat-checkbox')].map((l) => l.textContent!.trim());
    };
    return {
      el,
      form: dialog.form,
      submit,
      labels,
      remove: (entry: DayOff) => dialog.remove(entry),
    };
  }
  const refused = (status: number, body: object = {}) =>
    throwError(() => new HttpErrorResponse({ status, error: body }));

  it('enters a closed day once it is said why and when', () => {
    const { form, submit, el } = setup(null);
    submit();
    expect([...el.querySelectorAll('mat-error')].map((e) => e.textContent!.trim())).toEqual([
      'daysOff.nameRequired',
      'installations.calendar.reserved.dateRequired',
    ]);
    form.patchValue({ name: ' Christmas ', firstDay: new Date(2026, 11, 25), everyYear: true });
    submit();
    expect(save).toHaveBeenCalledExactlyOnceWith(null, {
      installerId: null,
      name: 'Christmas',
      firstDay: '2026-12-25T00:00:00',
      lastDay: null,
      slot: null,
      everyYear: true,
      acceptConflicts: false,
    });
    expect(close).toHaveBeenCalledExactlyOnceWith(true);
  });

  it('enters the leave of someone, without what only a closed day has', () => {
    const { form, submit, labels } = setup(null);
    form.patchValue({
      name: 'Typed before',
      everyYear: true,
      kind: 'Leave',
      firstDay: new Date(2027, 1, 10),
      slot: 'Afternoon',
    });
    expect(labels()).toEqual([
      'installations.calendar.jobs.installer',
      'daysOff.firstDay',
      'daysOff.lastDay',
      'installations.slot',
    ]);
    submit();
    expect(save).not.toHaveBeenCalled();
    form.patchValue({ installerId: 3 });
    submit();
    expect(save).toHaveBeenCalledWith(
      null,
      expect.objectContaining({ installerId: 3, name: null, slot: 'Afternoon', everyYear: false }),
    );
  });

  it('changes what is entered; several days are off whole', () => {
    const { form, submit, labels } = setup(LEAVE);
    expect(labels()).not.toContain('installations.slot');
    form.patchValue({ slot: 'Morning' });
    submit();
    expect(save).toHaveBeenLastCalledWith(
      7,
      expect.objectContaining({
        installerId: 4,
        firstDay: '2027-02-10T00:00:00',
        lastDay: '2027-02-12T00:00:00',
        slot: null,
      }),
    );
    form.patchValue({ lastDay: new Date(2027, 1, 10) });
    submit();
    expect(save).toHaveBeenLastCalledWith(7, expect.objectContaining({ slot: 'Morning' }));
  });

  it('asks before giving leave to someone who is booked, and stays open when it fails', () => {
    const { submit } = setup(LEAVE);
    save.mockReturnValue(refused(409, { conflicts: [{ installerName: 'Dario' }] }));
    open.mockReturnValue({ afterClosed: () => of(false) });
    submit();
    expect(open).toHaveBeenCalledTimes(1);
    save.mockReturnValue(refused(400, { detail: 'The last day off is before the first.' }));
    submit();
    expect(error).toHaveBeenCalledExactlyOnceWith('The last day off is before the first.');
    expect(close).not.toHaveBeenCalled();
  });

  it('is not saved twice', () => {
    const { submit } = setup(LEAVE);
    save.mockReturnValue(NEVER);
    submit();
    submit();
    expect(save).toHaveBeenCalledTimes(1);
  });

  it('removes an entry after asking; one already gone closes too', () => {
    const { remove: removeEntry } = setup(LEAVE);
    const confirm = vi.spyOn(window, 'confirm').mockReturnValueOnce(false).mockReturnValue(true);
    removeEntry(LEAVE);
    expect(remove).not.toHaveBeenCalled();
    removeEntry(LEAVE);
    expect(close).toHaveBeenCalledExactlyOnceWith(true);
    remove.mockReturnValue(refused(404));
    removeEntry(LEAVE);
    expect(close).toHaveBeenCalledTimes(2);
    confirm.mockRestore();
  });

  it('only shows it to who does not plan', () => {
    const { el, form } = setup(LEAVE, false);
    expect(form.disabled).toBe(true);
    expect(
      [...el.querySelectorAll('mat-dialog-actions button')].map((b) => b.textContent!.trim()),
    ).toEqual(['common.close']);
  });
});
