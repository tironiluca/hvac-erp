import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { TranslocoModule } from '@jsverse/transloco';
import { QuoteListItem } from '../../../core/models/quote.model';
import { quoteLabel, quoteStatusKey } from '../quote-display';

/**
 * The versions and revisions under a quote's number as links, with *Compare*. Shows nothing while the
 * quote is the only one.
 */
@Component({
  selector: 'hvac-quote-series',
  imports: [DecimalPipe, RouterLink, MatButtonModule, MatIconModule, TranslocoModule],
  templateUrl: './quote-series.component.html',
  styleUrl: './quote-series.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuoteSeriesComponent {
  /** Oldest first, the current quote included. */
  readonly series = input.required<readonly QuoteListItem[]>();
  readonly currentId = input.required<number>();

  /** The two quotes *Compare* opens: this one with the next, or for the last with the one before. */
  protected readonly comparison = computed(() => {
    const ids = this.series().map((q) => q.id);
    const at = ids.indexOf(this.currentId());
    if (ids.length < 2 || at < 0) return null;
    return at < ids.length - 1 ? [ids[at], ids[at + 1]] : [ids[at - 1], ids[at]];
  });
  protected readonly quoteLabel = quoteLabel;
  protected readonly statusKey = quoteStatusKey;
}
