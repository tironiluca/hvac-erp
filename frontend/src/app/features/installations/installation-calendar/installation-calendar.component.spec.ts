import { CdkDragDrop } from '@angular/cdk/drag-drop';
import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { FormControl } from '@angular/forms';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, Subject, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Installer } from '../../../core/models/lookup.model';
import { Appointment, RescheduleAppointmentRequest } from '../../../core/models/appointment.model';
import { AuthService } from '../../../core/services/auth.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { AppointmentsService } from '../../../core/services/appointments.service';
import { CalendarRealtimeService } from '../../../core/services/calendar-realtime.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { toLocalDateTimeIso } from '../../../core/utils/date.util';
import { anInstaller } from '../../../testing/api-fixtures';
import { InstallationCalendarComponent } from './installation-calendar.component';
import { VisitInstallerDialogComponent } from './visit-installer-dialog.component';

const CENTRE = { id: 1, name: 'Centre' };
const AIRPORT = { id: 2, name: 'Airport' };

const PEOPLE = [
  anInstaller({ id: 1, name: 'Anna', crew: 1, storeId: CENTRE.id }),
  anInstaller({ id: 2, name: 'Bruno', crew: 1, storeId: AIRPORT.id }),
  anInstaller({ id: 3, name: 'Carla', crew: 2 }),
  anInstaller({ id: 4, name: 'Dario', crew: 2, active: false }),
];

describe('InstallationCalendarComponent', () => {
  const today = toLocalDateTimeIso(new Date()).slice(0, 10);

  const job = (id: number, storeId: number, installerIds: number[]): Appointment => ({
    id,
    type: 'Installation',
    storeId,
    jobId: id,
    reference: `Q-${id}`,
    clientName: `Client ${id}`,
    city: null,
    date: `${today}T00:00:00`,
    slot: 'Morning',
    notes: null,
    rowVersion: '1',
    installers: installerIds.map((i) => ({ id: i, name: PEOPLE.find((p) => p.id === i)!.name })),
  });
  /** A repair visit: a day, sometimes stored with a time, and no time band. */
  const visit = (id: number, storeId: number, installerIds: number[]): Appointment => ({
    ...job(id, storeId, installerIds),
    type: 'Repair',
    jobId: 45,
    reference: '#45',
    date: `${today}T15:30:00Z`,
    slot: null,
  });

  /** The planner's answer to a dialog: whether to book someone twice, or who goes on a visit. */
  let answer: unknown = false;

  function setup(jobs: Appointment[], stores = [CENTRE, AIRPORT], people: Installer[] = PEOPLE) {
    const reschedule = vi.fn((id: number, request: RescheduleAppointmentRequest) =>
      of({ ...jobs.find((j) => j.id === id)!, ...request } as unknown as Appointment),
    );
    const error = vi.fn();
    const changed$ = new Subject<Appointment>();
    const deleted$ = new Subject<number>();
    const open = vi.fn((..._: unknown[]) => ({ afterClosed: () => of(answer) }));
    TestBed.configureTestingModule({
      imports: [
        InstallationCalendarComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: { installations: { calendar: { crew: 'Crew {{n}}' } } } },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        { provide: AppointmentsService, useValue: { calendar: () => of(jobs), reschedule } },
        {
          provide: CalendarRealtimeService,
          useValue: {
            changed$,
            deleted$,
            presence: signal([]),
            connected: signal(false),
            connect: () => Promise.resolve(),
            disconnect: () => Promise.resolve(),
          },
        },
        { provide: LookupsService, useValue: { getInstallers: () => of(people) } },
        { provide: SnackbarService, useValue: { error } },
        { provide: MatDialog, useValue: { open } },
        { provide: AuthService, useValue: { currentUser: signal(null), currentSession: signal(null) } },
        {
          provide: CurrentUserService,
          useValue: {
            stores: signal(stores),
            currentStore: signal(stores.length === 1 ? stores[0] : null),
            listStores: signal(stores.length === 1 ? [] : stores),
          },
        },
      ],
    });
    const fixture = TestBed.createComponent(InstallationCalendarComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const calendar = fixture.componentInstance as unknown as {
      onWeekDrop(event: CdkDragDrop<unknown>): void;
      canEnter(drag: unknown, list: unknown): boolean;
      openDetail(item: Appointment): void;
      typeFilter: FormControl<string | null>;
      setView(mode: string): void;
    };
    const drop = (item: Appointment, laneId: string, slot: string | null = 'Morning') =>
      calendar.onWeekDrop({
        previousContainer: {},
        container: { data: { dayKey: today, laneId, slot } },
        item: { data: item },
      } as unknown as CdkDragDrop<unknown>);
    const heads = () =>
      [...el.querySelectorAll('.cal__lanehead')].map((h) => h.textContent!.replace(/\s+/g, ' ').trim());
    /** The head of the row an appointment is in: the last head before it in the grid. */
    const rowOf = (client: string) => {
      const cells = [...el.querySelectorAll('.cal__lanehead, .cal__cell')];
      const at = cells.findIndex((c) => c.matches('.cal__cell') && c.textContent!.includes(client));
      const head = cells.slice(0, at).filter((c) => c.matches('.cal__lanehead')).at(-1);
      return head?.textContent!.replace(/\s+/g, ' ').trim();
    };
    return { fixture, el, calendar, drop, heads, rowOf, reschedule, error, open, changed$, deleted$ };
  }

  it('gives each store its own row for a crew number two stores share', () => {
    const { heads } = setup([]);
    expect(heads()).toEqual([
      'Crew 1 Centre',
      'Crew 1 Airport',
      'Crew 2',
      'installations.calendar.noCrewLane',
    ]);
  });

  it('shows the crews of the one store in view, without naming it', () => {
    expect(setup([], [CENTRE]).heads()).toEqual([
      'Crew 1',
      'Crew 2',
      'installations.calendar.noCrewLane',
    ]);
  });

  it('puts the crew of the row on the job, without who no longer works', () => {
    const item = job(10, CENTRE.id, [1]);
    const { drop, reschedule } = setup([item]);
    drop(item, '2');
    expect(reschedule).toHaveBeenCalledWith(10, expect.objectContaining({ installerIds: [3] }));
  });

  it('leaves a job without a crew when its installer moved to another store', () => {
    // Bruno is crew 1 of the airport now: the job is not on the centre's crew 1.
    const { rowOf } = setup([job(10, CENTRE.id, [2]), job(11, AIRPORT.id, [2]), job(12, CENTRE.id, [1])]);
    expect(rowOf('Client 10')).toBe('installations.calendar.noCrewLane');
    expect(rowOf('Client 11')).toBe('Crew 1 Airport');
    expect(rowOf('Client 12')).toBe('Crew 1 Centre');
  });

  it("refuses the row of another store's crew", () => {
    const item = job(10, CENTRE.id, [1]);
    const { drop, reschedule, error } = setup([item]);
    drop(item, '1@2');
    expect(reschedule).not.toHaveBeenCalled();
    expect(error).toHaveBeenCalledWith('installations.calendar.crewOfAnotherStore');
  });

  it('keeps whoever is on the job when it only changes time', () => {
    const item = job(10, CENTRE.id, [3, 4]);
    const { drop, reschedule } = setup([item]);
    drop(item, '2', 'Afternoon');
    expect(reschedule).toHaveBeenCalledWith(
      10,
      expect.objectContaining({ installerIds: [3, 4], slot: 'Afternoon' }),
    );
  });

  it.each([
    [false, 'Crew 1 Centre'],
    [true, 'Crew 2'],
  ])('asks before booking someone twice, and leaves the card where it ends up (goes ahead: %s)', (goAhead, row) => {
    answer = goAhead;
    const item = job(10, CENTRE.id, [1]);
    const { fixture, drop, rowOf, reschedule, error } = setup([item]);
    const booked = () => new HttpErrorResponse({ status: 409, error: { conflicts: [{ installerName: 'Carla' }] } });
    reschedule.mockImplementation((_, request) =>
      request.acceptConflicts
        ? of({ ...item, installers: [{ id: 3, name: 'Carla' }] })
        : throwError(booked),
    );

    drop(item, '2');
    fixture.detectChanges();

    expect(reschedule).toHaveBeenCalledTimes(goAhead ? 2 : 1);
    expect(rowOf('Client 10')).toBe(row);
    expect(error).not.toHaveBeenCalled();
  });

  describe('repair visits', () => {
    const bandsOf = (el: HTMLElement, text: string) => {
      const cell = [...el.querySelectorAll('.cal__cell')].find((c) => c.textContent!.includes(text))!;
      return [...cell.querySelectorAll('.cal__band')].map((b) => [
        b.querySelector('.cal__band-label')!.textContent!.trim(),
        [...b.querySelectorAll('.cal__card-title')].map((c) => c.textContent!.trim()),
      ]);
    };

    it('have a band of their own in the row of their installer, under the time bands', () => {
      const { el, rowOf } = setup([job(10, CENTRE.id, [1]), visit(20, CENTRE.id, [1])]);
      expect(rowOf('Client 20')).toBe('Crew 1 Centre');
      expect(bandsOf(el, 'Client 20')).toEqual([
        ['installations.slots.Morning', ['Client 10']],
        ['installations.slots.Afternoon', []],
        ['installations.calendar.types.Repair', ['Client 20']],
      ]);
    });

    it('stay apart from a full day', () => {
      const { el } = setup([{ ...job(10, CENTRE.id, [1]), slot: 'FullDay' }, visit(20, CENTRE.id, [1])]);
      expect(bandsOf(el, 'Client 20')).toEqual([
        ['installations.slots.FullDay', ['Client 10']],
        ['installations.calendar.types.Repair', ['Client 20']],
      ]);
    });

    it('are shown alone, or left out, by the type filter', () => {
      const { fixture, el, calendar } = setup([job(10, CENTRE.id, [1]), visit(20, CENTRE.id, [1])]);
      const titles = () => [...el.querySelectorAll('.cal__card-title')].map((c) => c.textContent!.trim());
      calendar.typeFilter.setValue('Repair');
      fixture.detectChanges();
      expect(titles()).toEqual(['Client 20']);
      calendar.typeFilter.setValue('Installation');
      fixture.detectChanges();
      expect(titles()).toEqual(['Client 10']);
    });

    it('go to the one installer of the row they are dropped on, whichever band, without a time', () => {
      const item = visit(20, CENTRE.id, [1]);
      const { drop, reschedule, open } = setup([item]);
      drop(item, '2', 'Afternoon');
      expect(open).not.toHaveBeenCalled();
      expect(reschedule).toHaveBeenCalledWith(20, expect.objectContaining({ slot: null, installerIds: [3] }));
    });

    it('do not move when dropped on another band of the same day and row', () => {
      const item = visit(20, CENTRE.id, [1]);
      const { drop, reschedule } = setup([item]);
      drop(item, '1@1', 'Afternoon');
      expect(reschedule).not.toHaveBeenCalled();
    });

    it.each([
      [[5], [[5]]],
      [undefined, []],
    ])('ask who of a larger crew goes (%s)', (chosen, sent) => {
      answer = chosen;
      const item = visit(20, CENTRE.id, [1]);
      const people = [...PEOPLE, anInstaller({ id: 5, name: 'Elena', crew: 2 })];
      const { drop, reschedule, open } = setup([item], [CENTRE, AIRPORT], people);
      drop(item, '2');
      expect(open).toHaveBeenCalledWith(
        VisitInstallerDialogComponent,
        expect.objectContaining({ data: { visit: item, installers: [{ id: 3, name: 'Carla' }, { id: 5, name: 'Elena' }] } }),
      );
      expect(reschedule.mock.calls.map(([, request]) => request.installerIds)).toEqual(sent);
    });

    it('have a band that takes no installation', () => {
      const { calendar } = setup([]);
      const enters = (item: Appointment, slot: string | null) => calendar.canEnter({ data: item }, { data: { slot } });
      expect(enters(job(10, 1, []), null)).toBe(false);
      expect(enters(job(10, 1, []), 'Morning')).toBe(true);
      expect(enters(visit(20, 1, []), null)).toBe(true);
    });

    it('open their repair, an installation its own page', () => {
      const { calendar } = setup([]);
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      calendar.openDetail(visit(20, 1, []));
      calendar.openDetail(job(10, 1, []));
      expect(navigate.mock.calls.map(([to]) => to)).toEqual([['/repairs', 45], ['/installations', 10]]);
    });

    it('come and go as others book and cancel them', () => {
      const { fixture, el, changed$, deleted$ } = setup([]);
      changed$.next(visit(20, CENTRE.id, [1]));
      fixture.detectChanges();
      expect(el.querySelectorAll('.cal__card--visit').length).toBe(1);
      deleted$.next(20);
      fixture.detectChanges();
      expect(el.querySelectorAll('.cal__card').length).toBe(0);
    });

    it('come after the installations of their day in the month', () => {
      const { fixture, el, calendar } = setup([visit(20, CENTRE.id, [1]), job(10, CENTRE.id, [1])]);
      calendar.setView('month');
      fixture.detectChanges();
      expect([...el.querySelectorAll('.cal__chip-title')].map((c) => c.textContent)).toEqual(['Client 10', 'Client 20']);
      expect(el.querySelector('.cal__chip--visit .cal__chip-slot')).toBeNull();
    });
  });
});
