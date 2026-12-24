import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { ActivatedRoute, Router } from '@angular/router';
import { MatTableModule } from '@angular/material/table';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatButtonToggleModule } from '@angular/material/button-toggle';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatChipsModule } from '@angular/material/chips';
import { MatTooltipModule } from '@angular/material/tooltip';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { ErpExportsService } from '../../../core/services/erp-exports.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import {
  ErpExportList,
  ErpExportListItem,
  ErpExportStatus,
} from '../../../core/models/erp-export.model';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { injectCompactLayout } from '../../../core/layout/compact-layout';

/** The list's filter: one state, or every state. */
export type ErpExportFilter = ErpExportStatus | 'Stalled' | 'All';

const FILTERS: ErpExportFilter[] = ['Failed', 'Pending', 'Stalled', 'Sent', 'All'];

/**
 * The orders sent to the main ERP, for an Admin: the failed ones first (they need someone), the ones
 * waiting for the worker, the ones the ERP accepted — and failed ones put back in the queue in bulk.
 */
@Component({
  selector: 'hvac-erp-exports',
  imports: [
    DatePipe,
    RouterLink,
    MatTableModule,
    MatIconModule,
    MatButtonModule,
    MatButtonToggleModule,
    MatCheckboxModule,
    MatChipsModule,
    MatTooltipModule,
    MatProgressSpinnerModule,
    TranslocoModule,
  ],
  templateUrl: './erp-exports.component.html',
  styleUrl: './erp-exports.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ErpExportsComponent {
  private exports = inject(ErpExportsService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);
  private router = inject(Router);
  private readonly asked = inject(ActivatedRoute).snapshot.queryParamMap.get('show');

  /** The stalled ones have a button while there are any, or they were asked for. */
  protected readonly filters = computed(() =>
    FILTERS.filter((f) => f !== 'Stalled' || f === this.filter() || !!this.list()?.stalled),
  );
  protected readonly compact = injectCompactLayout();
  protected readonly displayedColumns = computed(() =>
    this.compact()
      ? ['select', 'summary', 'status']
      : ['select', 'quote', 'client', 'status', 'detail', 'when'],
  );

  /** From the address (`?show=`), so that the dashboard can open one state. */
  protected filter = signal<ErpExportFilter>(FILTERS.find((f) => f === this.asked) ?? 'Failed');
  protected loading = signal(true);
  protected retrying = signal(false);
  protected list = signal<ErpExportList | null>(null);
  /** Quote ids of the failed exports ticked for a retry. */
  protected selected = signal<ReadonlySet<number>>(new Set());

  protected readonly items = computed(() => this.list()?.items ?? []);
  protected readonly retryable = computed(() => this.items().filter((i) => i.status === 'Failed'));
  protected readonly allSelected = computed(
    () =>
      this.retryable().length > 0 && this.retryable().every((i) => this.selected().has(i.quoteId)),
  );
  protected readonly someSelected = computed(() => this.selected().size > 0 && !this.allSelected());

  constructor() {
    this.reload();
  }

  /** The count shown on a filter button; none for "All". */
  count(filter: ErpExportFilter): number | null {
    const list = this.list();
    if (!list || filter === 'All') return null;
    return { Failed: list.failed, Pending: list.pending, Stalled: list.stalled, Sent: list.sent }[
      filter
    ];
  }

  setFilter(filter: ErpExportFilter): void {
    if (filter === this.filter()) return;
    this.filter.set(filter);
    void this.router.navigate([], { queryParams: { show: filter }, replaceUrl: true });
    this.reload();
  }

  toggle(item: ErpExportListItem): void {
    const next = new Set(this.selected());
    if (!next.delete(item.quoteId)) next.add(item.quoteId);
    this.selected.set(next);
  }

  toggleAll(): void {
    this.selected.set(
      this.allSelected() ? new Set() : new Set(this.retryable().map((i) => i.quoteId)),
    );
  }

  open(item: ErpExportListItem): void {
    void this.router.navigate(['/quotes', item.quoteId]);
  }

  retrySelected(): void {
    const quoteIds = [...this.selected()];
    if (quoteIds.length === 0 || this.retrying()) return;

    this.retrying.set(true);
    this.exports.retry(quoteIds).subscribe({
      next: (count) => {
        this.retrying.set(false);
        this.snackbar.success(this.transloco.translate('erpExports.requeued', { count }));
        this.reload();
      },
      error: (err: unknown) => {
        this.retrying.set(false);
        const message = apiErrorMessage(err, this.transloco.translate('erpExports.retryError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  /** Chip colour per state, as on the quote page. */
  chipClass(status: ErpExportStatus): string {
    const variant = status === 'Sent' ? 'closed' : status === 'Failed' ? 'urgent' : 'waiting';
    return `status-chip status-chip--${variant}`;
  }

  /** What to say about an export's timing: the label key and the date it refers to, if any. */
  when(item: ErpExportListItem): { key: string; date: string | null } {
    if (item.status === 'Sent') return { key: 'erpExports.sentAt', date: item.sentAt };
    if (item.status === 'Pending') {
      return item.nextAttemptAt
        ? { key: 'erpExports.nextAttempt', date: item.nextAttemptAt }
        : { key: 'erpExports.nextRun', date: null };
    }
    return { key: 'erpExports.queuedAt', date: item.createdAt };
  }

  private reload(): void {
    this.loading.set(true);
    this.selected.set(new Set());
    const filter = this.filter();
    this.exports.getList(filter === 'All' ? null : filter).subscribe({
      next: (list) => {
        this.list.set(list);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loading.set(false);
        const message = apiErrorMessage(err, this.transloco.translate('erpExports.loadError'));
        if (message) this.snackbar.error(message);
      },
    });
  }
}
