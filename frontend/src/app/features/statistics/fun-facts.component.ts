import { formatCurrency, formatDate, formatNumber, formatPercent } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  LOCALE_ID,
  computed,
  inject,
  input,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { MatIconModule } from '@angular/material/icon';
import { RouterLink } from '@angular/router';
import { TranslocoModule } from '@jsverse/transloco';
import type { FunFacts, StatisticsQuery } from '../../core/models/statistics.model';
import { LanguageService } from '../../core/services/language.service';
import { StatisticsService } from '../../core/services/statistics.service';

interface FunFact {
  /** Its texts are `statistics.fun.<key>` and `statistics.fun.<key>Detail`. */
  key: string;
  icon: string;
  value: string;
  /** What the value counts, such as `hours`: a text of its own. */
  unit?: string;
  detail: Record<string, string | number>;
  quote?: { id: number; reference: string };
}

/** The records of the report's period and filters, a card each; what there is nothing to tell about has none. */
@Component({
  selector: 'hvac-fun-facts',
  imports: [MatIconModule, RouterLink, TranslocoModule],
  templateUrl: './fun-facts.component.html',
  styleUrl: './fun-facts.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class FunFactsComponent {
  private readonly api = inject(StatisticsService);
  private readonly locale = inject(LOCALE_ID);
  private readonly language = inject(LanguageService);

  readonly query = input.required<StatisticsQuery>();

  protected readonly found = rxResource({
    params: () => this.query(),
    stream: ({ params }) => this.api.funFacts(params),
  });
  protected readonly facts = computed(() =>
    this.found.hasValue() ? this.factsOf(this.found.value()) : [],
  );

  private factsOf(found: FunFacts): FunFact[] {
    const number = (value: number) => formatNumber(value, this.locale, '1.0-1');
    const day = (date: string) => formatDate(date, 'dd/MM/yyyy', this.locale, 'UTC');
    const {
      installed,
      favouriteWeekday,
      recordDay,
      longestStreak,
      fastestYes,
      mostRemade,
      lowGwpShare,
    } = found;
    const facts: FunFact[] = [];
    if (fastestYes) {
      const { hours, quoteId, reference } = fastestYes;
      const inDays = hours >= 48;
      facts.push({
        key: 'fastestYes',
        icon: 'bolt',
        value: number(inDays ? hours / 24 : hours),
        unit: inDays ? 'days' : 'hours',
        detail: {},
        quote: { id: quoteId, reference },
      });
    }
    if (recordDay) {
      facts.push({
        key: 'recordDay',
        icon: 'emoji_events',
        value: formatCurrency(recordDay.value, this.locale, '€', 'EUR', '1.0-0'),
        detail: { count: recordDay.count, date: day(recordDay.date) },
      });
    }
    if (longestStreak) {
      facts.push({
        key: 'streak',
        icon: 'local_fire_department',
        value: number(longestStreak.days),
        unit: 'days',
        detail: { from: day(longestStreak.from), to: day(longestStreak.to) },
      });
    }
    if (favouriteWeekday) {
      facts.push({
        key: 'weekday',
        icon: 'event_available',
        value: this.weekday(favouriteWeekday.day),
        detail: { count: favouriteWeekday.count, total: favouriteWeekday.total },
      });
    }
    if (mostRemade) {
      facts.push({
        key: 'remade',
        icon: 'forum',
        value: number(mostRemade.remakes),
        unit: 'remakes',
        detail: {},
        quote: { id: mostRemade.quoteId, reference: mostRemade.reference },
      });
    }
    if (installed) {
      facts.push({
        key: 'installed',
        icon: 'ac_unit',
        value: number(installed.btu),
        unit: 'btu',
        detail: { count: installed.units },
      });
    }
    if (lowGwpShare !== null) {
      facts.push({
        key: 'lowGwp',
        icon: 'eco',
        value: formatPercent(lowGwpShare, this.locale),
        detail: {},
      });
    }
    return facts;
  }

  /** In the language of the page, which has no date formats of its own. */
  private weekday(day: NonNullable<FunFacts['favouriteWeekday']>['day']): string {
    const sunday = Date.UTC(2023, 0, 1);
    const index = [
      'Sunday',
      'Monday',
      'Tuesday',
      'Wednesday',
      'Thursday',
      'Friday',
      'Saturday',
    ].indexOf(day);
    return new Intl.DateTimeFormat(this.language.lang(), {
      weekday: 'long',
      timeZone: 'UTC',
    }).format(sunday + index * 86_400_000);
  }
}
