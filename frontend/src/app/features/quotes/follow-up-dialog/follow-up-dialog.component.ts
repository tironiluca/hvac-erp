import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { TranslocoModule } from '@jsverse/transloco';
import { catchError, of } from 'rxjs';
import { FollowUpOwner, QuoteFollowUp } from '../../../core/models/quote.model';
import { AuthService } from '../../../core/services/auth.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { fromLocalDateIso, toLocalDateIso } from '../../../core/utils/date.util';

/**
 * What the dialog asks: the notes of a recall with, if wanted, a day to call again; or a follow-up of
 * `quoteId`, new or the one given.
 */
export type FollowUpDialogData =
  { kind: 'recall' } | { kind: 'follow-up'; quoteId: number; followUp?: QuoteFollowUp };

/** What to save: the day as `yyyy-MM-dd`, absent when a recall has none; no owner leaves it as it is. */
export interface FollowUpDialogResult {
  dueDate?: string;
  note?: string;
  ownerId?: string;
}

/** Asks for a follow-up (day, note, owner) or for a recall's notes and next day. */
@Component({
  selector: 'hvac-follow-up-dialog',
  imports: [
    ReactiveFormsModule,
    MatButtonModule,
    MatDatepickerModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    TranslocoModule,
  ],
  providers: [provideNativeDateAdapter()],
  templateUrl: './follow-up-dialog.component.html',
  styles: 'mat-form-field { width: 100%; margin-top: 8px; }',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FollowUpDialogComponent {
  protected readonly data = inject<FollowUpDialogData>(MAT_DIALOG_DATA);
  private readonly dialogRef =
    inject<MatDialogRef<FollowUpDialogComponent, FollowUpDialogResult>>(MatDialogRef);
  private readonly me = inject(AuthService).currentUser()?.id ?? null;

  protected readonly recall = this.data.kind === 'recall';
  private readonly followUp = this.data.kind === 'follow-up' ? this.data.followUp : undefined;
  protected readonly title = this.recall
    ? 'quotes.recall'
    : this.followUp
      ? 'quotes.followUps.edit'
      : 'quotes.followUps.add';
  /** A new one is not due in the past; one already late may stay so. */
  protected readonly min = this.followUp ? null : new Date();

  protected readonly form = new FormGroup({
    dueDate: new FormControl<Date | null>(
      fromLocalDateIso(this.followUp?.dueDate.slice(0, 10)),
      this.recall ? [] : [Validators.required],
    ),
    note: new FormControl(this.followUp?.note ?? '', {
      nonNullable: true,
      validators: [Validators.maxLength(2000)],
    }),
    // A new one is the user's own unless given to somebody else.
    ownerId: new FormControl<string | null>(
      this.followUp ? (this.followUp.ownerId ?? null) : this.me,
    ),
  });

  private readonly offered = toSignal(
    this.data.kind === 'follow-up'
      ? inject(QuotesService)
          .followUpOwners(this.data.quoteId)
          .pipe(catchError(() => of<FollowUpOwner[]>([])))
      : of<FollowUpOwner[]>([]),
    { initialValue: [] },
  );
  /** Those it can be given to, and the one who has it even if they no longer work in the store. */
  protected readonly owners = computed<FollowUpOwner[]>(() => {
    const offered = this.offered();
    const has = this.followUp?.ownerId;
    return has && !offered.some((o) => o.id === has)
      ? [{ id: has, name: this.followUp?.ownerName ?? '' }, ...offered]
      : offered;
  });
  /** The user, offered by name only once the list is there: a new follow-up starts as theirs. */
  protected readonly unlistedMe = computed(() =>
    !this.followUp && !this.owners().some((o) => o.id === this.me) ? this.me : null,
  );

  protected submit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const { dueDate, note, ownerId } = this.form.getRawValue();
    this.dialogRef.close({
      dueDate: dueDate ? toLocalDateIso(dueDate) : undefined,
      note: note.trim() || undefined,
      ownerId: ownerId ?? undefined,
    });
  }
}
