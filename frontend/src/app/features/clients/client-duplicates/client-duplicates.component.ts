import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatTooltipModule } from '@angular/material/tooltip';
import { RouterLink } from '@angular/router';
import { TranslocoModule } from '@jsverse/transloco';
import { joinDetails } from '../../../core/layout/compact-layout';
import { Client, ClientDuplicate } from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import {
  DataTableCellDirective,
  DataTableSummaryCellDirective,
} from '../../../shared/data-table/data-table-cell.directive';
import { DataTableComponent } from '../../../shared/data-table/data-table.component';
import { DataTableColumn, DataTableSummary } from '../../../shared/data-table/data-table.model';
import { injectListQuery } from '../../../shared/data-table/list-query';
import { injectPagedList } from '../../../shared/data-table/paged-list';
import {
  ClientMergeDialogComponent,
  ClientMergeDialogData,
} from '../client-merge-dialog/client-merge-dialog.component';

const nameOf = ({ fullName, code }: Client) => `${fullName} (${code})`;

const COLUMNS: DataTableColumn<ClientDuplicate>[] = [
  { key: 'first', header: 'clients.duplicates.first', exportValue: (p) => nameOf(p.first) },
  { key: 'second', header: 'clients.duplicates.second', exportValue: (p) => nameOf(p.second) },
  {
    key: 'same',
    header: 'clients.duplicates.same',
    exportValue: (p, t) => p.same.map((field) => t('clients.matches.same.' + field)).join(', '),
  },
];

const SUMMARY: DataTableSummary<ClientDuplicate> = { header: 'clients.duplicates.pair' };

/** Pairs of clients who may be the same person, for an Admin to look at one by one. */
@Component({
  selector: 'hvac-client-duplicates',
  imports: [
    DataTableComponent,
    DataTableCellDirective,
    DataTableSummaryCellDirective,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    NgTemplateOutlet,
    RouterLink,
    TranslocoModule,
  ],
  templateUrl: './client-duplicates.component.html',
  styleUrl: './client-duplicates.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientDuplicatesComponent {
  private readonly clientsService = inject(ClientsService);
  private readonly dialog = inject(MatDialog);

  protected readonly columns = COLUMNS;
  protected readonly summary = SUMMARY;
  protected readonly query = injectListQuery({ sort: 'likeness', sortable: ['likeness'] });
  /** Always the surest first: the API takes no other order. */
  protected readonly pairs = injectPagedList(this.query.request, ({ page, size }) =>
    this.clientsService.duplicates({ page, size }),
  );
  protected readonly joinDetails = joinDetails;
  protected readonly trackPair = (pair: ClientDuplicate) => `${pair.first.id}-${pair.second.id}`;

  protected compare(pair: ClientDuplicate): void {
    this.dialog
      .open<ClientMergeDialogComponent, ClientMergeDialogData, boolean>(
        ClientMergeDialogComponent,
        {
          data: { firstId: pair.first.id, secondId: pair.second.id },
        },
      )
      .afterClosed()
      .subscribe((settled) => {
        if (settled) this.pairs.reload();
      });
  }
}
