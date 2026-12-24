import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule } from '@angular/material/dialog';
import { TranslocoModule } from '@jsverse/transloco';
import { UnscheduledJob } from '../../../core/models/appointment.model';
import { InstallerSummary } from '../../../core/models/installation.model';

/** Asks who of a crew goes on a repair visit, which takes one installer; closes with their id in a list. */
@Component({
  selector: 'hvac-visit-installer-dialog',
  imports: [MatButtonModule, MatDialogModule, TranslocoModule],
  template: `
    <h2 mat-dialog-title>{{ 'installations.calendar.whoGoes' | transloco }}</h2>
    <mat-dialog-content>
      <p>{{ data.visit.clientName }} · {{ data.visit.reference }}</p>
      <div class="people">
        @for (installer of data.installers; track installer.id) {
          <button mat-stroked-button type="button" [mat-dialog-close]="[installer.id]">
            {{ installer.name }}
          </button>
        }
      </div>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button mat-button type="button" mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
    </mat-dialog-actions>
  `,
  styles: `
    .people {
      display: flex;
      flex-direction: column;
      gap: 8px;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class VisitInstallerDialogComponent {
  protected readonly data = inject<{
    visit: Pick<UnscheduledJob, 'clientName' | 'reference'>;
    installers: InstallerSummary[];
  }>(MAT_DIALOG_DATA);
}
