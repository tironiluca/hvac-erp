import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoModule } from '@jsverse/transloco';
import { FGasRecord } from '../../core/models/fgas-record.model';

/** Asks why an F-Gas record is voided; closes with the reason, or with nothing when it is not. */
@Component({
  selector: 'hvac-fgas-void-dialog',
  imports: [
    DecimalPipe,
    ReactiveFormsModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoModule,
  ],
  templateUrl: './fgas-void-dialog.component.html',
  styles: 'mat-form-field { width: 100%; margin-top: 8px; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FGasVoidDialogComponent {
  protected readonly record = inject<FGasRecord>(MAT_DIALOG_DATA);
  private readonly dialogRef = inject<MatDialogRef<FGasVoidDialogComponent, string>>(MatDialogRef);

  protected readonly reason = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.pattern(/\S/), Validators.maxLength(500)],
  });

  protected submit(event: Event): void {
    event.preventDefault();
    if (this.reason.invalid) {
      this.reason.markAsTouched();
      return;
    }
    this.dialogRef.close(this.reason.value.trim());
  }
}
