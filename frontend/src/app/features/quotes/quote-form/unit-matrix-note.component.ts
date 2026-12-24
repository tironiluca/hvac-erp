import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { TranslocoModule } from '@jsverse/transloco';
import { MatrixCombination, UnitMatrix } from '../../../core/models/catalogue.model';

/** What the external unit of a quote takes, where that is written, and the capacity of the units chosen. */
@Component({
  selector: 'hvac-unit-matrix-note',
  imports: [DecimalPipe, TranslocoModule],
  template: `
    {{
      'quotes.unitMatrix.' + (matrix().maxIndoorUnits ? 'upTo' : 'listed')
        | transloco: { max: matrix().maxIndoorUnits }
    }}
    @if (matrix().source) {
      {{ 'quotes.unitMatrix.source' | transloco: { source: matrix().source } }}
    }
    @if (combination(); as made) {
      <div>
        {{ made.sizes }}:
        @if (made.coolingKw != null) {
          <span>{{
            'quotes.unitMatrix.cooling' | transloco: { kw: (made.coolingKw | number: '1.0-2') }
          }}</span>
        }
        @if (made.heatingKw != null) {
          <span>{{
            'quotes.unitMatrix.heating' | transloco: { kw: (made.heatingKw | number: '1.0-2') }
          }}</span>
        }
      </div>
    }
  `,
  styles: `
    :host {
      display: block;
      margin-bottom: 16px;
      color: var(--mat-sys-on-surface-variant);
      font-size: 0.9rem;
    }

    span + span::before {
      content: ' · ';
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UnitMatrixNoteComponent {
  readonly matrix = input.required<UnitMatrix>();
  /** The combination the units chosen make; null while they make none, or its capacity is not known. */
  readonly combination = input<MatrixCombination | null>(null);
}
