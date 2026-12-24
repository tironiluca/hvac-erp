import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { formatDate, DatePipe, NgTemplateOutlet } from '@angular/common';
import { Router } from '@angular/router';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { InstallationListItem } from '../../../core/models/installation.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { InstallationsService } from '../../../core/services/installations.service';
import { fromLocalDateIso, toLocalDateIso } from '../../../core/utils/date.util';
import { APPOINTMENT_STATUSES } from '../../../shared/appointment-status/appointment-status';
import { AppointmentStatusComponent } from '../../../shared/appointment-status/appointment-status.component';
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
import { UntilComponent } from '../../../shared/planned-time/until.component';
import { endOf } from '../../../shared/planned-time/planned-time';

/** The crew's names, or a dash when nobody is assigned. */
function crewLabel(installation: InstallationListItem): string {
  return installation.installers.map((i) => i.name).join(', ') || '-';
}

const COLUMNS: DataTableColumn<InstallationListItem>[] = [
  {
    key: 'date',
    header: 'installations.date',
    sort: 'date',
    exportValue: (i) => formatDate(i.date, 'dd/MM/yyyy', 'en'),
  },
  {
    key: 'slot',
    header: 'installations.slot',
    exportValue: (i, t) => {
      const end = endOf(i);
      const slot = t('installations.slots.' + i.slot);
      return end
        ? `${slot} – ${formatDate(end.day, 'dd/MM/yyyy', 'en')} ${t('installations.slots.' + end.slot)}`
        : slot;
    },
  },
  { key: 'client', header: 'installations.client', sort: 'client', value: (i) => i.clientName },
  { key: 'quote', header: 'installations.quote', value: (i) => i.quoteNumber },
  { key: 'crew', header: 'installations.crew', value: crewLabel },
  {
    key: 'status',
    header: 'appointments.status.title',
    exportValue: (i, t) =>
      t('appointments.status.' + i.status) + (i.statusReason ? `: ${i.statusReason}` : ''),
  },
  {
    key: 'pdf',
    header: 'installations.pdf',
    exportValue: (i, t) =>
      t(i.hasReportPdf ? 'installations.pdfReady' : 'installations.pdfMissing'),
  },
  // Narrow screens: after the client, date, slot and crew, the work order state.
  { key: 'pdfState', header: 'installations.pdf', layout: 'compact' },
];

const SUMMARY: DataTableSummary<InstallationListItem> = {
  header: 'installations.client',
  sort: 'client',
};

/** Scheduled installations as a list: paged, sorted and searched on the server, by days and work order. */
@Component({
  selector: 'hvac-installations-list',
  imports: [
    AttentionFilterComponent,
    AppointmentStatusComponent,
    DatePipe,
    NgTemplateOutlet,
    DataTableComponent,
    DataTableCellDirective,
    DataTableSummaryCellDirective,
    MatButtonModule,
    MatChipsModule,
    MatDatepickerModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatSelectModule,
    StoreFilterComponent,
    TranslocoModule,
    UntilComponent,
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './installations-list.component.html',
  styleUrl: './installations-list.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class InstallationsListComponent {
  private readonly installationsService = inject(InstallationsService);
  private readonly router = inject(Router);

  /** The stores the list mixes; the store column and filter show only when there are several. */
  protected readonly stores = inject(CurrentUserService).listStores;
  protected readonly columns = computed(() =>
    withStoreColumn(COLUMNS, 'client', this.stores().length > 0),
  );
  protected readonly summary = SUMMARY;
  protected readonly crewLabel = crewLabel;
  protected readonly statuses = APPOINTMENT_STATUSES;
  protected readonly query = injectListQuery({
    viewId: 'installations',
    sort: 'date:desc',
    sortable: sortFields([...COLUMNS, storeColumn<InstallationListItem>()], SUMMARY),
    filters: {
      from: 'date',
      to: 'date',
      status: APPOINTMENT_STATUSES,
      hasReportPdf: 'bool',
      attention: ['LateInstallations'] as const,
      storeId: 'int',
    },
  });
  protected readonly installations = injectPagedList(this.query.request, (request) =>
    this.installationsService.list(onToday(request)),
  );
  /** Ticked rows, for "Export selected". */
  protected readonly selection = new TableSelection<InstallationListItem, number>(
    (i) => i.id,
    (i) => `${i.quoteNumber} ${i.clientName}`,
  );

  // The days as text first, so the pickers get a new Date only when the day itself changes.
  private readonly fromIso = computed(() => this.query.state().filters.from);
  private readonly toIso = computed(() => this.query.state().filters.to);
  protected readonly fromDay = computed(() => fromLocalDateIso(this.fromIso()));
  protected readonly toDay = computed(() => fromLocalDateIso(this.toIso()));

  /** A day picked or typed (null when cleared or unreadable) becomes the `yyyy-MM-dd` filter. */
  protected setDay(key: 'from' | 'to', day: Date | null): void {
    this.query.setFilter(key, day ? toLocalDateIso(day) : null);
  }

  protected openCalendar(): void {
    void this.router.navigate(['/installations']);
  }

  protected openNew(): void {
    void this.router.navigate(['/installations', 'new']);
  }

  protected openDetail(installation: InstallationListItem): void {
    void this.router.navigate(['/installations', installation.id]);
  }
}
