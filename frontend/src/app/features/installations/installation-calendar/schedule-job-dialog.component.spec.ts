import { TestBed } from '@angular/core/testing';
import { FormGroup } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { UnscheduledJob } from '../../../core/models/appointment.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { ScheduleJobDialogComponent } from './schedule-job-dialog.component';

describe('ScheduleJobDialogComponent', () => {
  function setup(
    type: UnscheduledJob['type'],
    day: Date | null,
    estimatedHalfDays: number | null = null,
  ) {
    const close = vi.fn();
    TestBed.configureTestingModule({
      imports: [
        ScheduleJobDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        {
          provide: MAT_DIALOG_DATA,
          useValue: { job: { type, jobId: 1, storeId: 1, estimatedHalfDays }, day, installers: [] },
        },
        { provide: MatDialogRef, useValue: { close } },
        { provide: LookupsService, useValue: { getDaySlots: () => of([]) } },
      ],
    });
    const fixture = TestBed.createComponent(ScheduleJobDialogComponent);
    fixture.detectChanges();
    const dialog = fixture.componentInstance as unknown as { form: FormGroup; submit(): void };
    return { ...dialog, form: dialog.form, submit: () => dialog.submit(), close };
  }
  const tomorrow = new Date(new Date().setHours(24, 0, 0, 0));

  it('plans an installation with a time band and a crew, not in the past', () => {
    const { form, submit, close } = setup('Installation', null);
    submit();
    form.patchValue({ date: new Date(2020, 0, 1) });
    submit();
    expect(close).not.toHaveBeenCalled();

    form.patchValue({ date: tomorrow, slot: 'FullDay', installerIds: [1, 2] });
    submit();
    expect(close).toHaveBeenCalledWith({
      day: expect.stringMatching(/^\d{4}-\d\d-\d\d$/),
      slot: 'FullDay',
      halfDays: null,
      installerIds: [1, 2],
    });

    form.patchValue({ halfDays: 5 });
    submit();
    expect(close).toHaveBeenLastCalledWith(
      expect.objectContaining({ slot: 'FullDay', halfDays: 5 }),
    );
  });

  it.each([
    [null, 'Morning', null],
    [1, 'Morning', null],
    [2, 'FullDay', null],
    [7, 'FullDay', 7],
  ])('starts from the length its quote makes it (%s half-days)', (estimated, slot, halfDays) => {
    expect(setup('Installation', tomorrow, estimated).form.value).toMatchObject({ slot, halfDays });
  });

  it('plans a repair visit for a day, with a time and one installer or neither', () => {
    const { form, submit, close } = setup('Repair', new Date(2027, 0, 8));
    submit();
    form.patchValue({ installerId: 3, visitSlot: 'Morning' });
    submit();
    expect(close.mock.calls.map(([plan]) => plan)).toEqual([
      { day: '2027-01-08', slot: null, halfDays: null, installerIds: [] },
      { day: '2027-01-08', slot: 'Morning', halfDays: null, installerIds: [3] },
    ]);
  });
});
