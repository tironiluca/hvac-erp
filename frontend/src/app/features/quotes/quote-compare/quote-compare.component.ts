import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { NgTemplateOutlet, DatePipe, DecimalPipe } from '@angular/common';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { MatSlideToggleModule } from '@angular/material/slide-toggle';
import { MatTooltipModule } from '@angular/material/tooltip';
import { TranslocoModule } from '@jsverse/transloco';
import { catchError, forkJoin, of, switchMap, tap } from 'rxjs';
import { QuoteDetail, QuoteListItem } from '../../../core/models/quote.model';
import { QuotesService } from '../../../core/services/quotes.service';
import { quoteLabel, quoteStatusKey } from '../quote-display';
import { compareQuotes, onlyDifferences } from './quote-comparison';

type Side = 'left' | 'right';
/** What the pickers list: a quote of the series, or the other quote when it has another number. */
type Choice = Pick<
  QuoteListItem,
  'id' | 'number' | 'version' | 'revision' | 'createdAt' | 'currentStatus' | 'finalPrice'
>;

/**
 * Two quotes side by side (`/quotes/:left/compare/:right`): prices, units, work, incentives and site,
 * with what changed marked. The pickers offer the versions and revisions under the left one's number.
 */
@Component({
  selector: 'hvac-quote-compare',
  imports: [
    DatePipe,
    DecimalPipe,
    NgTemplateOutlet,
    RouterLink,
    MatButtonModule,
    MatChipsModule,
    MatFormFieldModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatSelectModule,
    MatSlideToggleModule,
    MatTooltipModule,
    TranslocoModule,
  ],
  templateUrl: './quote-compare.component.html',
  styleUrl: './quote-compare.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class QuoteCompareComponent {
  private readonly router = inject(Router);
  private readonly quotesService = inject(QuotesService);

  protected readonly sides: readonly Side[] = ['left', 'right'];
  protected readonly quoteLabel = quoteLabel;
  protected readonly statusKey = quoteStatusKey;
  protected readonly abs = Math.abs;

  protected readonly loading = signal(true);
  protected readonly pair = signal<Record<Side, QuoteDetail> | null>(null);
  private readonly series = signal<QuoteListItem[]>([]);
  protected readonly differencesOnly = signal(false);

  protected readonly choices = computed<Choice[]>(() => {
    const pair = this.pair();
    const listed = this.series();
    const others = pair ? [pair.left, pair.right] : [];
    return [...listed, ...others.filter((q) => !listed.some((l) => l.id === q.id))];
  });
  private readonly all = computed(() => {
    const pair = this.pair();
    return pair ? compareQuotes(pair.left, pair.right) : [];
  });
  protected readonly sections = computed(() =>
    this.differencesOnly() ? onlyDifferences(this.all()) : this.all(),
  );
  protected readonly identical = computed(() => onlyDifferences(this.all()).length === 0);

  constructor() {
    inject(ActivatedRoute)
      .paramMap.pipe(
        tap(() => this.loading.set(true)),
        switchMap((params) => {
          const left = Number(params.get('left'));
          return forkJoin({
            left: this.quotesService.getById(left),
            right: this.quotesService.getById(Number(params.get('right'))),
            series: this.quotesService.getSeries(left),
          }).pipe(catchError(() => of(null)));
        }),
        takeUntilDestroyed(),
      )
      .subscribe((loaded) => {
        this.pair.set(loaded && { left: loaded.left, right: loaded.right });
        this.series.set(loaded?.series ?? []);
        this.loading.set(false);
      });
  }

  /** Puts another quote on one side; the one already on the other side swaps the two. */
  protected pick(side: Side, id: number): void {
    const pair = this.pair();
    if (!pair) return;
    const ids = { left: pair.left.id, right: pair.right.id };
    const other: Side = side === 'left' ? 'right' : 'left';
    if (ids[other] === id) {
      ids[other] = ids[side];
    }
    ids[side] = id;
    void this.router.navigate(['/quotes', ids.left, 'compare', ids.right], { replaceUrl: true });
  }
}
