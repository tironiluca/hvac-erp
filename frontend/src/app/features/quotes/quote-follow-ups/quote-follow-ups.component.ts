import { ChangeDetectionStrategy, Component, inject, input, output, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpErrorResponse } from '@angular/common/http';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { finalize, Observable } from 'rxjs';
import { QuoteFollowUp } from '../../../core/models/quote.model';
import { QuotesService } from '../../../core/services/quotes.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { toLocalDateIso } from '../../../core/utils/date.util';
import {
  FollowUpDialogComponent,
  FollowUpDialogData,
  FollowUpDialogResult,
} from '../follow-up-dialog/follow-up-dialog.component';

/**
 * What there is to do about a quote, then what was done. It shows what it is given: after a change it
 * says so, and the quote is read again.
 */
@Component({
  selector: 'hvac-quote-follow-ups',
  imports: [DatePipe, MatButtonModule, MatIconModule, TranslocoModule],
  templateUrl: './quote-follow-ups.component.html',
  styleUrl: './quote-follow-ups.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuoteFollowUpsComponent {
  readonly quoteId = input.required<number>();
  readonly followUps = input<readonly QuoteFollowUp[]>([]);
  readonly changed = output<void>();

  private readonly quotes = inject(QuotesService);
  private readonly dialog = inject(MatDialog);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);

  /** A change is being saved: one at a time. */
  protected readonly saving = signal(false);

  protected overdue(followUp: QuoteFollowUp): boolean {
    return !followUp.doneAt && followUp.dueDate.slice(0, 10) < toLocalDateIso(new Date());
  }

  /** Adds a follow-up, or changes the one given. */
  protected edit(followUp?: QuoteFollowUp): void {
    const quoteId = this.quoteId();
    this.dialog
      .open<FollowUpDialogComponent, FollowUpDialogData, FollowUpDialogResult>(
        FollowUpDialogComponent,
        { data: { kind: 'follow-up', quoteId, followUp }, width: '480px' },
      )
      .afterClosed()
      .subscribe((result) => {
        if (result?.dueDate) {
          const { dueDate, note, ownerId } = result;
          this.save(
            this.quotes.saveFollowUp(quoteId, { dueDate, note, ownerId }, followUp?.id),
            'quotes.followUps.saved',
          );
        }
      });
  }

  protected toggleDone(followUp: QuoteFollowUp): void {
    this.save(this.quotes.setFollowUpDone(this.quoteId(), followUp.id, !followUp.doneAt));
  }

  protected remove(followUp: QuoteFollowUp): void {
    if (window.confirm(this.transloco.translate('quotes.followUps.removePrompt'))) {
      this.save(this.quotes.deleteFollowUp(this.quoteId(), followUp.id));
    }
  }

  private save(change: Observable<unknown>, message?: string): void {
    if (this.saving()) return;
    this.saving.set(true);
    change.pipe(finalize(() => this.saving.set(false))).subscribe({
      next: () => {
        if (message) this.snackbar.success(this.transloco.translate(message));
        this.changed.emit();
      },
      error: (err: HttpErrorResponse) =>
        this.snackbar.error(
          err.status === 400 && err.error?.detail
            ? err.error.detail
            : this.transloco.translate('quotes.followUps.saveError'),
        ),
    });
  }
}
