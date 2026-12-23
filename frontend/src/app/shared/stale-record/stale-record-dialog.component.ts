import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { TranslocoModule } from '@jsverse/transloco';
import { RecordChange } from '../../core/models/stale-record.model';

export interface StaleRecordDialogData {
  change: RecordChange;
  link: unknown[];
  canReplace: boolean;
}

/** Closes with what to do; undefined to go on editing. */
export type StaleRecordAnswer = 'reload' | 'replace' | undefined;

/** Says that someone else saved a record while it was open here, and what can be done about it. */
@Component({
  selector: 'hvac-stale-record-dialog',
  imports: [DatePipe, MatButtonModule, MatDialogModule, MatIconModule, RouterLink, TranslocoModule],
  templateUrl: './stale-record-dialog.component.html',
  styles: `
    p {
      margin: 0 0 12px;
    }
    a {
      display: inline-flex;
      align-items: center;
      gap: 4px;
    }
    mat-icon {
      width: 18px;
      height: 18px;
      font-size: 18px;
    }
    mat-dialog-actions {
      flex-wrap: wrap;
      gap: 8px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StaleRecordDialogComponent {
  protected readonly data = inject<StaleRecordDialogData>(MAT_DIALOG_DATA);
}
