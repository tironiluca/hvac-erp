import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { TranslocoModule } from '@jsverse/transloco';
import { ScheduleConflict } from '../../core/models/schedule-conflict.model';
import { UntilComponent } from '../planned-time/until.component';

/** Shows what the installers are already booked for; closes with true to book them anyway. */
@Component({
  selector: 'hvac-schedule-conflict-dialog',
  imports: [DatePipe, MatButtonModule, MatDialogModule, TranslocoModule, UntilComponent],
  templateUrl: './schedule-conflict-dialog.component.html',
  styles: `
    .conflicts {
      margin: 0;
      padding: 0;
      list-style: none;
    }
    li {
      display: flex;
      flex-direction: column;
      padding: 8px 0;
      border-top: 1px solid var(--mat-sys-outline-variant);
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class ScheduleConflictDialogComponent {
  protected readonly conflicts = inject<ScheduleConflict[]>(MAT_DIALOG_DATA);
}
