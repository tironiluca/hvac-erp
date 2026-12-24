import { formatDate } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { joinDetails } from '../../../core/layout/compact-layout';
import { DayOff } from '../../../core/models/day-off.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { DaysOffService } from '../../../core/services/days-off.service';
import { LookupsService } from '../../../core/services/lookups.service';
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
import { injectListQuery } from '../../../shared/data-table/list-query';
import { injectPagedList } from '../../../shared/data-table/paged-list';
import { DayOffData, DayOffDialogComponent } from './day-off-dialog.component';

/** "25/12 · Every year", "10/02/2027 – 12/02/2027" or "10/02/2027 · Morning". */
function when({ firstDay, lastDay, slot, everyYear }: DayOff, t: (key: string) => string): string {
  const day = (value: string) =>
    formatDate(value.slice(0, 10), everyYear ? 'dd/MM' : 'dd/MM/yyyy', 'en');
  const days =
    firstDay.slice(0, 10) === lastDay.slice(0, 10)
      ? day(firstDay)
      : `${day(firstDay)} – ${day(lastDay)}`;
  return joinDetails(
    days,
    slot && t('installations.slots.' + slot),
    everyYear ? t('daysOff.everyYear') : null,
  );
}

const kindKey = (entry: DayOff) =>
  `daysOff.kinds.${entry.installerId === null ? 'Closure' : 'Leave'}`;

const COLUMNS: DataTableColumn<DayOff>[] = [
  { key: 'when', header: 'daysOff.when', sort: 'firstDay', exportValue: when },
  { key: 'what', header: 'daysOff.what', value: (d) => d.installerName ?? d.name },
  { key: 'kind', header: 'daysOff.kind', exportValue: (d, t) => t(kindKey(d)) },
  // Narrow screens: after what and when, whose.
  { key: 'kindCompact', header: 'daysOff.kind', layout: 'compact' },
];

const SUMMARY: DataTableSummary<DayOff> = { header: 'daysOff.when', sort: 'firstDay' };

/** The company's holidays and closures and its installers' leave: what is still to come, unless asked for the past too. */
@Component({
  selector: 'hvac-days-off',
  imports: [
    DataTableComponent,
    DataTableCellDirective,
    DataTableSummaryCellDirective,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatSelectModule,
    RouterLink,
    TranslocoModule,
  ],
  templateUrl: './days-off.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DaysOffComponent {
  private readonly daysOff = inject(DaysOffService);
  private readonly dialog = inject(MatDialog);
  private readonly transloco = inject(TranslocoService);
  private readonly role = inject(CurrentUserService).role;

  /** Entering them follows the API's SalesOrAdmin policy; everyone else reads. */
  protected readonly canPlan = computed(() => ['Admin', 'Sales'].includes(this.role() ?? ''));
  protected readonly installers = toSignal(inject(LookupsService).getInstallers(), {
    initialValue: [],
  });
  protected readonly columns = COLUMNS;
  protected readonly summary = SUMMARY;
  protected readonly kindKey = kindKey;
  protected readonly query = injectListQuery({
    viewId: 'days-off',
    sort: 'firstDay',
    sortable: sortFields(COLUMNS, SUMMARY),
    filters: { installerId: 'int', past: 'bool' },
  });
  protected readonly entries = injectPagedList(this.query.request, ({ past, ...request }) =>
    this.daysOff.list(past ? request : { ...request, from: toLocalDateIso(new Date()) }),
  );

  protected when(entry: DayOff): string {
    return when(entry, (key) => this.transloco.translate(key));
  }

  protected open(entry: DayOff | null): void {
    this.dialog
      .open<DayOffDialogComponent, DayOffData, boolean>(DayOffDialogComponent, {
        data: { entry, installers: this.installers(), editable: this.canPlan() },
        width: '420px',
      })
      .afterClosed()
      .subscribe((changed) => {
        if (changed) this.entries.reload();
      });
  }
}
