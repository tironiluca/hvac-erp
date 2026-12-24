import {
  booleanAttribute,
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  output,
  signal,
} from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { filter, finalize, Observable, of } from 'rxjs';
import { Appointment, AppointmentStatus } from '../../core/models/appointment.model';
import { AppointmentsService } from '../../core/services/appointments.service';
import { CurrentUserService } from '../../core/services/current-user.service';
import { SnackbarService } from '../../core/services/snackbar.service';
import { apiErrorMessage } from '../../core/utils/api-error';
import { toLocalDateIso } from '../../core/utils/date.util';
import {
  ScheduleConflictsService,
  scheduleConflicts,
} from '../schedule-conflicts/schedule-conflicts.service';
import { APPOINTMENT_STATUSES, APPOINTMENT_STATUS_ICONS, WithStatus } from './appointment-status';
import { AppointmentStatusComponent } from './appointment-status.component';
import { NotDoneDialogComponent } from './not-done-dialog.component';

/**
 * How far an appointment has come, with a menu for Sales and Admin to say how far it is now; the others see the
 * status. "Not done" asks why.
 */
@Component({
  selector: 'hvac-appointment-status-menu',
  imports: [
    AppointmentStatusComponent,
    MatIconModule,
    MatMenuModule,
    MatTooltipModule,
    TranslocoModule,
  ],
  template: `
    @let a = appointment();
    @let name = 'appointments.status.' + a.status | transloco;
    @if (canSet()) {
      <button
        type="button"
        [class]="'status status--' + a.status"
        [class.status--icon]="iconOnly()"
        [disabled]="saving()"
        [matMenuTriggerFor]="menu"
        [attr.aria-label]="'appointments.status.change' | transloco: { status: name }"
        [matTooltip]="a.statusReason ? name + ': ' + a.statusReason : name"
        [matTooltipDisabled]="!iconOnly() && !a.statusReason"
        (click)="$event.stopPropagation()"
      >
        <mat-icon>{{ icons[known()] }}</mat-icon>
        @if (!iconOnly()) {
          {{ name }}
          <mat-icon>arrow_drop_down</mat-icon>
        }
      </button>
      <mat-menu #menu="matMenu">
        @for (status of choices(); track status) {
          <button mat-menu-item type="button" (click)="choose(status)">
            <mat-icon>{{ icons[status] }}</mat-icon>
            {{ 'appointments.status.' + status | transloco }}
          </button>
        }
      </mat-menu>
    } @else {
      <hvac-appointment-status
        [status]="a.status"
        [reason]="a.statusReason"
        [iconOnly]="iconOnly()"
      />
    }
  `,
  styleUrl: './appointment-status.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AppointmentStatusMenuComponent {
  private readonly appointments = inject(AppointmentsService);
  private readonly conflicts = inject(ScheduleConflictsService);
  private readonly currentUser = inject(CurrentUserService);
  private readonly dialog = inject(MatDialog);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);

  readonly appointment = input.required<WithStatus>();
  readonly iconOnly = input(false, { transform: booleanAttribute });
  /** The appointment as saved with its new status. */
  readonly changed = output<Appointment>();
  /** Someone else changed it first: what is on screen is old. */
  readonly outdated = output<void>();

  protected readonly icons = APPOINTMENT_STATUS_ICONS;
  protected readonly saving = signal(false);
  /** The API's SalesOrAdmin policy. */
  protected readonly canSet = computed(() =>
    ['Admin', 'Sales'].includes(this.currentUser.role() ?? ''),
  );
  protected readonly known = computed(() => this.appointment().status as AppointmentStatus);

  /** The other statuses; before its day an appointment can only be called off. */
  protected readonly choices = computed(() => {
    const { status, date } = this.appointment();
    const early = date.slice(0, 10) > toLocalDateIso(new Date());
    return APPOINTMENT_STATUSES.filter(
      (s) => s !== status && (!early || s === 'Planned' || s === 'NotDone'),
    );
  });

  protected choose(status: AppointmentStatus): void {
    this.reasonFor(status).subscribe((reason) => this.save(status, reason));
  }

  /** Emits nothing when the planner leaves the question why. */
  private reasonFor(status: AppointmentStatus): Observable<string | null> {
    if (status !== 'NotDone') return of(null);
    return this.dialog
      .open<NotDoneDialogComponent, void, string>(NotDoneDialogComponent, { width: '420px' })
      .afterClosed()
      .pipe(filter((reason): reason is string => !!reason));
  }

  private save(status: AppointmentStatus, reason: string | null): void {
    const { id, rowVersion } = this.appointment();
    this.saving.set(true);
    this.conflicts
      .confirming((acceptConflicts) =>
        this.appointments.setStatus(id, { status, reason, rowVersion, acceptConflicts }),
      )
      .pipe(finalize(() => this.saving.set(false)))
      .subscribe({
        next: (saved) => {
          if (saved) this.changed.emit(saved);
        },
        error: (error: unknown) => {
          if ((error as { status?: number }).status === 409 && !scheduleConflicts(error)) {
            this.snackbar.error(this.transloco.translate('appointments.status.outdated'));
            this.outdated.emit();
            return;
          }
          const message = apiErrorMessage(
            error,
            this.transloco.translate('appointments.status.saveError'),
          );
          if (message) this.snackbar.error(message);
        },
      });
  }
}
