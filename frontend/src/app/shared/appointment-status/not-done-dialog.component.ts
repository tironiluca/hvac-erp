import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoModule } from '@jsverse/transloco';

/** Asks why an appointment was not done; closes with the reason. */
@Component({
  selector: 'hvac-not-done-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoModule,
  ],
  template: `
    <h2 mat-dialog-title>{{ 'appointments.notDone.title' | transloco }}</h2>
    <form (submit)="$event.preventDefault(); submit()">
      <mat-dialog-content>
        <p>{{ 'appointments.notDone.hint' | transloco }}</p>
        <mat-form-field appearance="outline">
          <mat-label>{{ 'appointments.notDone.reason' | transloco }}</mat-label>
          <textarea matInput rows="3" maxlength="500" [formControl]="reason"></textarea>
          <mat-error>{{ 'appointments.notDone.reasonRequired' | transloco }}</mat-error>
        </mat-form-field>
      </mat-dialog-content>
      <mat-dialog-actions align="end">
        <button mat-button type="button" mat-dialog-close>{{ 'common.cancel' | transloco }}</button>
        <button mat-flat-button type="submit">{{ 'common.save' | transloco }}</button>
      </mat-dialog-actions>
    </form>
  `,
  styles: `
    mat-form-field {
      width: 100%;
    }
  `,
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class NotDoneDialogComponent {
  private readonly ref = inject<MatDialogRef<NotDoneDialogComponent, string>>(MatDialogRef);
  protected readonly reason = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.pattern(/\S/)],
  });

  protected submit(): void {
    if (this.reason.valid) this.ref.close(this.reason.value.trim());
    else this.reason.markAsTouched();
  }
}
