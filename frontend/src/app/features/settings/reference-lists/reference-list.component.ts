import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { DatePipe, DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { combineLatest, map } from 'rxjs';
import {
  ListEntry,
  ReferenceListKind,
  ReferenceListsService,
} from '../../../core/services/reference-lists.service';
import { Installer } from '../../../core/models/lookup.model';
import { CertificateState, certificateState } from '../../../core/utils/certificate.util';
import { DataTableCellDirective } from '../../../shared/data-table/data-table-cell.directive';
import { DataTableComponent } from '../../../shared/data-table/data-table.component';
import { sortFields } from '../../../shared/data-table/data-table.model';
import { FilterInput, FilterKinds, injectListQuery } from '../../../shared/data-table/list-query';
import { injectPagedList } from '../../../shared/data-table/paged-list';
import {
  ReferenceEntryDialogComponent,
  ReferenceEntryDialogData,
  ReferenceEntryDialogResult,
} from './reference-entry-dialog.component';
import {
  REFERENCE_LISTS,
  ReferenceFilter,
  ReferenceOption,
  ReferenceOptionsLoader,
  severalStores,
  STORE_COLUMN,
} from './reference-lists';

/**
 * One of the company's lists (the route's `data.list`): a reference list (installers, operators,
 * client sources) or part of the catalogue (products, product types, service items, extra types,
 * incentive schemes, price lists), for its Admin: add, edit, retire where the list allows, and — while nothing names it — delete.
 */
@Component({
  selector: 'hvac-reference-list',
  imports: [
    DatePipe,
    DecimalPipe,
    NgTemplateOutlet,
    DataTableComponent,
    DataTableCellDirective,
    MatButtonModule,
    MatChipsModule,
    MatFormFieldModule,
    MatIconModule,
    MatSelectModule,
    TranslocoModule,
  ],
  templateUrl: './reference-list.component.html',
  styles: '.certificate--expired { color: var(--mat-sys-error); }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReferenceListComponent {
  private readonly lists = inject(ReferenceListsService);
  private readonly dialog = inject(MatDialog);
  private readonly loader = inject(ReferenceOptionsLoader);

  protected readonly config =
    REFERENCE_LISTS[inject(ActivatedRoute).snapshot.data['list'] as ReferenceListKind];
  protected readonly texts = `referenceLists.${this.config.kind}`;
  protected readonly query = injectListQuery({
    viewId: this.config.kind,
    sort: this.config.sort,
    sortable: sortFields(this.config.columns, this.config.summary),
    filters: {
      active: 'bool',
      ...Object.fromEntries((this.config.filters ?? []).map((f) => [f.key, f.choices ?? 'int'])),
    } as FilterKinds,
  });
  protected readonly entries = injectPagedList(this.query.request, (request) =>
    this.lists.list<ListEntry>(this.config.kind, request),
  );

  /** The choices of each filter that picks an entry of another list, by filter. */
  private readonly filterOptions = toSignal(
    combineLatest(
      (this.config.filters ?? []).flatMap((filter) =>
        filter.options
          ? [this.loader.load(filter.options).pipe(map((o) => [filter.key, o] as const))]
          : [],
      ),
    ).pipe(map((lists) => Object.fromEntries(lists) as Record<string, ReferenceOption[]>)),
    { initialValue: {} as Record<string, ReferenceOption[]> },
  );

  /** The columns and filters, without the store's while the company has one store only. */
  protected readonly columns = computed(() =>
    this.config.columns.filter((c) => c.key !== STORE_COLUMN || this.hasStores()),
  );
  protected readonly filters = computed(() =>
    (this.config.filters ?? []).filter((f) => f.options !== 'stores' || this.hasStores()),
  );
  private readonly hasStores = computed(() => {
    const filter = this.config.filters?.find((f) => f.options === 'stores');
    return !!filter && severalStores(this.options(filter));
  });

  /** Whether an installer's F-Gas certificate still counts. */
  protected certificateState(installer: Installer): CertificateState {
    return certificateState(installer.fGasCertificateNumber, installer.fGasCertificateExpiresOn);
  }

  protected options(filter: ReferenceFilter): ReferenceOption[] {
    return this.filterOptions()[filter.key] ?? [];
  }

  protected setFilter(key: string, value: FilterInput<FilterKinds, string>): void {
    this.query.setFilter(key, value);
  }

  protected openCreate(): void {
    this.open(undefined);
  }

  protected openEdit(entry: ListEntry): void {
    this.open(entry);
  }

  private open(entry: ListEntry | undefined): void {
    this.dialog
      .open<ReferenceEntryDialogComponent, ReferenceEntryDialogData, ReferenceEntryDialogResult>(
        ReferenceEntryDialogComponent,
        {
          data: { config: this.config, entry, changed: () => this.entries.reload() },
          width: '560px',
        },
      )
      .afterClosed()
      .subscribe((result) => {
        if (result) this.entries.reload();
      });
  }
}
