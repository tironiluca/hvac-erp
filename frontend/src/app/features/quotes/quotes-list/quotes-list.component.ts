import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { formatDate, DatePipe, DecimalPipe } from '@angular/common';
import { Router } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import {
  QuoteDepartment,
  QuoteListItem,
  QuoteListQuery,
  QuoteStatus,
} from '../../../core/models/quote.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { toLocalDateIso } from '../../../core/utils/date.util';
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
import { quoteLabel, quoteStatusKey } from '../quote-display';

/** The quote statuses, in workflow order. */
export const QUOTE_STATUSES: readonly QuoteStatus[] = [
  'Draft',
  'SurveyDone',
  'Recalled',
  'Confirmed',
];
const DEPARTMENTS: readonly QuoteDepartment[] = ['Store', 'Field'];
/** Whose follow-ups, due today or overdue, a quote must have. */
/** What the dashboard can narrow the list to. */
const ATTENTION = ['IdleQuotes', 'OverdueFollowUps'] as const;

const FOLLOW_UPS = ['mine', 'all'] as const;

const COLUMNS: DataTableColumn<QuoteListItem>[] = [
  { key: 'number', header: 'quotes.number', sort: 'number', value: quoteLabel },
  {
    key: 'client',
    header: 'quotes.client',
    sort: 'client',
    value: (q) => `${q.clientName} (${q.clientCode})`,
  },
  {
    key: 'department',
    header: 'quotes.department',
    sort: 'department',
    exportValue: (q, t) => t('quotes.departments.' + q.department),
  },
  {
    key: 'status',
    header: 'quotes.status',
    sort: 'status',
    exportValue: (q, t) => t('quotes.statuses.' + quoteStatusKey(q.currentStatus)),
  },
  {
    key: 'finalPrice',
    header: 'quotes.finalPrice',
    sort: 'finalPrice',
    align: 'end',
    exportValue: (q) => q.finalPrice,
  },
  {
    key: 'createdAt',
    header: 'quotes.createdAt',
    sort: 'createdAt',
    exportValue: (q) => formatDate(q.createdAt, 'dd/MM/yyyy', 'en'),
  },
  // Narrow screens: after the client, number and date, the status over the price.
  { key: 'statusAndPrice', header: 'quotes.status', layout: 'compact' },
];

const SUMMARY: DataTableSummary<QuoteListItem> = { header: 'quotes.client', sort: 'client' };

/**
 * The quotes: paged, sorted and searched on the server, filtered by status, department and follow-ups
 * due, and by store while the user sees several.
 */
@Component({
  selector: 'hvac-quotes-list',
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
    MatSelectModule,
    StoreFilterComponent,
    TranslocoModule,
  ],
  templateUrl: './quotes-list.component.html',
  styleUrl: './quotes-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuotesListComponent {
  private readonly quotesService = inject(QuotesService);
  private readonly router = inject(Router);

  /** The stores the list mixes; the store column and filter show only when there are several. */
  protected readonly stores = inject(CurrentUserService).listStores;
  protected readonly columns = computed(() =>
    withStoreColumn(COLUMNS, 'client', this.stores().length > 0),
  );
  protected readonly summary = SUMMARY;
  protected readonly statuses = QUOTE_STATUSES;
  protected readonly departments = DEPARTMENTS;
  protected readonly followUps = FOLLOW_UPS;
  protected readonly statusKey = quoteStatusKey;
  protected readonly quoteLabel = quoteLabel;
  protected readonly query = injectListQuery({
    viewId: 'quotes',
    sort: 'createdAt:desc',
    sortable: sortFields([...COLUMNS, storeColumn<QuoteListItem>()], SUMMARY),
    filters: {
      status: QUOTE_STATUSES,
      department: DEPARTMENTS,
      followUp: FOLLOW_UPS,
      attention: ATTENTION,
      storeId: 'int',
    },
  });
  /** The URL says whose follow-ups; the API also takes the day they are due by: today, here. */
  private readonly request = computed<QuoteListQuery>(() => {
    const { followUp, ...rest } = onToday(this.query.request());
    return {
      ...rest,
      ...(followUp && {
        followUpBy: toLocalDateIso(new Date()),
        followUpMine: followUp === 'mine',
      }),
    };
  });
  protected readonly quotes = injectPagedList(this.request, (request) =>
    this.quotesService.list(request),
  );
  /** Ticked rows, for "Export selected". */
  protected readonly selection = new TableSelection<QuoteListItem, number>(
    (q) => q.id,
    (q) => `${quoteLabel(q)} ${q.clientName}`,
  );

  protected openNew(): void {
    void this.router.navigate(['/quotes', 'new']);
  }

  protected openDetail(quote: QuoteListItem): void {
    void this.router.navigate(['/quotes', quote.id]);
  }
}
