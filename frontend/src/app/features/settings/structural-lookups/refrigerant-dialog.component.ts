import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { StructuralLookup } from '../../../core/models/lookup.model';
import { PlatformLookupsService } from '../../../core/services/platform-lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { DESIGNATION, STRUCTURAL_LOOKUP_LIMITS } from './structural-lookups';

/** Adds a refrigerant: its designation, its global warming potential and its safety class. Closes with the row. */
@Component({
  selector: 'hvac-refrigerant-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatInputModule,
    MatProgressSpinnerModule,
    TranslocoModule,
  ],
  templateUrl: './refrigerant-dialog.component.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class RefrigerantDialogComponent {
  private readonly dialogRef = inject(MatDialogRef<RefrigerantDialogComponent, StructuralLookup>);
  private readonly lookups = inject(PlatformLookupsService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);

  protected readonly limits = STRUCTURAL_LOOKUP_LIMITS;
  protected readonly submitting = signal(false);
  protected readonly form = new FormGroup({
    code: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(DESIGNATION)],
    }),
    label: new FormControl('', { nonNullable: true }),
    gwp: new FormControl<number | null>(null, [
      Validators.required,
      Validators.min(0),
      Validators.max(this.limits.maxGwp),
    ]),
    safetyClass: new FormControl('', { nonNullable: true }),
  });

  protected submit(): void {
    if (this.form.invalid || this.submitting()) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const code = value.code.trim();
    this.submitting.set(true);
    this.lookups
      .createRefrigerant({
        code,
        label: value.label.trim() || code,
        gwp: Number(value.gwp),
        safetyClass: value.safetyClass.trim() || null,
      })
      .subscribe({
        next: (row) => {
          this.snackbar.success(this.transloco.translate('structuralLookups.saved'));
          this.dialogRef.close(row);
        },
        error: (err: unknown) => {
          this.submitting.set(false);
          const message = apiErrorMessage(err, this.transloco.translate('admin.saveError'));
          if (message) this.snackbar.error(message);
        },
      });
  }
}
