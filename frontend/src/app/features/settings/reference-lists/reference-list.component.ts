import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { DecimalPipe, NgTemplateOutlet } from '@angular/common';
import { ActivatedRoute } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatDialog } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import {
  ListEntry,
  ReferenceListKind,
  ReferenceListsService,
} from '../../../core/services/reference-lists.service';
import { DataTableCellDirective } from '../../../shared/data-table/data-table-cell.directive';
import { DataTableComponent } from '../../../shared/data-table/data-table.component';
import { sortFields } from '../../../shared/data-table/data-table.model';
import { injectListQuery } from '../../../shared/data-table/list-query';
import { injectPagedList } from '../../../shared/data-table/paged-list';
import {
  ReferenceEntryDialogComponent,
  ReferenceEntryDialogData,
  ReferenceEntryDialogResult,
} from './reference-entry-dialog.component';
import { REFERENCE_LISTS } from './reference-lists';

/**
 * One of the company's lists (the route's `data.list`): a reference list (installers, operators,
 * client sources) or part of the catalogue (product types, service items, extra types, incentive
 * schemes, price lists),
 * for its Admin: add, edit, retire where the list allows, and — while nothing names it — delete.
 */
@Component({
  selector: 'hvac-reference-list',
  imports: [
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
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ReferenceListComponent {
  private readonly lists = inject(ReferenceListsService);
  private readonly dialog = inject(MatDialog);

  protected readonly config =
    REFERENCE_LISTS[inject(ActivatedRoute).snapshot.data['list'] as ReferenceListKind];
  protected readonly texts = `referenceLists.${this.config.kind}`;
  protected readonly query = injectListQuery({
    viewId: this.config.kind,
    sort: this.config.sort,
    sortable: sortFields(this.config.columns, this.config.summary),
    filters: { active: 'bool' },
  });
  protected readonly entries = injectPagedList(this.query.request, (request) =>
    this.lists.list<ListEntry>(this.config.kind, request),
  );

  protected setActive(active: boolean | null): void {
    this.query.setFilter('active', active);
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
        { data: { config: this.config, entry }, width: '560px' },
      )
      .afterClosed()
      .subscribe((result) => {
        if (result) this.entries.reload();
      });
  }
}
