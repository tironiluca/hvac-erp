import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { StructuralLookup } from '../../../core/models/lookup.model';
import { PlatformLookupsService } from '../../../core/services/platform-lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { HEX_COLOR, STRUCTURAL_LOOKUP_LIMITS, StructuralLookupKind } from './structural-lookups';

export interface StructuralLookupDialogData {
  kind: StructuralLookupKind;
  row: StructuralLookup;
}

/**
 * Edits one row of a structural lookup: label, description, colour (or, for a refrigerant, its global
 * warming potential), order and — unless the
 * application relies on its code — whether it is still offered. Closes with the saved row.
 */
@Component({
  selector: 'hvac-structural-lookup-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatProgressSpinnerModule,
    MatSlideToggleModule,
    TranslocoModule,
  ],
  templateUrl: './structural-lookup-dialog.component.html',
  styleUrl: './structural-lookup-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class StructuralLookupDialogComponent {
  private readonly dialogRef = inject(
    MatDialogRef<StructuralLookupDialogComponent, StructuralLookup>,
  );
  private readonly lookups = inject(PlatformLookupsService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);
  protected readonly data = inject<StructuralLookupDialogData>(MAT_DIALOG_DATA);

  protected readonly row = this.data.row;
  protected readonly limits = STRUCTURAL_LOOKUP_LIMITS;
  protected readonly submitting = signal(false);
  protected readonly form = new FormGroup({
    label: new FormControl(this.row.label, {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(this.limits.label)],
    }),
    description: new FormControl(this.row.description ?? '', {
      nonNullable: true,
      validators: [Validators.maxLength(this.limits.description)],
    }),
    color: new FormControl(this.row.color ?? '', {
      nonNullable: true,
      validators: [Validators.pattern(HEX_COLOR)],
    }),
    sortOrder: new FormControl<number | null>(this.row.sortOrder, [
      Validators.required,
      Validators.pattern(/^\d+$/),
      Validators.min(0),
      Validators.max(this.limits.maxSortOrder),
    ]),
    gwp: new FormControl<number | null>(
      { value: this.row.gwp, disabled: !this.data.kind.refrigerants },
      [Validators.required, Validators.min(0), Validators.max(this.limits.maxGwp)],
    ),
    active: new FormControl(
      { value: this.row.active, disabled: this.row.required },
      { nonNullable: true },
    ),
  });

  /** The colour picker's value: the colour typed, or black while there is none (it needs one). */
  protected pickerValue(): string {
    const color = this.form.controls.color.value;
    return HEX_COLOR.test(color) ? color.toLowerCase() : '#000000';
  }

  protected pick(value: string): void {
    this.form.controls.color.setValue(value.toUpperCase());
    this.form.controls.color.markAsDirty();
  }

  protected clearColor(): void {
    this.form.controls.color.setValue('');
    this.form.controls.color.markAsDirty();
  }

  protected submit(): void {
    if (this.form.invalid || this.submitting()) {
      this.form.markAllAsTouched();
      return;
    }
    const value = this.form.getRawValue();
    const color = value.color.trim();
    const description = value.description.trim();
    this.submitting.set(true);
    this.lookups
      .update(this.data.kind.kind, this.row.code, {
        label: value.label.trim(),
        description: description || null,
        color: color ? color.toUpperCase() : null,
        sortOrder: Number(value.sortOrder),
        gwp: value.gwp,
        active: value.active,
      })
      .subscribe({
        next: (saved) => {
          this.snackbar.success(this.transloco.translate('structuralLookups.saved'));
          this.dialogRef.close(saved);
        },
        error: (err: unknown) => {
          this.submitting.set(false);
          const message = apiErrorMessage(err, this.transloco.translate('admin.saveError'));
          if (message) this.snackbar.error(message);
        },
      });
  }

  protected cancel(): void {
    this.dialogRef.close();
  }
}
