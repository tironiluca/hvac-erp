import { CdkDragDrop } from '@angular/cdk/drag-drop';
import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { FormControl } from '@angular/forms';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, of, Subject, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Installer } from '../../../core/models/lookup.model';
import {
  Appointment,
  RescheduleAppointmentRequest,
  ScheduleJobRequest,
  UnscheduledJob,
} from '../../../core/models/appointment.model';
import { AuthService } from '../../../core/services/auth.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { AppointmentsService } from '../../../core/services/appointments.service';
import { startOfWeek } from '../../../core/services/dashboard.service';
import { DayOff } from '../../../core/models/day-off.model';
import { DaysOffService } from '../../../core/services/days-off.service';
import { CalendarRealtimeService } from '../../../core/services/calendar-realtime.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { toLocalDateIso, toLocalDateTimeIso } from '../../../core/utils/date.util';
import { anInstaller } from '../../../testing/api-fixtures';
import { InstallationCalendarComponent } from './installation-calendar.component';
import { UnscheduledJobsStore } from './unscheduled-jobs.store';
import { ScheduleJobDialogComponent } from './schedule-job-dialog.component';
import { TimeBlockDialogComponent } from './time-block-dialog.component';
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
    halfDays: null,
    notes: null,
    rowVersion: '1',
    status: 'Planned',
    statusReason: null,
    statusAt: null,
    installers: installerIds.map((i) => ({
      id: i,
      name: PEOPLE.find((p) => p.id === i)?.name ?? `#${i}`,
    })),
  });
  /** A repair visit some time that day. */
  const visit = (id: number, storeId: number, installerIds: number[]): Appointment => ({
    ...job(id, storeId, installerIds),
    type: 'Repair',
    jobId: 45,
    reference: '#45',
    date: `${today}T15:30:00Z`,
    slot: null,
  });

  /** A morning reserved without a job. */
  const block = (id: number, storeId: number, installerIds: number[]): Appointment => ({
    ...job(id, storeId, installerIds),
    type: 'Block',
    jobId: null,
    reference: null,
    clientName: null,
    notes: 'Van service',
  });

  /** A quote to install, or a repair to visit. */
  const toPlan = (
    type: UnscheduledJob['type'],
    jobId: number,
    storeId = AIRPORT.id,
  ): UnscheduledJob => ({
    type,
    jobId,
    storeId,
    reference: type === 'Repair' ? `#${jobId}` : `${jobId}/1`,
    clientName: `Waiting ${jobId}`,
    city: 'Monza',
    urgent: type === 'Repair',
    since: '2026-12-01T09:00:00Z',
    description: type === 'Repair' ? 'No heating' : null,
    estimatedHalfDays: null,
  });

  /** The planner's answer to a dialog: whether to book someone twice, or who goes on a visit. */
  let answer: unknown = false;

  function setup(
    jobs: Appointment[],
    stores = [CENTRE, AIRPORT],
    people: Installer[] = PEOPLE,
    waiting: UnscheduledJob[] = [],
    role = 'Sales',
    daysOff: () => Observable<DayOff[]> = () => of([]),
  ) {
    const unscheduled = vi.fn((_: object) =>
      of({ items: waiting, total: waiting.length, page: 1, size: 25 }),
    );
    const schedule = vi.fn((request: ScheduleJobRequest) =>
      of({
        ...job(900, waiting.find((w) => w.jobId === request.jobId)!.storeId, request.installerIds),
        ...{
          type: request.type,
          jobId: request.jobId,
          slot: request.slot,
          clientName: `Waiting ${request.jobId}`,
        },
      } as Appointment),
    );
    const success = vi.fn();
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
        {
          provide: AppointmentsService,
          useValue: { calendar: () => of(jobs), reschedule, unscheduled, schedule },
        },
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
        { provide: DaysOffService, useValue: { calendar: daysOff } },
        {
          provide: LookupsService,
          useValue: { getInstallers: () => of(people), getDaySlots: () => of([]) },
        },
        { provide: SnackbarService, useValue: { error, success } },
        { provide: MatDialog, useValue: { open } },
        {
          provide: AuthService,
          useValue: { currentUser: signal(null), currentSession: signal(null) },
        },
        {
          provide: CurrentUserService,
          useValue: {
            role: signal(role),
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
      onMonthDrop(event: CdkDragDrop<unknown>): void;
      canEnter(drag: unknown, list: unknown): boolean;
      openDetail(item: Appointment): void;
      reserve(): void;
      typeFilter: FormControl<string | null>;
      setView(mode: string): void;
      installerFilter: FormControl<number[]>;
      crewFilter: FormControl<string | null>;
    };
    const drop = (
      item: Appointment | UnscheduledJob,
      laneId: string,
      slot: string | null = 'Morning',
    ) =>
      calendar.onWeekDrop({
        previousContainer: {},
        container: { data: { dayKey: today, laneId, slot } },
        item: { data: item },
      } as unknown as CdkDragDrop<unknown>);
    const heads = () =>
      [...el.querySelectorAll('.cal__lanehead')].map((h) =>
        h.textContent!.replace(/\s+/g, ' ').trim(),
      );
    /** The head of the row an appointment is in: the last head before it in the grid. */
    const rowOf = (client: string) => {
      const cells = [...el.querySelectorAll('.cal__lanehead, .cal__cell')];
      const at = cells.findIndex((c) => c.matches('.cal__cell') && c.textContent!.includes(client));
      const head = cells
        .slice(0, at)
        .filter((c) => c.matches('.cal__lanehead'))
        .at(-1);
      return head?.textContent!.replace(/\s+/g, ' ').trim();
    };
    return {
      fixture,
      el,
      calendar,
      drop,
      heads,
      rowOf,
      reschedule,
      error,
      open,
      changed$,
      deleted$,
      unscheduled,
      schedule,
      success,
    };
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
    const { rowOf } = setup([
      job(10, CENTRE.id, [2]),
      job(11, AIRPORT.id, [2]),
      job(12, CENTRE.id, [1]),
    ]);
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
  ])(
    'asks before booking someone twice, and leaves the card where it ends up (goes ahead: %s)',
    (goAhead, row) => {
      answer = goAhead;
      const item = job(10, CENTRE.id, [1]);
      const { fixture, drop, rowOf, reschedule, error } = setup([item]);
      const booked = () =>
        new HttpErrorResponse({ status: 409, error: { conflicts: [{ installerName: 'Carla' }] } });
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
    },
  );

  describe('days off', () => {
    const off = (values: Partial<DayOff>): DayOff => ({
      id: 1,
      installerId: null,
      installerName: null,
      name: null,
      firstDay: `${today}T00:00:00Z`,
      lastDay: `${today}T00:00:00Z`,
      slot: null,
      everyYear: false,
      ...values,
    });
    const OFF = [
      off({ name: 'Stocktaking', slot: 'Morning' }),
      off({ id: 2, installerId: 1, installerName: 'Anna' }),
      off({ id: 3, installerId: 3, installerName: 'Carla' }),
    ];
    const notes = (el: HTMLElement) =>
      [...el.querySelectorAll('hvac-day-off-note .off')].map((n) =>
        [...n.childNodes]
          .map((c) => c.textContent!.trim())
          .filter(Boolean)
          .join(': '),
      );
    const withDaysOff = (stores?: (typeof CENTRE)[]) =>
      setup([], stores, PEOPLE, [], 'Sales', () => of(OFF));

    it('says over the day why the company is closed and who is on leave', () => {
      expect(notes(withDaysOff().el)).toEqual([
        'event_busy: Stocktaking (installations.slots.morning)',
        'person_off: daysOff.away',
      ]);
    });

    it('counts who is on leave in the month, and names them to who asks', () => {
      const { el, fixture, calendar } = withDaysOff();
      calendar.setView('month');
      fixture.detectChanges();
      expect(notes(el)).toEqual([
        'event_busy: Stocktaking (installations.slots.morning)',
        'person_off: 2',
      ]);
      expect(el.querySelector('.off[role=img]')!.getAttribute('aria-label')).toBe('daysOff.away');
    });

    it('leaves out the leave of who is not in view, never a closed day', () => {
      const count = (el: HTMLElement) => notes(el).at(-1);
      const { el, fixture, calendar } = withDaysOff([AIRPORT]);
      calendar.setView('month');
      fixture.detectChanges();
      expect(count(el)).toBe('person_off: 1'); // Anna works for the other store

      calendar.crewFilter.setValue('1@2');
      fixture.detectChanges();
      expect(notes(el)).toEqual(['event_busy: Stocktaking (installations.slots.morning)']);
      calendar.crewFilter.setValue('2');
      fixture.detectChanges();
      expect(count(el)).toBe('person_off: 1');
      calendar.installerFilter.setValue([2]);
      fixture.detectChanges();
      expect(notes(el)).toHaveLength(1);
    });

    it('shows the plan when they cannot be read', () => {
      const { el, rowOf } = setup([job(10, CENTRE.id, [1])], undefined, PEOPLE, [], 'Sales', () =>
        throwError(() => new Error()),
      );
      expect(notes(el)).toEqual([]);
      expect(rowOf('Client 10')).toBe('Crew 1 Centre');
    });
  });

  describe('repair visits', () => {
    const bandsOf = (el: HTMLElement, text: string) => {
      const cell = [...el.querySelectorAll('.cal__cell')].find((c) =>
        c.textContent!.includes(text),
      )!;
      return [...cell.querySelectorAll('.cal__band')].map((b) => [
        b.querySelector('.cal__band-label')!.textContent!.trim(),
        [...b.querySelectorAll('.cal__card-title')].map((c) => c.textContent!.trim()),
      ]);
    };

    it('without a time have a band of their own in the row of their installer, under the time bands', () => {
      const { el, rowOf } = setup([job(10, CENTRE.id, [1]), visit(20, CENTRE.id, [1])]);
      expect(rowOf('Client 20')).toBe('Crew 1 Centre');
      expect(bandsOf(el, 'Client 20')).toEqual([
        ['installations.slots.Morning', ['Client 10']],
        ['installations.slots.Afternoon', []],
        ['installations.anyTime', ['Client 20']],
      ]);
    });

    it('with a time are in its band', () => {
      const { el } = setup([
        job(10, CENTRE.id, [1]),
        { ...visit(20, CENTRE.id, [1]), slot: 'Afternoon' },
      ]);
      expect(bandsOf(el, 'Client 20')).toEqual([
        ['installations.slots.Morning', ['Client 10']],
        ['installations.slots.Afternoon', ['Client 20']],
      ]);
    });

    it('stay apart from a full day', () => {
      const { el } = setup([
        { ...job(10, CENTRE.id, [1]), slot: 'FullDay' },
        visit(20, CENTRE.id, [1]),
      ]);
      expect(bandsOf(el, 'Client 20')).toEqual([
        ['installations.slots.FullDay', ['Client 10']],
        ['installations.anyTime', ['Client 20']],
      ]);
    });

    it('are shown alone, or left out, by the type filter', () => {
      const { fixture, el, calendar } = setup([job(10, CENTRE.id, [1]), visit(20, CENTRE.id, [1])]);
      const titles = () =>
        [...el.querySelectorAll('.cal__card-title')].map((c) => c.textContent!.trim());
      calendar.typeFilter.setValue('Repair');
      fixture.detectChanges();
      expect(titles()).toEqual(['Client 20']);
      calendar.typeFilter.setValue('Installation');
      fixture.detectChanges();
      expect(titles()).toEqual(['Client 10']);
    });

    it.each([
      [null, 'Afternoon', 'Afternoon'],
      ['Morning', null, null],
      // A full day is all the cell of a crew that is out offers: it says nothing about the visit.
      ['Morning', 'FullDay', 'Morning'],
      [null, 'FullDay', null],
    ] as const)(
      'go to the one installer of the row, at the time of the band (%s on %s: %s)',
      (slot, band, time) => {
        const item: Appointment = { ...visit(20, CENTRE.id, [1]), slot };
        const { drop, reschedule, open } = setup([item]);
        drop(item, '2', band);
        expect(open).not.toHaveBeenCalled();
        expect(reschedule).toHaveBeenCalledWith(
          20,
          expect.objectContaining({ slot: time, installerIds: [3] }),
        );
      },
    );

    it('do not move when dropped where they are', () => {
      const item = visit(20, CENTRE.id, [1]);
      const { drop, reschedule } = setup([item]);
      drop(item, '1@1', 'FullDay');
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
        expect.objectContaining({
          data: {
            visit: item,
            installers: [
              { id: 3, name: 'Carla' },
              { id: 5, name: 'Elena' },
            ],
          },
        }),
      );
      expect(reschedule.mock.calls.map(([, request]) => request.installerIds)).toEqual(sent);
    });

    it('have a band that takes no installation', () => {
      const { calendar } = setup([]);
      const enters = (item: Appointment, slot: string | null) =>
        calendar.canEnter({ data: item }, { data: { slot } });
      expect(enters(job(10, 1, []), null)).toBe(false);
      expect(enters(job(10, 1, []), 'Morning')).toBe(true);
      expect(enters(visit(20, 1, []), null)).toBe(true);
    });

    it('open their repair, an installation its own page', () => {
      const { calendar } = setup([]);
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      calendar.openDetail(visit(20, 1, []));
      calendar.openDetail(job(10, 1, []));
      expect(navigate.mock.calls.map(([to]) => to)).toEqual([
        ['/repairs', 45],
        ['/installations', 10],
      ]);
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
      expect([...el.querySelectorAll('.cal__chip-title')].map((c) => c.textContent)).toEqual([
        'Client 10',
        'Client 20',
      ]);
      expect(el.querySelector('.cal__chip--visit .cal__chip-slot')).toBeNull();
    });
  });

  describe('reserved time', () => {
    const titles = (el: HTMLElement) =>
      [...el.querySelectorAll('.cal__card-title, .cal__chip-title')].map((c) =>
        c.textContent!.trim(),
      );

    it('is in the row of its installer, called by what it is for, and opens from the keyboard', () => {
      const { el, rowOf, open } = setup([block(30, CENTRE.id, [1])]);
      expect(rowOf('Van service')).toBe('Crew 1 Centre');
      const title = el.querySelector<HTMLButtonElement>('.cal__card--block button')!;
      title.click();
      expect(open).toHaveBeenCalledExactlyOnceWith(
        TimeBlockDialogComponent,
        expect.objectContaining({
          data: expect.objectContaining({
            block: block(30, CENTRE.id, [1]),
            storeId: CENTRE.id,
            editable: true,
          }),
        }),
      );
    });

    it('is shown alone by the type filter, which leaves the jobs to plan as they are', () => {
      const { fixture, el, calendar, unscheduled } = setup([
        job(10, CENTRE.id, [1]),
        block(30, CENTRE.id, [1]),
      ]);
      calendar.typeFilter.setValue('Block');
      fixture.detectChanges();
      expect(titles(el)).toEqual(['Van service']);
      calendar.setView('month');
      fixture.detectChanges();
      expect(titles(el)).toEqual(['Van service']);
      expect(unscheduled).toHaveBeenLastCalledWith(expect.objectContaining({ type: null }));
    });

    it('moves to another time as it is, and asks whose it is on the row of a larger crew', () => {
      const item = block(30, CENTRE.id, [1]);
      const people = [...PEOPLE, anInstaller({ id: 5, name: 'Elena', crew: 2 })];
      const { drop, reschedule, open } = setup([item], [CENTRE, AIRPORT], people);
      drop(item, '1@1', 'Afternoon');
      expect(reschedule).toHaveBeenCalledExactlyOnceWith(
        30,
        expect.objectContaining({ slot: 'Afternoon', installerIds: [1] }),
      );
      expect(open).not.toHaveBeenCalled();

      drop(item, '2', 'FullDay');
      expect(reschedule).toHaveBeenCalledTimes(1);
      const [, { data }] = open.mock.calls[0] as unknown as [
        unknown,
        { data: { block: Appointment } },
      ];
      expect(data.block).toMatchObject({
        id: 30,
        slot: 'FullDay',
        rowVersion: '1',
        installers: [{ id: 3 }, { id: 5 }],
      });
    });

    it('is made in the one store in view, and appears', () => {
      answer = { saved: block(31, CENTRE.id, [1]) };
      const { fixture, el, calendar, open } = setup([], [CENTRE]);
      calendar.reserve();
      fixture.detectChanges();
      expect(open).toHaveBeenCalledWith(
        TimeBlockDialogComponent,
        expect.objectContaining({
          data: expect.objectContaining({ block: null, storeId: CENTRE.id }),
        }),
      );
      expect(titles(el)).toEqual(['Van service']);
    });

    it('waits for a store to be chosen when several are in view', () => {
      const { calendar, open, error } = setup([]);
      calendar.reserve();
      expect(open).not.toHaveBeenCalled();
      expect(error).toHaveBeenCalledWith(expect.stringContaining('chooseStore'));
    });

    it('disappears when it is removed', () => {
      answer = { removed: 30 };
      const { fixture, el, calendar } = setup([block(30, CENTRE.id, [1])]);
      calendar.openDetail(block(30, CENTRE.id, [1]));
      fixture.detectChanges();
      expect(titles(el)).toEqual([]);
    });

    it('is only shown to who cannot plan', () => {
      const { el, calendar, open } = setup(
        [block(30, CENTRE.id, [1])],
        [CENTRE],
        PEOPLE,
        [],
        'Installer',
      );
      expect(el.textContent).not.toContain('reserved.new');
      calendar.openDetail(block(30, CENTRE.id, [1]));
      expect(open).toHaveBeenCalledWith(
        TimeBlockDialogComponent,
        expect.objectContaining({ data: expect.objectContaining({ editable: false }) }),
      );
    });
  });

  describe('longer work', () => {
    /** A day of the week in view, from its Monday. */
    const dayAt = (n: number) => {
      const day = startOfWeek(new Date(), 1);
      day.setDate(day.getDate() + n);
      return toLocalDateIso(day);
    };
    const long = (over: Partial<Appointment> = {}): Appointment => ({
      ...job(10, CENTRE.id, [1]),
      date: `${dayAt(1)}T00:00:00`,
      slot: 'Afternoon',
      halfDays: 4,
      ...over,
    });
    /** Per day of the week view: the band the card is in and which day of the job it is. */
    const week = (el: HTMLElement) =>
      [...el.querySelectorAll('.cal__cell')].slice(0, 7).map((cell) => {
        const band = cell.querySelector('.cal__card')?.closest('.cal__band');
        return band ? band.querySelector('.cal__band-label')!.textContent!.trim() : null;
      });

    it('is on each day it takes, in the time band it takes of it, and counts once', () => {
      const { el, fixture, calendar } = setup([long()]);
      expect(week(el)).toEqual([
        null,
        'installations.slots.Afternoon',
        'installations.slots.FullDay',
        'installations.slots.Morning',
        null,
        null,
        null,
      ]);
      const { totalVisible } = fixture.componentInstance as unknown as { totalVisible(): number };
      expect(totalVisible()).toBe(1);

      calendar.setView('month');
      fixture.detectChanges();
      expect([...el.querySelectorAll('.cal__chip-slot')].map((s) => s.textContent)).toHaveLength(3);
      expect(totalVisible()).toBe(1);
    });

    it('shows the days in view of what began before', () => {
      const { el } = setup([long({ date: `${dayAt(-1)}T00:00:00`, slot: 'FullDay', halfDays: 4 })]);
      expect(week(el)).toEqual(['installations.slots.FullDay', null, null, null, null, null, null]);
    });

    it('is moved by its first day, and keeps its length', () => {
      const item = long();
      const { el, calendar, fixture, reschedule } = setup([item]);
      reschedule.mockReturnValue(new Subject<Appointment>()); // still saving
      expect(
        [...el.querySelectorAll('.cal__card')].map((c) =>
          c.classList.contains('cdk-drag-disabled'),
        ),
      ).toEqual([false, true, true]);

      calendar.onWeekDrop({
        previousContainer: {},
        container: { data: { dayKey: dayAt(3), laneId: '1@1', slot: 'Morning' } },
        item: { data: item },
      } as unknown as CdkDragDrop<unknown>);
      fixture.detectChanges();
      expect(reschedule).toHaveBeenCalledWith(10, {
        date: `${dayAt(3)}T00:00:00`,
        slot: 'Morning',
        installerIds: [1],
        rowVersion: '1',
        acceptConflicts: false,
      });
      // A morning that goes on is a full day.
      expect(week(el)).toEqual([
        null,
        null,
        null,
        'installations.slots.FullDay',
        'installations.slots.FullDay',
        null,
        null,
      ]);
    });
  });

  describe('jobs to plan', () => {
    const quote = toPlan('Installation', 60);
    const repair = toPlan('Repair', 45);
    afterEach(() => {
      vi.useRealTimers();
      localStorage.removeItem('hvac-calendar-planning');
      answer = false;
    });
    const button = (el: HTMLElement) =>
      [...el.querySelectorAll('button')].find((b) => b.textContent!.includes('jobs.title'));
    const titles = (el: HTMLElement) =>
      [...el.querySelectorAll('.job__client')].map((c) => c.textContent);

    /** The calendar with the list open. */
    function open(waiting: UnscheduledJob[]) {
      const all = setup([], undefined, undefined, waiting);
      button(all.el)!.click();
      all.fixture.detectChanges();
      return all;
    }

    it('open beside the calendar with a count, and stay open next time', () => {
      const { el, fixture } = setup([], undefined, undefined, [repair, quote]);
      expect(button(el)!.textContent).toContain('2');
      expect(titles(el)).toEqual([]);
      button(el)!.click();
      fixture.detectChanges();
      expect(titles(el)).toEqual(['Waiting 45', 'Waiting 60']);
      expect([...el.querySelectorAll('.job__client')].map((a) => a.getAttribute('href'))).toEqual([
        '/repairs/45',
        '/quotes/60',
      ]);

      TestBed.resetTestingModule();
      expect(titles(setup([], undefined, undefined, [quote]).el)).toEqual(['Waiting 60']);
    });

    it('go under the name of their city when ordered by it', () => {
      const { el, fixture } = open([
        { ...quote, city: 'Monza' },
        { ...repair, city: null },
      ]);
      expect(el.querySelector('.jobs__city')).toBeNull();
      fixture.debugElement.injector.get(UnscheduledJobsStore).order('city');
      fixture.detectChanges();
      const words = (e: Element) => e.textContent!.replace(/\s+/g, ' ').trim();
      expect([...el.querySelectorAll('.jobs__city')].map(words)).toEqual([
        'Monza 1',
        'installations.calendar.jobs.noCity 1',
      ]);
      expect(titles(el)).toEqual(['Waiting 60', 'Waiting 45']);
    });

    it('are not for who cannot plan', () => {
      localStorage.setItem('hvac-calendar-planning', '1');
      const { el, unscheduled } = setup([], undefined, undefined, [quote], 'Warehouse');
      expect(button(el)).toBeUndefined();
      expect(titles(el)).toEqual([]);
      expect(unscheduled).not.toHaveBeenCalled();
    });

    it('are booked where they are dropped, for the crew of the row, and leave the list', () => {
      const { drop, schedule, el, fixture, rowOf, success } = open([quote]);
      drop(quote, '1@2', 'Afternoon');
      fixture.detectChanges();
      expect(schedule).toHaveBeenCalledWith({
        type: 'Installation',
        jobId: 60,
        date: `${today}T00:00:00`,
        slot: 'Afternoon',
        halfDays: null,
        installerIds: [2],
        notes: null,
        acceptConflicts: false,
      });
      expect(rowOf('Waiting 60')).toBe('Crew 1 Airport');
      expect(titles(el)).toEqual([]);
      expect(success).toHaveBeenCalled();
    });

    it.each([
      [1, 'Morning', { slot: 'Morning', halfDays: null }, 'jobs.scheduled'],
      [2, 'Morning', { slot: 'FullDay', halfDays: null }, 'jobs.scheduledFor'],
      [5, 'Morning', { slot: 'FullDay', halfDays: 5 }, 'jobs.scheduledFor'],
      [2, 'Afternoon', { slot: 'Afternoon', halfDays: 2 }, 'jobs.scheduledFor'],
      [1, 'FullDay', { slot: 'FullDay', halfDays: null }, 'jobs.scheduled'],
    ])(
      'take the half-days their quote makes them, %s from a %s on',
      (estimatedHalfDays, slot, plan, said) => {
        const long = { ...quote, estimatedHalfDays };
        const { drop, schedule, el, success } = open([long]);
        expect(el.querySelector('.job__foot')!.textContent).toContain('jobs.estimate');
        drop(long, '2', slot);
        expect(schedule).toHaveBeenCalledWith(expect.objectContaining(plan));
        expect(success).toHaveBeenCalledWith(`installations.calendar.${said}`);
      },
    );

    it("are not booked on another store's crew, and without a crew take nobody", () => {
      const { drop, schedule, error } = open([quote]);
      drop(quote, '1@1');
      expect(error).toHaveBeenCalled();
      expect(schedule).not.toHaveBeenCalled();
      drop(quote, 'none', 'FullDay');
      expect(schedule).toHaveBeenCalledWith(
        expect.objectContaining({ slot: 'FullDay', installerIds: [] }),
      );
    });

    it('ask who goes on a repair dropped on a crew of several', () => {
      const pair = [...PEOPLE, anInstaller({ id: 5, name: 'Elena', crew: 2 })];
      const { drop, schedule, open: dialog } = setup([], undefined, pair, [repair]);
      answer = [5];
      drop(repair, '2', 'Morning');
      expect(dialog.mock.calls[0][0]).toBe(VisitInstallerDialogComponent);
      expect(schedule).toHaveBeenCalledWith(
        expect.objectContaining({ type: 'Repair', slot: 'Morning', installerIds: [5] }),
      );
    });

    it('ask when and who from their button, or dropped on a day of the month', () => {
      const { el, calendar, open: dialog, schedule } = open([repair]);
      answer = undefined; // cancelled
      el.querySelector<HTMLButtonElement>('.job__schedule')!.click();
      expect(dialog.mock.calls[0][0]).toBe(ScheduleJobDialogComponent);
      expect(schedule).not.toHaveBeenCalled();

      answer = { day: '2027-01-08', slot: null, installerIds: [3] };
      const day = new Date(2027, 0, 8);
      calendar.onMonthDrop({
        previousContainer: {},
        container: { data: { day, dayKey: '2027-01-08' } },
        item: { data: repair },
      } as unknown as CdkDragDrop<unknown>);
      expect(dialog.mock.calls[1][1]).toMatchObject({ data: { job: repair, day } });
      expect(schedule).toHaveBeenCalledWith(
        expect.objectContaining({ date: '2027-01-08T00:00:00', installerIds: [3] }),
      );
    });

    it('stay in the list, with the reason, when the booking is refused', () => {
      const { drop, schedule, el, fixture, error } = open([quote]);
      schedule.mockReturnValueOnce(
        throwError(() => new HttpErrorResponse({ status: 400, error: { detail: 'In the past' } })),
      );
      drop(quote, '1@2');
      fixture.detectChanges();
      expect(error).toHaveBeenCalledWith('In the past');
      expect(titles(el)).toEqual(['Waiting 60']);
      expect(el.querySelector('.job--saving')).toBeNull();
    });

    it('follow what others plan and cancel, loading the list once for several changes', () => {
      vi.useFakeTimers();
      const { el, fixture, changed$, deleted$, unscheduled } = open([repair, quote]);
      changed$.next({ ...visit(20, AIRPORT.id, [2]), jobId: 45 });
      fixture.detectChanges();
      expect(titles(el)).toEqual(['Waiting 60']);
      deleted$.next(20);
      expect(unscheduled).toHaveBeenCalledTimes(1);
      vi.advanceTimersByTime(1000);
      expect(unscheduled).toHaveBeenCalledTimes(2);
      fixture.detectChanges();
      expect(titles(el)).toEqual(['Waiting 45', 'Waiting 60']);
    });

    it('follow the type filter', () => {
      const { calendar, unscheduled } = open([quote]);
      calendar.typeFilter.setValue('Repair');
      expect(unscheduled).toHaveBeenLastCalledWith({
        type: 'Repair',
        search: '',
        sort: 'priority',
        size: 25,
      });
    });
  });
});
