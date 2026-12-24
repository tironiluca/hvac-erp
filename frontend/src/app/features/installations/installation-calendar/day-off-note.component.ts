import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  computed,
  inject,
  input,
} from '@angular/core';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoService } from '@jsverse/transloco';
import { OffThatDay } from '../../../shared/days-off/days-off';

/**
 * What to know about a day before planning on it: why the company is closed, and who is on leave. `compact` fits
 * it beside the day's number in the month, where the leave is a count. Nothing on a day like any other.
 */
@Component({
  selector: 'hvac-day-off-note',
  imports: [MatIconModule, MatTooltipModule],
  template: `
    @if (closed(); as text) {
      <span class="off off--closed" [matTooltip]="text" [matTooltipDisabled]="!compact()">
        <mat-icon aria-hidden="true">event_busy</mat-icon>
        <span class="off__text">{{ text }}</span>
      </span>
    }
    @if (away(); as text) {
      @if (compact()) {
        <span class="off" role="img" [attr.aria-label]="text" [matTooltip]="text">
          <mat-icon aria-hidden="true">person_off</mat-icon>
          {{ people().length }}
        </span>
      } @else {
        <span class="off">
          <mat-icon aria-hidden="true">person_off</mat-icon>
          <span class="off__text">{{ text }}</span>
        </span>
      }
    }
  `,
  styles: `
    :host {
      display: flex;
      flex-direction: column;
      gap: 4px;
      min-width: 0;
      max-width: 100%;
      text-transform: none;
    }

    :host([compact]) {
      flex-direction: row;
    }

    .off {
      display: flex;
      align-items: flex-start;
      gap: 4px;
      min-width: 0;
      padding: 1px 6px;
      border-radius: 6px;
      background: var(--mat-sys-surface-container-highest);
      color: var(--mat-sys-on-surface-variant);
      font: var(--mat-sys-label-small);
    }

    .off--closed {
      background: var(--mat-sys-tertiary-container);
      color: var(--mat-sys-on-tertiary-container);
    }

    .off__text {
      min-width: 0;
      overflow-wrap: anywhere;
    }

    :host([compact]) .off__text {
      overflow: hidden;
      text-overflow: ellipsis;
      white-space: nowrap;
    }

    mat-icon {
      flex: none;
      width: 14px;
      height: 14px;
      line-height: 14px;
      margin-top: 1px;
      font-size: 14px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DayOffNoteComponent {
  private transloco = inject(TranslocoService);

  readonly off = input.required<readonly OffThatDay[] | undefined>();
  readonly compact = input(false, { transform: booleanAttribute });

  protected readonly people = computed(() => (this.off() ?? []).filter((o) => !o.closed));
  protected readonly closed = computed(() =>
    this.names((this.off() ?? []).filter((o) => o.closed)),
  );
  protected readonly away = computed(() => {
    const names = this.names(this.people());
    return names && this.transloco.translate('daysOff.away', { names });
  });

  private names(off: OffThatDay[]): string {
    return off
      .map(({ name, slot }) =>
        slot
          ? `${name} (${this.transloco.translate('installations.slots.' + slot).toLowerCase()})`
          : name,
      )
      .join(', ');
  }
}
