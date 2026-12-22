import { CdkDragDrop } from '@angular/cdk/drag-drop';
import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, Subject, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Installer } from '../../../core/models/lookup.model';
import {
  RescheduleInstallationRequest,
  ScheduledInstallation,
} from '../../../core/models/installation.model';
import { AuthService } from '../../../core/services/auth.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { InstallationRealtimeService } from '../../../core/services/installation-realtime.service';
import { InstallationsService } from '../../../core/services/installations.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { toLocalDateTimeIso } from '../../../core/utils/date.util';
import { anInstaller } from '../../../testing/api-fixtures';
import { InstallationCalendarComponent } from './installation-calendar.component';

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

  const job = (id: number, storeId: number, installerIds: number[]): ScheduledInstallation => ({
    id,
    storeId,
    quoteId: id,
    quoteNumber: `Q-${id}`,
    clientName: `Client ${id}`,
    city: null,
    date: `${today}T00:00:00`,
    slot: 'Morning',
    notes: null,
    hasReportPdf: false,
    rowVersion: '1',
    updatedAt: null,
    updatedBy: null,
    installers: installerIds.map((i) => ({ id: i, name: PEOPLE.find((p) => p.id === i)!.name })),
    floorPlanSketch: null,
  });

  /** The planner's answer when someone is already booked. */
  let goAhead = false;

  function setup(jobs: ScheduledInstallation[], stores = [CENTRE, AIRPORT], people: Installer[] = PEOPLE) {
    const reschedule = vi.fn((id: number, request: RescheduleInstallationRequest) =>
      of({ ...jobs.find((j) => j.id === id)!, ...request } as unknown as ScheduledInstallation),
    );
    const error = vi.fn();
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
        { provide: InstallationsService, useValue: { calendar: () => of(jobs), reschedule } },
        {
          provide: InstallationRealtimeService,
          useValue: {
            changed$: new Subject(),
            deleted$: new Subject(),
            presence: signal([]),
            connected: signal(false),
            connect: () => Promise.resolve(),
            disconnect: () => Promise.resolve(),
          },
        },
        { provide: LookupsService, useValue: { getInstallers: () => of(people) } },
        { provide: SnackbarService, useValue: { error } },
        { provide: MatDialog, useValue: { open: () => ({ afterClosed: () => of(goAhead) }) } },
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
    };
    const drop = (item: ScheduledInstallation, laneId: string, slot = 'Morning') =>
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
    return { fixture, drop, heads, rowOf, reschedule, error };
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
  ])('asks before booking someone twice, and leaves the card where it ends up (goes ahead: %s)', (answer, row) => {
    goAhead = answer;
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

    expect(reschedule).toHaveBeenCalledTimes(answer ? 2 : 1);
    expect(rowOf('Client 10')).toBe(row);
    expect(error).not.toHaveBeenCalled();
  });
});
