import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { formatDate, DatePipe, DecimalPipe } from '@angular/common';
import { Router } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { catchError, map, of } from 'rxjs';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatMenuModule } from '@angular/material/menu';
import { MatSelectModule } from '@angular/material/select';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { RepairListItem, RepairStatus, RepairType } from '../../../core/models/repair.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { RepairsService } from '../../../core/services/repairs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import {
  DataTableCellDirective,
  DataTableSummaryCellDirective,
} from '../../../shared/data-table/data-table-cell.directive';
import { DataTableComponent } from '../../../shared/data-table/data-table.component';
import {
  DataTableColumn,
  DataTableSummary,
  sortFields,
} from '../../../shared/data-table/data-table.model';
import { storeColumn, withStoreColumn } from '../../../shared/data-table/store-column';
import {
  AttentionFilterComponent,
  onToday,
} from '../../../shared/data-table/attention-filter.component';
import { StoreFilterComponent } from '../../../shared/data-table/store-filter.component';
import { injectListQuery } from '../../../shared/data-table/list-query';
import { injectPagedList } from '../../../shared/data-table/paged-list';
import { TableSelection } from '../../../shared/data-table/table-selection';
import { REPAIR_STATUSES, repairStatusColorClass } from '../repair-status';
import { offered } from '../../../core/utils/offered';

const TYPES: readonly RepairType[] = ['Repair', 'Revision'];

const COLUMNS: DataTableColumn<RepairListItem>[] = [
  {
    key: 'type',
    header: 'repairs.type',
    sort: 'type',
    exportValue: (r, t) =>
      t('repairs.types.' + r.type) + (r.urgent ? ' · ' + t('repairs.urgent') : ''),
  },
  { key: 'client', header: 'repairs.client', sort: 'client', value: (r) => r.clientName },
  { key: 'brand', header: 'repairs.brand', sort: 'brand', value: (r) => r.brand || '-' },
  {
    key: 'status',
    header: 'repairs.status',
    sort: 'status',
    exportValue: (r, t) => t('repairs.statuses.' + r.status),
  },
  {
    key: 'total',
    header: 'repairs.total',
    sort: 'total',
    align: 'end',
    exportValue: (r) => r.total,
  },
  {
    key: 'insertedAt',
    header: 'repairs.insertedAt',
    sort: 'insertedAt',
    exportValue: (r) => formatDate(r.insertedAt, 'dd/MM/yyyy', 'en'),
  },
  // Narrow screens: after the client, type, brand and date, the status over the total.
  { key: 'statusAndTotal', header: 'repairs.status', layout: 'compact' },
];

const SUMMARY: DataTableSummary<RepairListItem> = { header: 'repairs.client', sort: 'client' };

/**
 * Repairs and revisions: paged, sorted and searched on the server, filtered by status, type and urgency.
 * Ticked rows can be exported, and Sales and Admin can move them to another status in one go.
 */
@Component({
  selector: 'hvac-repairs-list',
  imports: [
    AttentionFilterComponent,
    DatePipe,
    DecimalPipe,
    DataTableComponent,
    DataTableCellDirective,
    DataTableSummaryCellDirective,
    MatButtonModule,
    MatChipsModule,
    MatFormFieldModule,
    MatIconModule,
    MatMenuModule,
    MatSelectModule,
    MatTooltipModule,
    StoreFilterComponent,
    TranslocoModule,
  ],
  templateUrl: './repairs-list.component.html',
  styleUrl: './repairs-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RepairsListComponent {
  private readonly repairsService = inject(RepairsService);
  private readonly router = inject(Router);
  private readonly currentUser = inject(CurrentUserService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);
  private readonly lookups = inject(LookupsService);

  /** The stores the list mixes; the store column and filter show only when there are several. */
  protected readonly stores = this.currentUser.listStores;
  protected readonly columns = computed(() =>
    withStoreColumn(COLUMNS, 'client', this.stores().length > 0),
  );
  protected readonly summary = SUMMARY;
  protected readonly statuses = REPAIR_STATUSES;
  /** The statuses the bulk menu moves repairs to: every status but the retired ones. */
  protected readonly bulkStatusChoices = toSignal(
    this.lookups.getRepairStatuses().pipe(
      map((rows) => offered(rows).map((r) => r.code as RepairStatus)),
      catchError(() => of(REPAIR_STATUSES)),
    ),
    { initialValue: REPAIR_STATUSES },
  );
  protected readonly types = TYPES;
  protected readonly query = injectListQuery({
    viewId: 'repairs',
    sort: 'insertedAt:desc',
    sortable: sortFields([...COLUMNS, storeColumn<RepairListItem>()], SUMMARY),
    filters: {
      status: REPAIR_STATUSES,
      type: TYPES,
      urgent: 'bool',
      attention: ['LateVisits'] as const,
      storeId: 'int',
    },
  });
  protected readonly repairs = injectPagedList(this.query.request, (request) =>
    this.repairsService.list(onToday(request)),
  );

  protected readonly selection = new TableSelection<RepairListItem, number>(
    (r) => r.id,
    (r) => `#${r.id} ${r.clientName}`,
  );
  /** The bulk status change follows the API's SalesOrAdmin policy. */
  protected readonly canChangeStatus = computed(() => {
    const role = this.currentUser.role();
    return role === 'Admin' || role === 'Sales';
  });
  protected readonly changing = signal(false);

  protected changeStatus(status: RepairStatus): void {
    const ids = this.selection.ids();
    if (!ids.length || this.changing()) return;
    this.changing.set(true);
    this.repairsService.changeStatuses({ ids, status }).subscribe({
      next: ({ changed, unchanged }) => {
        this.changing.set(false);
        const label = this.transloco.translate('repairs.statuses.' + status);
        this.snackbar.success(
          this.transloco.translate('repairs.bulkStatusChanged', {
            status: label,
            changed,
            unchanged,
          }),
        );
        this.selection.clear();
        this.repairs.reload();
      },
      error: () => {
        this.changing.set(false);
        this.snackbar.error(this.transloco.translate('repairs.bulkStatusError'));
      },
    });
  }

  protected statusClass(status: RepairStatus): string {
    return repairStatusColorClass(status);
  }

  protected openNew(): void {
    void this.router.navigate(['/repairs', 'new']);
  }

  protected openDetail(repair: RepairListItem): void {
    void this.router.navigate(['/repairs', repair.id]);
  }
}
