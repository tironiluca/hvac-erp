import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { Dashboard, DashboardFollowUp } from '../../models/dashboard.model';
import { AuthService } from '../../services/auth.service';
import { CurrentUserService } from '../../services/current-user.service';
import { DashboardService } from '../../services/dashboard.service';
import { QuotesService } from '../../services/quotes.service';
import { SnackbarService } from '../../services/snackbar.service';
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

const dashboard = (items: DashboardFollowUp[], overdue = 0): Dashboard => ({
  weekStart: '2026-12-21T00:00:00Z',
  quotes: { awaitingSurvey: 0, awaitingRecall: 0, awaitingConfirmation: 0, confirmedLast30Days: 0, oldestOpen: [] },
  openRepairsByStatus: [],
  urgentOpenRepairs: 0,
  weekInstallations: [],
  recentActivity: [],
  erpExportsFailed: 0,
  followUps: { overdue, today: items.length - overdue, items },
});

describe('DashboardComponent follow-ups', () => {
  const get = vi.fn();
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
          useValue: { role: signal(role), isAdmin: signal(false), isPlatformAdmin: signal(false), hasAccess: signal(true), moduleOn: () => true },
        },
        { provide: DashboardService, useValue: { get } },
        { provide: QuotesService, useValue: { setFollowUpDone } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error: vi.fn() } },
      ],
    });
    const fixture = TestBed.createComponent(DashboardComponent);
    fixture.detectChanges();
    return fixture;
  }

  beforeEach(() => vi.resetAllMocks());

  it('lists those due, the late ones marked, with a call and a done button', () => {
    get.mockReturnValue(of(dashboard([followUp(1, { dueDate: '2020-01-01T00:00:00Z' }), followUp(2, { clientPhone: null })], 1)));
    const fixture = create('Sales');
    const rows = () => [...(fixture.nativeElement as HTMLElement).querySelectorAll('.dashboard__follow-up')];
    expect(rows().map((r) => !!r.querySelector('.dashboard__when--late'))).toEqual([true, false]);
    expect(rows().map((r) => r.querySelector('a[href^="tel:"]')?.getAttribute('href'))).toEqual(['tel:555 0100', undefined]);

    setFollowUpDone.mockReturnValue(of({}));
    get.mockReturnValue(of(dashboard([followUp(2)])));
    rows()[0].querySelector('button')!.click();
    fixture.detectChanges();
    expect(setFollowUpDone).toHaveBeenCalledWith(51, 1, true);
    expect(rows()).toHaveLength(1);
  });

  it('leaves them out for those who do not work on quotes', () => {
    get.mockReturnValue(of(dashboard([])));
    const el = create('Warehouse').nativeElement as HTMLElement;
    expect(el.querySelector('.dashboard__kpis')).not.toBeNull();
    expect(el.textContent).not.toContain('dashboard.followUpsDue');
  });
});
