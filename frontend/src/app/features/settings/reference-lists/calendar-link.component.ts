import { Clipboard } from '@angular/cdk/clipboard';
import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  input,
  linkedSignal,
  output,
  signal,
} from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { Observable } from 'rxjs';
import { environment } from '../../../../environments/environment';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';

/**
 * The private address of an installer's calendar: made, replaced or removed at once, without the form's Save. The API
 * keeps no copy of it, so it is shown while the dialog that made it is open and never again.
 */
@Component({
  selector: 'hvac-calendar-link',
  imports: [
    DatePipe,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    TranslocoModule,
  ],
  templateUrl: './calendar-link.component.html',
  styleUrl: './calendar-link.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CalendarLinkComponent {
  private readonly lists = inject(ReferenceListsService);
  private readonly snackbar = inject(SnackbarService);
  private readonly transloco = inject(TranslocoService);
  private readonly clipboard = inject(Clipboard);

  readonly installerId = input.required<number>();
  /** When the address they have was made; null while they have none. */
  readonly createdAt = input<string | null>(null);
  /** The address was made, replaced or removed. */
  readonly changed = output<void>();

  protected readonly since = linkedSignal(() => this.createdAt());
  protected readonly busy = signal(false);
  private readonly key = signal<string | null>(null);
  /** The address just made, in the language it was made in. */
  protected readonly address = computed(() => {
    const key = this.key();
    return (
      key &&
      `${environment.apiUrl}/calendar-feeds/${key}.ics?lang=${this.transloco.getActiveLang()}`
    );
  });

  protected make(): void {
    if (this.busy() || (this.since() && !this.sure('replacePrompt'))) return;
    this.run(this.lists.createCalendarLink(this.installerId()), ({ key, createdAt }) => {
      this.key.set(key);
      this.since.set(createdAt);
    });
  }

  protected remove(): void {
    if (this.busy() || !this.sure('removePrompt')) return;
    this.run(this.lists.removeCalendarLink(this.installerId()), () => {
      this.key.set(null);
      this.since.set(null);
    });
  }

  protected copy(address: string): void {
    if (this.clipboard.copy(address)) {
      this.snackbar.success(this.transloco.translate('referenceLists.calendar.copied'));
    }
  }

  private sure(prompt: 'replacePrompt' | 'removePrompt'): boolean {
    return window.confirm(this.transloco.translate(`referenceLists.calendar.${prompt}`));
  }

  private run<T>(request$: Observable<T>, done: (result: T) => void): void {
    this.busy.set(true);
    request$.subscribe({
      next: (result) => {
        this.busy.set(false);
        done(result);
        this.changed.emit();
      },
      error: (err: unknown) => {
        this.busy.set(false);
        const text = apiErrorMessage(
          err,
          this.transloco.translate('referenceLists.calendar.error'),
        );
        if (text) this.snackbar.error(text);
      },
    });
  }
}
