import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { AppointmentsService } from '../../core/services/appointments.service';
import { CurrentUserService } from '../../core/services/current-user.service';
import { SnackbarService } from '../../core/services/snackbar.service';
import { toLocalDateIso } from '../../core/utils/date.util';
import { ScheduleConflictsService } from '../schedule-conflicts/schedule-conflicts.service';
import { WithStatus } from './appointment-status';
import { AppointmentStatusMenuComponent } from './appointment-status-menu.component';
import { NotDoneDialogComponent } from './not-done-dialog.component';

const translations = TranslocoTestingModule.forRoot({
  langs: { en: {} },
  translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
});

describe('AppointmentStatusMenuComponent', () => {
  const setStatus = vi.fn();
  const error = vi.fn();
  const inDays = (days: number) => toLocalDateIso(new Date(Date.now() + days * 86_400_000));

  function setup(values: Partial<WithStatus> = {}, role = 'Sales', reason?: string) {
    [setStatus, error].forEach((mock) => mock.mockReset());
    setStatus.mockImplementation((id: number) => of({ id }));
    TestBed.configureTestingModule({
      imports: [AppointmentStatusMenuComponent, translations],
      providers: [
        { provide: AppointmentsService, useValue: { setStatus } },
        { provide: CurrentUserService, useValue: { role: signal(role) } },
        {
          provide: ScheduleConflictsService,
          useValue: { confirming: (save: (accept: boolean) => unknown) => save(false) },
        },
        { provide: SnackbarService, useValue: { error } },
        { provide: MatDialog, useValue: { open: () => ({ afterClosed: () => of(reason) }) } },
      ],
    });
    const fixture = TestBed.createComponent(AppointmentStatusMenuComponent);
    fixture.componentRef.setInput('appointment', {
      id: 5,
      date: inDays(0),
      status: 'Planned',
      statusReason: null,
      rowVersion: 'v1',
      ...values,
    });
    const changed = vi.fn();
    const outdated = vi.fn();
    fixture.componentInstance.changed.subscribe(changed);
    fixture.componentInstance.outdated.subscribe(outdated);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    /** Opens the menu: its entries, by the status they set. */
    const entries = () => {
      el.querySelector('button')!.click();
      fixture.detectChanges();
      return new Map(
        [...document.querySelectorAll<HTMLButtonElement>('.mat-mdc-menu-item')].map((b) => [
          b.textContent!.trim().split('.').at(-1),
          b,
        ]),
      );
    };
    return { el, entries, changed, outdated };
  }

  it('offers the other statuses and saves the one chosen', () => {
    const { entries, changed } = setup();
    const menu = entries();
    expect([...menu.keys()]).toEqual(['EnRoute', 'InProgress', 'Done', 'NotDone']);
    menu.get('Done')!.click();
    expect(setStatus).toHaveBeenCalledExactlyOnceWith(5, {
      status: 'Done',
      reason: null,
      rowVersion: 'v1',
      acceptConflicts: false,
    });
    expect(changed).toHaveBeenCalledWith({ id: 5 });
  });

  it('offers only to call off what is on a later day', () => {
    expect([
      ...setup({ date: inDays(2) })
        .entries()
        .keys(),
    ]).toEqual(['NotDone']);
  });

  it.each([
    ['Nobody home', 1],
    [undefined, 0],
  ])('asks why it was not done, and saves nothing without an answer (%s)', (reason, calls) => {
    setup({}, 'Sales', reason).entries().get('NotDone')!.click();
    expect(setStatus).toHaveBeenCalledTimes(calls);
    if (reason) expect(setStatus.mock.lastCall![1]).toMatchObject({ status: 'NotDone', reason });
  });

  it('says when someone else changed it first, and why it was refused', () => {
    const { entries, changed, outdated } = setup();
    const refuse = (status: number, detail: string) =>
      setStatus.mockReturnValueOnce(
        throwError(() => new HttpErrorResponse({ status, error: { detail } })),
      );
    const menu = entries();
    refuse(400, 'Not before its day');
    menu.get('Done')!.click();
    expect(error).toHaveBeenLastCalledWith('Not before its day');
    expect(outdated).not.toHaveBeenCalled();
    refuse(409, 'Changed meanwhile');
    menu.get('Done')!.click();
    expect(error).toHaveBeenLastCalledWith('appointments.status.outdated');
    expect(outdated).toHaveBeenCalledTimes(1);
    expect(changed).not.toHaveBeenCalled();
  });

  it('only shows it to who does not plan', () => {
    const { el } = setup({ status: 'NotDone', statusReason: 'Rain' }, 'Warehouse');
    expect(el.querySelector('button')).toBeNull();
    expect(el.textContent).toContain('appointments.status.NotDone');
  });
});

describe('NotDoneDialogComponent', () => {
  it('stays open until a reason is given', async () => {
    TestBed.configureTestingModule({ imports: [NotDoneDialogComponent, translations] });
    const ref = TestBed.inject(MatDialog).open<NotDoneDialogComponent, void, string>(
      NotDoneDialogComponent,
    );
    const closed = vi.fn();
    ref.afterClosed().subscribe(closed);
    const save = () => {
      document
        .querySelector<HTMLButtonElement>('hvac-not-done-dialog button[type=submit]')!
        .click();
      ref.componentRef!.changeDetectorRef.detectChanges();
    };
    const text = document.querySelector<HTMLTextAreaElement>('hvac-not-done-dialog textarea')!;
    text.value = '  ';
    text.dispatchEvent(new Event('input'));
    save();
    expect(document.querySelector('hvac-not-done-dialog mat-error')).not.toBeNull();
    text.value = ' Nobody home ';
    text.dispatchEvent(new Event('input'));
    save();
    await vi.waitFor(() => expect(closed).toHaveBeenCalledWith('Nobody home'));
  });
});
