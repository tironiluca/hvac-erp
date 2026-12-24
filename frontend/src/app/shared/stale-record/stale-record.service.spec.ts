import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { StaleRecordDialogComponent, StaleRecordDialogData } from './stale-record-dialog.component';
import { StaleRecordService } from './stale-record.service';

const refused = (body: object) =>
  throwError(() => new HttpErrorResponse({ status: 409, error: body }));
const changedTo = (rowVersion: string) =>
  refused({ changed: { by: 'anna', at: '2026-03-02T09:00:00Z', rowVersion } });

describe('StaleRecordService', () => {
  function setup(...answers: (string | undefined)[]) {
    const open = vi.fn(() => ({ afterClosed: () => of(answers.shift()) }));
    TestBed.configureTestingModule({ providers: [{ provide: MatDialog, useValue: { open } }] });
    const [next, error, reload] = [vi.fn(), vi.fn(), vi.fn()];
    const run = (save: (rowVersion: string | undefined) => Observable<string>) =>
      TestBed.inject(StaleRecordService)
        .saving(save, 'v1', { link: ['/quotes', 5], reload })
        .subscribe({ next, error });
    return { run, open, next, error, reload };
  }

  it('saves without asking when nobody else did', () => {
    const { run, open, next } = setup();
    const save = vi.fn(() => of('saved'));
    run(save);
    expect(save.mock.calls).toEqual([['v1']]);
    expect(next).toHaveBeenCalledWith('saved');
    expect(open).not.toHaveBeenCalled();
  });

  it('replaces the edit it told of, and asks again about one made while deciding', () => {
    const { run, open, next } = setup('replace', 'replace');
    const save = vi.fn((v: string | undefined) =>
      v === 'v1' ? changedTo('v2') : v === 'v2' ? changedTo('v3') : of('saved'),
    );
    run(save);
    expect(save.mock.calls).toEqual([['v1'], ['v2'], ['v3']]);
    expect(open).toHaveBeenCalledTimes(2);
    expect(next.mock.calls).toEqual([['saved']]);
  });

  it('shows the record as it is now, saving nothing', () => {
    const { run, next, reload } = setup('reload');
    run(() => changedTo('v2'));
    expect(reload).toHaveBeenCalledOnce();
    expect(next.mock.calls).toEqual([[null]]);
  });

  it('leaves everything as typed when the dialog is closed', () => {
    const { run, next, reload } = setup(undefined);
    run(() => changedTo('v2'));
    expect(reload).not.toHaveBeenCalled();
    expect(next.mock.calls).toEqual([[null]]);
  });

  it('leaves other refusals to the caller', () => {
    const { run, open, error } = setup();
    run(() => refused({ detail: 'The code is in use.' }));
    expect(open).not.toHaveBeenCalled();
    expect(error).toHaveBeenCalledOnce();
  });
});

describe('StaleRecordDialogComponent', () => {
  function render(data: Partial<StaleRecordDialogData>) {
    TestBed.configureTestingModule({
      imports: [
        StaleRecordDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: { staleRecord: { by: '{{who}} saved it on {{at}}' } } },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        {
          provide: MAT_DIALOG_DATA,
          useValue: {
            change: { by: 'anna', at: '2026-03-02T09:00:00', rowVersion: 'v2' },
            link: ['/quotes', 5],
            canReplace: true,
            ...data,
          },
        },
      ],
    });
    const fixture = TestBed.createComponent(StaleRecordDialogComponent);
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('says who saved it and when, with a way to look at it', () => {
    const el = render({});
    expect(el.textContent).toContain('anna saved it on 2 Mar 2026, 09:00');
    expect(el.querySelector('a')!.getAttribute('href')).toBe('/quotes/5');
    expect(el.querySelectorAll('button').length).toBe(3);
  });

  it('offers no way over the edit where there is none, and copes with not knowing whose it was', () => {
    const el = render({ canReplace: false, change: { by: null, at: null, rowVersion: 'v2' } });
    expect(el.textContent).toContain('staleRecord.bySomeone');
    expect(el.textContent).toContain('staleRecord.notDone');
    expect(el.querySelectorAll('button').length).toBe(2);
  });
});
