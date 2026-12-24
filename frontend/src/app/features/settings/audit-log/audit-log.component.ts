import { formatDate, DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import {
  AUDIT_ACTIONS,
  AUDITED_ENTITIES,
  AuditAction,
  AuditEntry,
} from '../../../core/models/audit.model';
import { AuditLogService } from '../../../core/services/audit-log.service';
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
import { describeChanges } from './audit-changes';

/** How many change lines a row shows before folding the rest into "+N". */
const SHOWN_CHANGES = 3;

/** The shared status-chip colour of each action: green, blue, red, and amber for a copy taken or two clients made one. */
const ACTION_CHIPS: Record<AuditAction, string> = {
  Created: 'closed',
  Updated: 'confirmed',
  Deleted: 'urgent',
  Exported: 'recalled',
  Merged: 'recalled',
};

function changeLines(entry: AuditEntry, t: (key: string) => string): string[] {
  return entry.action === 'Exported'
    ? [t('auditLog.exported')]
    : describeChanges(entry.changes, t('auditLog.changed'));
}

const COLUMNS: DataTableColumn<AuditEntry>[] = [
  {
    key: 'at',
    header: 'auditLog.at',
    sort: 'at',
    exportValue: (e) => formatDate(e.at, 'dd/MM/yyyy HH:mm:ss', 'en'),
  },
  { key: 'user', header: 'auditLog.user', sort: 'user', value: (e) => e.userName ?? '—' },
  {
    key: 'entity',
    header: 'auditLog.entity',
    sort: 'entity',
    exportValue: (e, t) => t('auditLog.entities.' + e.entity),
  },
  { key: 'key', header: 'auditLog.key', value: (e) => e.entityKey },
  {
    key: 'action',
    header: 'auditLog.action',
    sort: 'action',
    exportValue: (e, t) => t('auditLog.actions.' + e.action),
  },
  {
    key: 'changes',
    header: 'auditLog.changes',
    exportValue: (e, t) => changeLines(e, t).join('\n'),
  },
  // Narrow screens: after the record, when and who, what happened to it.
  { key: 'actionCompact', header: 'auditLog.action', layout: 'compact' },
];

const SUMMARY: DataTableSummary<AuditEntry> = { header: 'auditLog.entity', sort: 'entity' };

/**
 * The company's audit log: who changed its access, settings, catalogue and clients, and who deleted
 * a business record, newest first. Read-only; the API writes it with each change.
 */
@Component({
  selector: 'hvac-audit-log',
  imports: [
    DatePipe,
    DataTableComponent,
    DataTableCellDirective,
    DataTableSummaryCellDirective,
    MatChipsModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoModule,
  ],
  templateUrl: './audit-log.component.html',
  styleUrl: './audit-log.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AuditLogComponent {
  private readonly auditLog = inject(AuditLogService);
  private readonly transloco = inject(TranslocoService);

  protected readonly columns = COLUMNS;
  protected readonly summary = SUMMARY;
  protected readonly entities = AUDITED_ENTITIES;
  protected readonly actions = AUDIT_ACTIONS;
  protected readonly query = injectListQuery({
    viewId: 'audit-log',
    sort: 'at:desc',
    sortable: sortFields(COLUMNS, SUMMARY),
    filters: { entity: AUDITED_ENTITIES, action: AUDIT_ACTIONS, entityKey: 'text' },
  });
  protected readonly entries = injectPagedList(this.query.request, (request) =>
    this.auditLog.list(request),
  );

  protected setEntity(entity: string | null): void {
    this.query.setFilter('entity', entity);
  }

  protected setAction(action: AuditAction | null): void {
    this.query.setFilter('action', action);
  }

  /** Applied when the field is left or Enter is pressed: the key is matched whole. */
  protected setKey(event: Event): void {
    this.query.setFilter('entityKey', (event.target as HTMLInputElement).value);
  }

  /** The entry's changes, one line each; an export changed nothing and says so. */
  protected changeLines(entry: AuditEntry): string[] {
    return changeLines(entry, (key) => this.transloco.translate(key));
  }

  protected shown(lines: string[]): string[] {
    return lines.slice(0, SHOWN_CHANGES);
  }

  protected hidden(lines: string[]): number {
    return Math.max(0, lines.length - SHOWN_CHANGES);
  }

  protected actionClass(action: AuditAction): string {
    return `status-chip status-chip--${ACTION_CHIPS[action]}`;
  }
}
