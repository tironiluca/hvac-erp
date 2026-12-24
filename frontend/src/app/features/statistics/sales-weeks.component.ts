import { formatDate } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  LOCALE_ID,
  computed,
  inject,
  input,
} from '@angular/core';
import { TranslocoModule } from '@jsverse/transloco';
import type { StatisticsWeek } from '../../core/models/statistics.model';
import { monthKey, weeksByMonth } from './sales-report';

/** Quotes and confirmations by week, one row a month: the stronger the colour, the more in that week. */
@Component({
  selector: 'hvac-sales-weeks',
  imports: [TranslocoModule],
  templateUrl: './sales-weeks.component.html',
  styleUrl: './sales-weeks.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SalesWeeksComponent {
  private readonly locale = inject(LOCALE_ID);

  readonly weeks = input.required<StatisticsWeek[]>();

  protected readonly rows = computed(() => {
    const weeks = this.weeks();
    // Each half by its own busiest week: there are always fewer confirmations than quotes.
    const most = (count: (week: StatisticsWeek) => number) => Math.max(1, ...weeks.map(count));
    const [issued, purchases] = [most((w) => w.issuedCount), most((w) => w.purchaseCount)];
    return weeksByMonth(weeks).map((month) => ({
      name: monthKey(month.year, month.month),
      issued: month.weeks.map(
        (w) => w && { days: this.days(w), count: w.issuedCount, share: w.issuedCount / issued },
      ),
      purchases: month.weeks.map(
        (w) =>
          w && { days: this.days(w), count: w.purchaseCount, share: w.purchaseCount / purchases },
      ),
    }));
  });

  /** `30/11 – 06/12` */
  private days({ monday }: StatisticsWeek): string {
    const first = Date.parse(monday);
    return [first, first + 6 * 86_400_000]
      .map((day) => formatDate(day, 'dd/MM', this.locale, 'UTC'))
      .join(' – ');
  }
}
