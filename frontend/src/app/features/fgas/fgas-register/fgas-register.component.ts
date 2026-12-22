import { DatePipe, DecimalPipe, formatDate } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, Signal } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { catchError, Observable, of, switchMap } from 'rxjs';
import {
  FGasRegisterItem,
  FGasRegisterQuery,
  FGasTotal,
} from '../../../core/models/fgas-record.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { FGasRecordsService } from '../../../core/services/fgas-records.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { fromLocalDateIso, localDayStart, toLocalDateIso } from '../../../core/utils/date.util';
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
import { injectListQuery } from '../../../shared/data-table/list-query';
import { injectPagedList } from '../../../shared/data-table/paged-list';
import { joinDetails } from '../../../core/layout/compact-layout';
import { storeColumn, withStoreColumn } from '../../../shared/data-table/store-column';
import { StoreFilterComponent } from '../../../shared/data-table/store-filter.component';
import { TableSelection } from '../../../shared/data-table/table-selection';

const typeKey = (f: FGasRegisterItem): string => `fgas.types.${f.type}`;
/** What a record adds to its type: what the check found, or that the charge was an extra one. */
const detailKey = (f: FGasRegisterItem): string | null =>
  f.leakFound !== null
    ? f.leakFound
      ? 'fgas.leak.found'
      : 'fgas.leak.none'
    : f.hasExtraCharge
      ? 'fgas.extraCharge'
      : null;

const COLUMNS: DataTableColumn<FGasRegisterItem>[] = [
  {
    key: 'recordedAt',
    header: 'fgas.register.date',
    sort: 'recordedAt',
    exportValue: (f) => formatDate(f.recordedAt, 'dd/MM/yyyy', 'en'),
  },
  { key: 'client', header: 'fgas.register.client', sort: 'client', value: (f) => f.clientName },
  { key: 'reference', header: 'fgas.register.reference', value: (f) => f.reference },
  { key: 'gas', header: 'fgas.gasType', sort: 'gas', value: (f) => f.gasType },
  {
    key: 'kilograms',
    header: 'fgas.kilograms',
    sort: 'kilograms',
    align: 'end',
    exportValue: (f) => f.kilogramsOfGas,
  },
  {
    key: 'co2',
    header: 'fgas.co2',
    sort: 'co2',
    align: 'end',
    exportValue: (f) => f.co2EquivalentTonnes,
  },
  {
    key: 'type',
    header: 'fgas.type',
    exportValue: (f, t) => {
      const detail = detailKey(f);
      return joinDetails(t(typeKey(f)), detail && t(detail));
    },
  },
  {
    key: 'technician',
    header: 'fgas.technician',
    exportValue: (f) =>
      joinDetails(
        f.signature?.technicianName,
        f.signature?.technicianCertificate,
        f.signature?.companyCertificate,
      ),
  },
  {
    key: 'voided',
    header: 'fgas.void.voided',
    exportValue: (f) => f.void?.reason ?? '',
  },
  // Narrow screens: after the client, date and reference, which gas and how much.
  { key: 'amount', header: 'fgas.kilograms', sort: 'kilograms', align: 'end', layout: 'compact' },
];

const SUMMARY: DataTableSummary<FGasRegisterItem> = {
  header: 'fgas.register.client',
  sort: 'client',
};

/**
 * The F-Gas register: the refrigerant records of every quote and repair in the user's stores, by period,
 * gas, type and technician, with the kilograms and the CO₂ equivalent per gas. Records are added, and voided when wrong, on the quote or
 * repair they document.
 */
@Component({
  selector: 'hvac-fgas-register',
  imports: [
    DatePipe,
    DecimalPipe,
    DataTableComponent,
    DataTableCellDirective,
    DataTableSummaryCellDirective,
    MatDatepickerModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    StoreFilterComponent,
    TranslocoModule,
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './fgas-register.component.html',
  styleUrl: './fgas-register.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FGasRegisterComponent {
  private readonly fgas = inject(FGasRecordsService);
  private readonly router = inject(Router);
  private readonly lookups = inject(LookupsService);

  /** The stores the list mixes; the store column and filter show only when there are several. */
  protected readonly stores = inject(CurrentUserService).listStores;
  protected readonly columns = computed(() =>
    withStoreColumn(COLUMNS, 'client', this.stores().length > 0),
  );
  protected readonly summary = SUMMARY;
  protected readonly typeKey = typeKey;
  protected readonly detailKey = detailKey;
  /** Every type and technician, the retired ones too: records still name them. */
  protected readonly types = this.lookup(this.lookups.getFGasRecordTypes());
  protected readonly technicians = this.lookup(this.lookups.getInstallers());
  protected readonly query = injectListQuery({
    viewId: 'fgas',
    sort: 'recordedAt:desc',
    sortable: sortFields([...COLUMNS, storeColumn<FGasRegisterItem>()], SUMMARY),
    filters: {
      from: 'date',
      to: 'date',
      gasType: 'text',
      type: 'text',
      technicianId: 'int',
      voided: 'bool',
      storeId: 'int',
    },
  });

  /** The URL keeps days; the API takes the moments they begin and end here. */
  private readonly request = computed<FGasRegisterQuery>(() => {
    const { from, to, ...rest } = this.query.request();
    return {
      ...rest,
      ...(from && { from: localDayStart(from) }),
      ...(to && { to: localDayStart(to, 1) }),
    };
  });
  protected readonly records = injectPagedList(this.request, (request) =>
    this.fgas.register(request),
  );
  /** Ticked rows, for "Export selected". */
  protected readonly selection = new TableSelection<FGasRegisterItem, number>(
    (f) => f.id,
    (f) => `${f.gasType} ${f.reference} ${f.clientName}`,
  );

  /** What the totals depend on: neither the page nor the order nor the gas, which they list, nor the voided, which never count. */
  private readonly totalsRequest = computed<FGasRegisterQuery>(
    () => {
      const { search, from, to, type, technicianId, storeId } = this.request();
      return { search, from, to, type, technicianId, storeId };
    },
    { equal: (a, b) => JSON.stringify(a) === JSON.stringify(b) },
  );
  private readonly loadedTotals = toSignal(
    toObservable(this.totalsRequest).pipe(
      switchMap((request) =>
        this.fgas.registerTotals(request).pipe(catchError(() => of(undefined))),
      ),
    ),
  );
  /** The gas the list is narrowed to, in capitals like the totals. */
  protected readonly gas = computed(
    () => this.query.state().filters.gasType?.toUpperCase() ?? null,
  );
  /** The totals, with the chosen gas even when nothing of it is left, so it can always be released. */
  protected readonly totals = computed<FGasTotal[]>(() => {
    const totals = this.loadedTotals();
    if (!totals) return []; // not loaded: no figure rather than a wrong zero
    const gas = this.gas();
    return gas && !totals.some((t) => t.gasType === gas)
      ? [
          ...totals,
          {
            gasType: gas,
            records: 0,
            kilograms: 0,
            refillKilograms: 0,
            recoveredKilograms: 0,
            co2EquivalentTonnes: null,
          },
        ]
      : totals;
  });

  // The days as text first, so the pickers get a new Date only when the day itself changes.
  private readonly fromIso = computed(() => this.query.state().filters.from);
  private readonly toIso = computed(() => this.query.state().filters.to);
  protected readonly fromDay = computed(() => fromLocalDateIso(this.fromIso()));
  protected readonly toDay = computed(() => fromLocalDateIso(this.toIso()));

  /** A day picked or typed (null when cleared or unreadable) becomes the `yyyy-MM-dd` filter. */
  protected setDay(key: 'from' | 'to', day: Date | null): void {
    this.query.setFilter(key, day ? toLocalDateIso(day) : null);
  }

  /** Narrows the list to a gas, or releases it when it is the chosen one. */
  protected toggleGas(gas: string): void {
    this.query.setFilter('gasType', this.gas() === gas ? null : gas);
  }

  /** Opens the quote or repair the record documents, where records are added and voided. */
  protected open(record: FGasRegisterItem): void {
    void this.router.navigate(
      record.quoteId ? ['/quotes', record.quoteId] : ['/repairs', record.repairId],
    );
  }

  /** The choices of a filter; none when they cannot be read, the list still shows. */
  private lookup<T>(entries$: Observable<T[]>): Signal<T[]> {
    return toSignal(entries$.pipe(catchError(() => of([]))), { initialValue: [] });
  }
}
