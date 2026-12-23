import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { Router, RouterLink } from '@angular/router';
import { TranslocoModule } from '@jsverse/transloco';
import { joinDetails } from '../../../core/layout/compact-layout';
import { Client } from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { DataTableCellDirective } from '../../../shared/data-table/data-table-cell.directive';
import { DataTableComponent } from '../../../shared/data-table/data-table.component';
import {
  DataTableColumn,
  DataTableSummary,
  sortFields,
} from '../../../shared/data-table/data-table.model';
import { injectListQuery } from '../../../shared/data-table/list-query';
import { injectPagedList } from '../../../shared/data-table/paged-list';
import { TableSelection } from '../../../shared/data-table/table-selection';
import {
  ClientFormDialogComponent,
  ClientFormDialogData,
} from '../client-form-dialog/client-form-dialog.component';

const COLUMNS: DataTableColumn<Client>[] = [
  { key: 'code', header: 'clients.code', sort: 'code', value: (c) => c.code },
  { key: 'fullName', header: 'clients.fullName', sort: 'fullName', value: (c) => c.fullName },
  { key: 'city', header: 'clients.city', sort: 'city', value: (c) => c.city },
  { key: 'contact', header: 'clients.contact', value: (c) => c.mobile || c.phone },
  { key: 'source', header: 'clients.source', sort: 'source', value: (c) => c.sourceDescription },
  // Narrow screens: after the name, code and city, the number as a tap-to-call link.
  { key: 'call', header: 'clients.contact', layout: 'compact' },
];

const SUMMARY: DataTableSummary<Client> = {
  header: 'clients.fullName',
  sort: 'fullName',
  primary: (c) => c.fullName,
  secondary: (c) => joinDetails(c.code, c.city),
};

/** The client registry: paged, sorted and searched on the server, filtered by source and city. */
@Component({
  selector: 'hvac-clients-list',
  imports: [
    DataTableComponent,
    DataTableCellDirective,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatSelectModule,
    RouterLink,
    TranslocoModule,
  ],
  templateUrl: './clients-list.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ClientsListComponent {
  private readonly clientsService = inject(ClientsService);
  private readonly dialog = inject(MatDialog);
  private readonly router = inject(Router);

  /** Reviewing possible duplicates follows the API's AdminOnly policy. */
  protected readonly isAdmin = inject(CurrentUserService).isAdmin;

  protected readonly columns = COLUMNS;
  protected readonly summary = SUMMARY;
  protected readonly query = injectListQuery({
    viewId: 'clients',
    sort: 'fullName',
    sortable: sortFields(COLUMNS, SUMMARY),
    filters: { sourceId: 'int', city: 'text' },
  });
  protected readonly clients = injectPagedList(this.query.request, (request) =>
    this.clientsService.list(request),
  );
  /** Ticked rows, for "Export selected". */
  protected readonly selection = new TableSelection<Client, number>(
    (c) => c.id,
    (c) => c.fullName,
  );
  protected readonly sources = toSignal(inject(LookupsService).getClientSources(), {
    initialValue: [],
  });

  protected setSource(sourceId: number | null): void {
    this.query.setFilter('sourceId', sourceId);
  }

  /** Applied when the field is left or Enter is pressed: the city is matched as a whole name. */
  protected setCity(event: Event): void {
    this.query.setFilter('city', (event.target as HTMLInputElement).value);
  }

  protected openClient(client: Pick<Client, 'id'>): void {
    this.router.navigate(['/clients', client.id]);
  }

  /** A new client opens on their page, where a quote or a repair can start. */
  protected openCreateDialog(): void {
    this.dialog
      .open<ClientFormDialogComponent, ClientFormDialogData, Client>(ClientFormDialogComponent, {
        data: {},
      })
      .afterClosed()
      .subscribe((client) => {
        if (client) {
          this.openClient(client);
        }
      });
  }
}
