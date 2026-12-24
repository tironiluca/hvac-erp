import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatCardModule } from '@angular/material/card';
import { MatIconModule } from '@angular/material/icon';
import { MatChipsModule } from '@angular/material/chips';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { finalize, Observable } from 'rxjs';
import { AuthService } from '../../services/auth.service';
import { CurrentUserService } from '../../services/current-user.service';
import { CalendarPrefsService } from '../../services/calendar-prefs.service';
import { DashboardService, startOfWeek } from '../../services/dashboard.service';
import { QuotesService } from '../../services/quotes.service';
import { SnackbarService } from '../../services/snackbar.service';
import { toLocalDateIso } from '../../utils/date.util';
import { Appointment } from '../../models/appointment.model';
import { ActivityItem, Dashboard, DashboardFollowUp } from '../../models/dashboard.model';
import { RepairStatus } from '../../models/repair.model';
import { repairStatusColorClass } from '../../../features/repairs/repair-status';
import { AttentionPanelComponent } from './attention-panel.component';
import { visibleNavItems } from '../../shell/nav-items';
import { AppointmentStatusComponent } from '../../../shared/appointment-status/appointment-status.component';
import { AppointmentStatusMenuComponent } from '../../../shared/appointment-status/appointment-status-menu.component';
import { daysOf } from '../../../shared/planned-time/planned-time';
import { UntilComponent } from '../../../shared/planned-time/until.component';

/** Quote status code → the `quotes.statuses.*` i18n key and `status-chip--*` modifier. */
const QUOTE_STATUS_KEY: Record<string, string> = {
  Draft: 'draft',
  SurveyDone: 'surveyed',
  Recalled: 'recalled',
  Confirmed: 'confirmed',
};

@Component({
  selector: 'hvac-dashboard',
  imports: [
    AppointmentStatusComponent,
    AppointmentStatusMenuComponent,
    AttentionPanelComponent,
    RouterLink,
    DatePipe,
    MatButtonModule,
    MatCardModule,
    MatIconModule,
    MatChipsModule,
    MatProgressSpinnerModule,
    TranslocoModule,
    UntilComponent,
  ],
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DashboardComponent {
  protected auth = inject(AuthService);
  private currentUser = inject(CurrentUserService);
  private dashboardService = inject(DashboardService);
  private prefs = inject(CalendarPrefsService);
  private quotes = inject(QuotesService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);
  private readonly today = new Date();

  /** Follow-ups, and what needs attention, are for those who can act: Sales and Admin. */
  protected readonly followsUp = computed(() =>
    ['Sales', 'Admin'].includes(this.currentUser.role() ?? ''),
  );
  /** The follow-up being marked done, by id. */
  protected readonly finishing = signal<number | null>(null);
  private readonly attention = viewChild(AttentionPanelComponent);
  protected loading = signal(true);
  protected failed = signal(false);
  protected data = signal<Dashboard | null>(null);

  /** Pipeline tiles: each open quote status is the step the quote is waiting on. */
  protected readonly pipeline = computed(() => {
    const q = this.data()?.quotes;
    if (!q) return [];
    return [
      { key: 'awaitingSurvey', icon: 'home_work', value: q.awaitingSurvey },
      { key: 'awaitingRecall', icon: 'phone_callback', value: q.awaitingRecall },
      { key: 'awaitingConfirmation', icon: 'pending_actions', value: q.awaitingConfirmation },
      { key: 'confirmedLast30Days', icon: 'task_alt', value: q.confirmedLast30Days },
    ];
  });

  protected readonly openRepairs = computed(() =>
    (this.data()?.openRepairsByStatus ?? []).reduce((sum, s) => sum + s.count, 0),
  );

  /** Whether the calendar has more today than the card shows. */
  protected readonly moreToday = computed(() => {
    const today = this.data()?.today;
    return !!today && today.total > today.items.filter((a) => a.type !== 'Block').length;
  });

  /** Routed modules the user can open, as dashboard shortcut cards (excludes the dashboard itself). */
  protected readonly shortcuts = computed(() =>
    visibleNavItems({
      isAdmin: this.currentUser.isAdmin(),
      isPlatformAdmin: this.currentUser.isPlatformAdmin(),
      hasTenant: this.currentUser.hasAccess(),
      moduleOn: (module) => this.currentUser.moduleOn(module),
    }).filter((item) => item.route && item.route !== '/'),
  );

  constructor() {
    this.load().subscribe({
      next: (d) => {
        this.data.set(d);
        this.loading.set(false);
      },
      error: () => {
        this.failed.set(true);
        this.loading.set(false);
      },
    });
  }

  protected overdue(followUp: DashboardFollowUp): boolean {
    return followUp.dueDate.slice(0, 10) < toLocalDateIso(this.today);
  }

  /** Marks a follow-up done and reads the dashboard again: the next one due may take its place. */
  protected finish(followUp: DashboardFollowUp): void {
    if (this.finishing() !== null) return;
    this.finishing.set(followUp.id);
    this.quotes
      .setFollowUpDone(followUp.quoteId, followUp.id, true)
      .pipe(finalize(() => this.finishing.set(null)))
      .subscribe({
        next: () => {
          this.snackbar.success(this.transloco.translate('quotes.followUps.finished'));
          this.reload();
        },
        error: () => this.snackbar.error(this.transloco.translate('quotes.followUps.saveError')),
      });
  }

  /** Reads the dashboard again with the old one in view: something on it changed. */
  protected reload(): void {
    this.attention()?.reload();
    this.load().subscribe({
      next: (d) => this.data.set(d),
      error: () => this.snackbar.error(this.transloco.translate('dashboard.loadError')),
    });
  }

  /** The time of day an appointment takes today: a longer one may have begun in another. */
  protected slotToday(appointment: Appointment): string | null {
    const today = toLocalDateIso(this.today);
    return daysOf(appointment).find((d) => d.day === today)?.slot ?? appointment.slot;
  }

  protected crewLabel(appointment: Appointment): string {
    return appointment.installers.map((i) => i.name).join(', ');
  }

  /** The installation or the repair; reserved time is on the calendar only. */
  protected appointmentLink({ type, id, jobId }: Appointment): (string | number)[] {
    if (type === 'Block') return ['/installations'];
    return type === 'Repair' ? ['/repairs', jobId!] : ['/installations', id];
  }

  private load(): Observable<Dashboard> {
    return this.dashboardService.get(startOfWeek(this.today, this.prefs.weekStart()), this.today);
  }

  protected quoteStatusKey(status: string): string {
    return QUOTE_STATUS_KEY[status] ?? 'draft';
  }

  protected repairChipClass(status: string): string {
    return repairStatusColorClass(status as RepairStatus);
  }

  protected activityLink(item: ActivityItem): (string | number)[] {
    return [item.kind === 'Quote' ? '/quotes' : '/repairs', item.entityId];
  }

  protected activityStatusLabel(item: ActivityItem): string {
    return item.kind === 'Quote'
      ? `quotes.statuses.${this.quoteStatusKey(item.status)}`
      : `repairs.statuses.${item.status}`;
  }
}
