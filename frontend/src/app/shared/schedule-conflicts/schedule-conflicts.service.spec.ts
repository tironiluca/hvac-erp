import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialog } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ScheduleConflict } from '../../core/models/schedule-conflict.model';
import { ScheduleConflictDialogComponent } from './schedule-conflict-dialog.component';
import { ScheduleConflictsService } from './schedule-conflicts.service';

const HERE: ScheduleConflict = {
  installerId: 1,
  installerName: 'Anna',
  kind: 'Installation',
  date: '2026-12-29T00:00:00Z',
  slot: 'Morning',
  halfDays: null,
  reference: '12/1',
  clientName: 'Rossi',
  otherStoreName: null,
};
const ELSEWHERE: ScheduleConflict = {
  installerId: 2,
  installerName: 'Bruno',
  kind: 'Repair',
  date: '2026-12-29T00:00:00Z',
  slot: null,
  halfDays: null,
  reference: null,
  clientName: null,
  otherStoreName: 'Harbour',
};
const OFF: ScheduleConflict[] = [
  {
    ...HERE,
    installerId: null,
    installerName: null,
    kind: 'Holiday',
    reference: 'New Year break',
    clientName: null,
  },
  { ...HERE, kind: 'Leave', slot: 'FullDay', halfDays: 4, reference: null, clientName: null },
];
const refusal = (body: object) =>
  throwError(() => new HttpErrorResponse({ status: 409, error: body }));

describe('ScheduleConflictsService', () => {
  function setup(answer: boolean | undefined) {
    const open = vi.fn(() => ({ afterClosed: () => of(answer) }));
    TestBed.configureTestingModule({ providers: [{ provide: MatDialog, useValue: { open } }] });
    return { service: TestBed.inject(ScheduleConflictsService), open };
  }

  it('saves without asking when nobody is booked twice', () => {
    const { service, open } = setup(true);
    const save = vi.fn(() => of('saved'));
    const next = vi.fn();
    service.confirming(save).subscribe(next);
    expect(save.mock.calls).toEqual([[false]]);
    expect(next).toHaveBeenCalledWith('saved');
    expect(open).not.toHaveBeenCalled();
  });

  it('asks, then saves again accepting the double booking', () => {
    const { service, open } = setup(true);
    const save = vi.fn((accept: boolean) =>
      accept ? of('saved') : refusal({ conflicts: [HERE] }),
    );
    const next = vi.fn();
    service.confirming(save).subscribe(next);
    expect(open).toHaveBeenCalledWith(
      ScheduleConflictDialogComponent,
      expect.objectContaining({ data: [HERE] }),
    );
    expect(save.mock.calls).toEqual([[false], [true]]);
    expect(next).toHaveBeenCalledWith('saved');
  });

  it.each([false, undefined])('saves nothing when the planner does not go ahead (%s)', (answer) => {
    const { service } = setup(answer);
    const save = vi.fn(() => refusal({ conflicts: [HERE] }));
    const next = vi.fn();
    service.confirming(save).subscribe(next);
    expect(save).toHaveBeenCalledTimes(1);
    expect(next).toHaveBeenCalledWith(null);
  });

  it('passes on a 409 that is about something else', () => {
    const { service, open } = setup(true);
    const error = vi.fn();
    service.confirming(() => refusal({ detail: 'changed meanwhile' })).subscribe({ error });
    expect(error).toHaveBeenCalledWith(expect.objectContaining({ status: 409 }));
    expect(open).not.toHaveBeenCalled();
  });
});

describe('ScheduleConflictDialogComponent', () => {
  it('says who is booked for what, or off, and only where when it is in another store', () => {
    TestBed.configureTestingModule({
      imports: [
        ScheduleConflictDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: {
            en: {
              installations: { slots: { Morning: 'Morning', FullDay: 'Full day' } },
              daysOff: { kinds: { Closure: 'Company closed' } },
              scheduleConflicts: {
                Installation: 'Installation {{reference}}',
                Block: 'Reserved time: {{reference}}',
                Leave: 'On leave',
                Holiday: '{{reference}}',
                otherStore: { Repair: 'Repair visit of {{store}}' },
              },
            },
          },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        {
          provide: MAT_DIALOG_DATA,
          useValue: [
            HERE,
            ELSEWHERE,
            { ...HERE, kind: 'Block', reference: 'Van service', clientName: null },
            ...OFF,
          ],
        },
      ],
    });
    const fixture = TestBed.createComponent(ScheduleConflictDialogComponent);
    fixture.detectChanges();
    const rows = [...(fixture.nativeElement as HTMLElement).querySelectorAll('li')].map((li) =>
      li.textContent!.replace(/\s+/g, ' ').trim(),
    );
    expect(rows).toEqual([
      'Anna 29/12/2026 · Morning · Installation 12/1, Rossi',
      'Bruno 29/12/2026 · Repair visit of Harbour',
      'Anna 29/12/2026 · Morning · Reserved time: Van service',
      'Company closed 29/12/2026 · Morning · New Year break',
      'Anna 29/12/2026 · Full day – 30/12 · On leave',
    ]);
  });
});
