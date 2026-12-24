import {
  booleanAttribute,
  ChangeDetectionStrategy,
  Component,
  computed,
  input,
} from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule } from '@jsverse/transloco';
import { AppointmentStatus } from '../../core/models/appointment.model';
import { APPOINTMENT_STATUS_ICONS } from './appointment-status';

/** How far an appointment has come: an icon with its name, or only the icon where there is no room. */
@Component({
  selector: 'hvac-appointment-status',
  imports: [MatIconModule, MatTooltipModule, TranslocoModule],
  template: `
    @let name = 'appointments.status.' + status() | transloco;
    <span
      [class]="'status status--' + status()"
      [class.status--icon]="iconOnly()"
      [attr.role]="iconOnly() ? 'img' : null"
      [attr.aria-label]="iconOnly() ? name : null"
      [matTooltip]="reason() ? name + ': ' + reason() : name"
      [matTooltipDisabled]="!iconOnly() && !reason()"
    >
      <mat-icon>{{ icon() }}</mat-icon>
      @if (!iconOnly()) {
        {{ name }}
      }
    </span>
  `,
  styleUrl: './appointment-status.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AppointmentStatusComponent {
  readonly status = input.required<string>();
  /** Why it was not done, shown as a tooltip. */
  readonly reason = input<string | null>();
  readonly iconOnly = input(false, { transform: booleanAttribute });
  protected readonly icon = computed(
    () => APPOINTMENT_STATUS_ICONS[this.status() as AppointmentStatus],
  );
}
