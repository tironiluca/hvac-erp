import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { TranslocoModule } from '@jsverse/transloco';
import { catchError, debounceTime, distinctUntilChanged, of, switchMap } from 'rxjs';
import { Client } from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';

export interface DuplicateQuoteDialogData {
  /** The quote's number as written, for the title. */
  number: string;
  clientId: number;
  clientName: string;
}

/** The client the duplicate is for. */
export type DuplicateQuoteDialogResult = number;

type Pick = { id: number; fullName: string };

/** Asks which client a duplicated quote is for: the quote's own, unless another is picked. */
@Component({
  selector: 'hvac-duplicate-quote-dialog',
  imports: [
    ReactiveFormsModule,
    MatAutocompleteModule,
    MatButtonModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    TranslocoModule,
  ],
  templateUrl: './duplicate-quote-dialog.component.html',
  styles: 'mat-form-field { width: 100%; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class DuplicateQuoteDialogComponent {
  protected readonly data = inject<DuplicateQuoteDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef =
    inject<MatDialogRef<DuplicateQuoteDialogComponent, DuplicateQuoteDialogResult>>(MatDialogRef);
  private readonly clients = inject(ClientsService);

  protected readonly client = new FormControl<Pick | string>(
    { id: this.data.clientId, fullName: this.data.clientName },
    {
      nonNullable: true,
      validators: [(control) => (typeof control.value === 'object' ? null : { required: true })],
    },
  );
  protected readonly form = new FormGroup({ client: this.client });
  protected readonly options = signal<Client[]>([]);
  private readonly value = toSignal(this.client.valueChanges, { initialValue: this.client.value });
  protected readonly anotherClient = computed(() => {
    const value = this.value();
    return typeof value === 'object' && value.id !== this.data.clientId;
  });

  constructor() {
    this.client.valueChanges
      .pipe(
        debounceTime(300),
        distinctUntilChanged(),
        switchMap((value) =>
          typeof value === 'string' && value.trim().length >= 2
            ? this.clients.search(value.trim()).pipe(catchError(() => of([])))
            : of([]),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((found) => this.options.set(found));
  }

  protected display(value: Pick | string | null): string {
    return typeof value === 'string' ? value : (value?.fullName ?? '');
  }

  protected submit(): void {
    const value = this.client.value;
    if (typeof value === 'string') {
      this.client.markAsTouched();
      return;
    }
    this.dialogRef.close(value.id);
  }
}
