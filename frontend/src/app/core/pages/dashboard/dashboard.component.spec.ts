import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { Appointment } from '../../models/appointment.model';
import { Dashboard, DashboardFollowUp, DashboardToday } from '../../models/dashboard.model';
import { AuthService } from '../../services/auth.service';
import { CurrentUserService } from '../../services/current-user.service';
import { DashboardService } from '../../services/dashboard.service';
import { QuotesService } from '../../services/quotes.service';
import { SnackbarService } from '../../services/snackbar.service';
import { AppointmentStatusMenuComponent } from '../../../shared/appointment-status/appointment-status-menu.component';
import { toLocalDateIso } from '../../utils/date.util';
import { DashboardComponent } from './dashboard.component';

const followUp = (id: number, values: Partial<DashboardFollowUp> = {}): DashboardFollowUp => ({
  id,
  quoteId: 50 + id,
  quoteNumber: `${id}/1`,
  clientName: 'Sample',
  clientPhone: '555 0100',
  dueDate: '2099-01-01T00:00:00Z',
  note: null,
  ...values,
});

const NOTHING: DashboardToday = { total: 0, done: 0, notDone: 0, items: [] };

const dashboard = (items: DashboardFollowUp[], overdue = 0, today = NOTHING): Dashboard => ({
  weekStart: '2026-12-21T00:00:00Z',
  quotes: {
    awaitingSurvey: 0,
    awaitingRecall: 0,
    awaitingConfirmation: 0,
    confirmedLast30Days: 0,
    oldestOpen: [],
  },
  openRepairsByStatus: [],
  urgentOpenRepairs: 0,
  weekInstallations: [],
  recentActivity: [],
  erpExportsFailed: 0,
  followUps: { overdue, today: items.length - overdue, items },
  today,
});

const job = (id: number, values: Partial<Appointment> = {}): Appointment => ({
  id,
  type: 'Installation',
  storeId: 1,
  jobId: 60,
  reference: '60/1',
  clientName: 'Rossi',
  city: null,
  date: `${toLocalDateIso(new Date())}T00:00:00Z`,
  slot: 'Morning',
  halfDays: null,
  notes: null,
  rowVersion: 'v1',
  status: 'Planned',
  statusReason: null,
  statusAt: null,
  installers: [],
  ...values,
});

describe('DashboardComponent', () => {
  const get = vi.fn();
  const attention = vi.fn();
  const setFollowUpDone = vi.fn();

  function create(role: string) {
    TestBed.configureTestingModule({
      imports: [
        DashboardComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        { provide: AuthService, useValue: { currentUser: signal({ email: 'user@example.com' }) } },
        {
          provide: CurrentUserService,
          useValue: {
            role: signal(role),
            isAdmin: signal(false),
            isPlatformAdmin: signal(false),
            hasAccess: signal(true),
            moduleOn: () => true,
          },
        },
        { provide: DashboardService, useValue: { get, attention } },
        { provide: QuotesService, useValue: { setFollowUpDone } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const fixture = TestBed.createComponent(DashboardComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => {
    vi.resetAllMocks();
    attention.mockReturnValue(of([]));
  });

  it('counts what needs attention for those who can act, and again when something changed', async () => {
    get.mockReturnValue(of(dashboard([followUp(1)])));
    expect(
      (create('Warehouse').nativeElement as HTMLElement).querySelector('hvac-attention-panel'),
    ).toBeNull();
    TestBed.resetTestingModule();
    const fixture = create('Sales');
    await fixture.whenStable();
    expect(attention).toHaveBeenCalledOnce();

    setFollowUpDone.mockReturnValue(of({}));
    (fixture.nativeElement as HTMLElement)
      .querySelector<HTMLElement>('.dashboard__row button')!
      .click();
    fixture.detectChanges();
    await fixture.whenStable();
    expect(attention).toHaveBeenCalledTimes(2);
  });

  it('lists the follow-ups due, the late ones marked, with a call and a done button', () => {
    get.mockReturnValue(
      of(
        dashboard(
          [followUp(1, { dueDate: '2020-01-01T00:00:00Z' }), followUp(2, { clientPhone: null })],
          1,
        ),
      ),
    );
    const fixture = create('Sales');
    const rows = () => [
      ...(fixture.nativeElement as HTMLElement).querySelectorAll('.dashboard__row'),
    ];
    expect(rows().map((r) => !!r.querySelector('.dashboard__when--late'))).toEqual([true, false]);
    expect(rows().map((r) => r.querySelector('a[href^="tel:"]')?.getAttribute('href'))).toEqual([
      'tel:555 0100',
      undefined,
    ]);

    setFollowUpDone.mockReturnValue(of({}));
    get.mockReturnValue(of(dashboard([followUp(2)])));
    rows()[0].querySelector('button')!.click();
    fixture.detectChanges();
    expect(setFollowUpDone).toHaveBeenCalledWith(51, 1, true);
    expect(rows()).toHaveLength(1);
  });

  it('has today first: how much is done, each job with its status, and the calendar for the rest', () => {
    const items = [
      job(1),
      job(2, { type: 'Block', jobId: null, reference: null, clientName: null, notes: 'Course' }),
      job(3, {
        type: 'Repair',
        jobId: 45,
        reference: '#45',
        status: 'NotDone',
        statusReason: 'Nobody home',
      }),
    ];
    get.mockReturnValue(of(dashboard([], 0, { total: 5, done: 1, notDone: 1, items })));
    const fixture = create('Sales');
    const el = fixture.nativeElement as HTMLElement;
    const rows = () => [...el.querySelectorAll('.dashboard__row')];
    expect(rows().map((r) => r.querySelector('a')!.getAttribute('href'))).toEqual([
      '/installations/1',
      '/installations',
      '/repairs/45',
    ]);
    expect(rows().map((r) => !!r.querySelector('hvac-appointment-status-menu'))).toEqual([
      true,
      false,
      true,
    ]);
    expect(rows()[2].textContent).toContain('Nobody home');
    expect(el.querySelector('.dashboard__more')).not.toBeNull();

    get.mockReturnValue(
      of(dashboard([], 0, { total: 1, done: 1, notDone: 0, items: [job(1, { status: 'Done' })] })),
    );
    const [menu] = fixture.debugElement.queryAll(By.directive(AppointmentStatusMenuComponent));
    (menu.componentInstance as AppointmentStatusMenuComponent).changed.emit(items[0]);
    fixture.detectChanges();
    expect(rows()).toHaveLength(1);
    expect(el.querySelector('.dashboard__more')).toBeNull();
  });

  it('leaves the follow-ups out for those who do not work on quotes', () => {
    get.mockReturnValue(of(dashboard([])));
    const el = create('Warehouse').nativeElement as HTMLElement;
    expect(el.querySelector('.dashboard__kpis')).not.toBeNull();
    expect(el.textContent).not.toContain('dashboard.followUpsDue');
  });
});
