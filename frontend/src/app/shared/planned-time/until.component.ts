import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { TranslocoModule } from '@jsverse/transloco';
import { endOf, PlannedTime } from './planned-time';

/** Where an appointment of several days ends, after its day and time band: "– 23/12 Morning". Empty for any other. */
@Component({
  selector: 'hvac-until',
  imports: [DatePipe, TranslocoModule],
  template: `
    @if (end(); as end) {
      – {{ end.day | date: 'dd/MM' }}
      @if (end.slot === 'Morning') {
        {{ 'installations.slots.Morning' | transloco }}
      }
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UntilComponent {
  readonly time = input.required<PlannedTime>();
  protected readonly end = computed(() => endOf(this.time()));
}
