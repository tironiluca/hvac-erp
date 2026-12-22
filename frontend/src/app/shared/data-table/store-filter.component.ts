import { ChangeDetectionStrategy, Component, inject, input, output } from '@angular/core';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { CurrentUserService } from '../../core/services/current-user.service';

/**
 * The store filter of a list of store-owned rows: any store, or one of those the user sees at once.
 * Lists show it only while `CurrentUserService.listStores` has several; mark it `hvacTableFilters`.
 */
@Component({
  selector: 'hvac-store-filter',
  imports: [MatFormFieldModule, MatSelectModule, TranslocoModule],
  template: `
    <mat-form-field appearance="outline" subscriptSizing="dynamic">
      <mat-label>{{ 'workspace.store' | transloco }}</mat-label>
      <mat-select [value]="value()" (selectionChange)="valueChange.emit($event.value)">
        <mat-option [value]="null">{{ 'table.any' | transloco }}</mat-option>
        @for (store of stores(); track store.id) {
          <mat-option [value]="store.id">{{ store.name }}</mat-option>
        }
      </mat-select>
    </mat-form-field>
  `,
  styles: ':host { display: contents; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StoreFilterComponent {
  protected readonly stores = inject(CurrentUserService).listStores;
  /** The chosen store's id; null for any store. */
  readonly value = input<number | null>(null);
  readonly valueChange = output<number | null>();
}
