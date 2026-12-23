import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatChipsModule } from '@angular/material/chips';
import { MatIconModule } from '@angular/material/icon';
import { TranslocoModule } from '@jsverse/transloco';
import { AttentionKind } from '../../core/models/dashboard.model';
import { toLocalDateIso } from '../../core/utils/date.util';

/**
 * What a list was narrowed to from the dashboard's *Needs attention*, with a way out; nothing while it is not.
 * Mark it `hvacTableFilters`.
 */
@Component({
  selector: 'hvac-attention-filter',
  imports: [MatChipsModule, MatIconModule, TranslocoModule],
  template: `
    @if (kind(); as k) {
      <mat-chip-set>
        <mat-chip (removed)="cleared.emit()">
          {{ 'attention.kinds.' + k | transloco }}
          <button matChipRemove type="button" [attr.aria-label]="'attention.clear' | transloco">
            <mat-icon>cancel</mat-icon>
          </button>
        </mat-chip>
      </mat-chip-set>
    }
  `,
  // No box of its own, so that the filters stay where they are while there is no chip. Its text in full,
  // on more than one line where the screen is narrow.
  styles: `
    :host {
      display: contents;
    }

    mat-chip {
      --mat-chip-container-height: auto;
      min-height: 32px;
      white-space: normal;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AttentionFilterComponent {
  readonly kind = input<AttentionKind | null | undefined>(null);
  readonly cleared = output();
}

/** A list request with the day it counts from, when it asks for what needs attention: today, here. */
export function onToday<T extends { attention?: string }>(request: T): T & { today?: string } {
  return request.attention ? { ...request, today: toLocalDateIso(new Date()) } : request;
}
