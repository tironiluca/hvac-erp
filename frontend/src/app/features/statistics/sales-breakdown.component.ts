import { CurrencyPipe, PercentPipe, formatCurrency } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  LOCALE_ID,
  computed,
  inject,
  input,
  linkedSignal,
  model,
} from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { TranslocoModule } from '@jsverse/transloco';
import type {
  SalesBreakdown,
  SalesDimension,
  StatisticsQuery,
} from '../../core/models/statistics.model';
import { StatisticsService } from '../../core/services/statistics.service';
import { rate } from './sales-report';

/** The sales report's quotes by agent, store, brand…: how much was quoted, and how much of it got a yes. */
@Component({
  selector: 'hvac-sales-breakdown',
  imports: [CurrencyPipe, PercentPipe, FormsModule, TranslocoModule],
  templateUrl: './sales-breakdown.component.html',
  styleUrl: './sales-breakdown.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SalesBreakdownComponent {
  private readonly api = inject(StatisticsService);
  private readonly locale = inject(LOCALE_ID);

  /** The period and filters the report shows. */
  readonly query = input.required<StatisticsQuery>();
  /** Whether the user has more than one store to compare. */
  readonly stores = input(false);
  /** The departments' names, by code. */
  readonly departments = input<{ code: string; label: string }[]>([]);

  /** Kept by the report, which draws this anew for every period. */
  readonly by = model<SalesDimension>('Agent');
  protected readonly dimensions = computed<SalesDimension[]>(() => [
    'Agent',
    ...(this.stores() ? (['Store'] as const) : []),
    'Department',
    'Source',
    'Incentive',
    'PriceRange',
    'Brand',
    'Unit',
    'Refrigerant',
  ]);

  protected readonly found = rxResource({
    params: () => ({ ...this.query(), by: this.by() }),
    stream: ({ params }) => this.api.breakdown(params),
  });
  /** The last answer, so that the table does not blink while the next one loads. */
  protected readonly shown = linkedSignal<
    { value?: SalesBreakdown; loading: boolean },
    SalesBreakdown | undefined
  >({
    source: () => ({
      value: this.found.hasValue() ? this.found.value() : undefined,
      loading: this.found.isLoading(),
    }),
    computation: ({ value, loading }, before) => value ?? (loading ? before?.value : undefined),
  });
  protected readonly rows = computed(() =>
    (this.shown()?.rows ?? []).map((r) => ({
      ...r,
      name: this.nameOf(r.name),
      rate: rate(r.confirmedCount, r.issuedCount),
    })),
  );

  /** Departments come as codes and price ranges as `1000-2000`, or `10000-` for all above. */
  private nameOf(name: string | null): string | null {
    const by = this.shown()?.by;
    if (by === 'Department') return this.departments().find((d) => d.code === name)?.label ?? name;
    if (by !== 'PriceRange' || !name) return name;
    const [from, to] = name
      .split('-')
      .map((euro) => euro && formatCurrency(+euro, this.locale, '€', 'EUR', '1.0-0'));
    return to ? `${from} – ${to}` : `${from} +`;
  }

  /** What the table shows, for the report's CSV. */
  exportRows(translate: (key: string) => string): (string | number)[][] {
    const shown = this.shown();
    if (!shown) return [];
    const by = translate('statistics.by.' + shown.by);
    const kind = shown.countsUnits ? 'statistics.by.units.' : 'statistics.by.quotes.';
    return this.rows().flatMap((r) => {
      const when = `${by}: ${r.name ?? translate('statistics.by.none')}`;
      return [
        [translate(kind + 'issued'), when, r.issuedCount],
        [translate(kind + 'confirmed'), when, r.confirmedCount],
        [translate(kind + 'issuedValue'), when, r.issuedValue],
        [translate(kind + 'confirmedValue'), when, r.confirmedValue],
      ];
    });
  }
}
