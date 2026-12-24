import {
  ChangeDetectionStrategy,
  Component,
  computed,
  inject,
  signal,
  viewChild,
} from '@angular/core';
import { CurrencyPipe, DecimalPipe, PercentPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { Subject, catchError, forkJoin, map, of, switchMap } from 'rxjs';
import { StatisticsService } from '../../core/services/statistics.service';
import { CurrentUserService } from '../../core/services/current-user.service';
import { LookupsService } from '../../core/services/lookups.service';
import type {
  SalesDimension,
  Statistics,
  StatisticsQuery,
} from '../../core/models/statistics.model';
import { exportFile } from '../../shared/data-table/table-export';
import { FunFactsComponent } from './fun-facts.component';
import { OperationsReportComponent } from './operations-report.component';
import { SalesBreakdownComponent } from './sales-breakdown.component';
import { SalesWeeksComponent } from './sales-weeks.component';
import { ageRange, monthKey, rate, salesRows, validSalesRange } from './sales-report';

@Component({
  selector: 'hvac-sales-report',
  imports: [
    CurrencyPipe,
    DecimalPipe,
    PercentPipe,
    FormsModule,
    FunFactsComponent,
    MatButtonModule,
    OperationsReportComponent,
    SalesBreakdownComponent,
    SalesWeeksComponent,
    TranslocoModule,
  ],
  templateUrl: './sales-report.component.html',
  styleUrl: './sales-report.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class SalesReportComponent {
  private api = inject(StatisticsService);
  private lookups = inject(LookupsService);
  private transloco = inject(TranslocoService);
  private breakdown = viewChild(SalesBreakdownComponent);
  private operations = viewChild(OperationsReportComponent);
  private requests = new Subject<StatisticsQuery>();

  protected stores = inject(CurrentUserService).listStores;
  protected lookupsFailed = signal(false);
  protected options = toSignal(
    forkJoin({
      operators: this.lookups.getOperators(),
      sources: this.lookups.getClientSources(),
      departments: this.lookups.getQuoteDepartments(),
    }).pipe(
      catchError(() => {
        this.lookupsFailed.set(true);
        return of({ operators: [], sources: [], departments: [] });
      }),
    ),
    { initialValue: { operators: [], sources: [], departments: [] } },
  );
  protected to = new Date().toISOString().slice(0, 10);
  protected from = this.to.slice(0, 7) + '-01';
  protected storeId: number | null = null;
  protected operatorId: number | null = null;
  protected department = '';
  protected sourceId: number | null = null;

  protected by = signal<SalesDimension>('Agent');
  protected report = signal<Statistics | null>(null);
  protected applied = signal<StatisticsQuery | null>(null);
  protected loading = signal(false);
  protected failed = signal(false);
  protected readonly validRange = validSalesRange;
  protected readonly monthKey = monthKey;
  protected readonly ageRange = ageRange;
  protected readonly countRate = computed(() => {
    const r = this.report();
    return r ? rate(r.cohortConfirmedCount, r.issuedCount) : null;
  });
  protected readonly valueRate = computed(() => {
    const r = this.report();
    return r ? rate(r.cohortConfirmedValue, r.issuedValue) : null;
  });
  /** The units' part of what was bought; the rest is work. */
  protected readonly unitsRate = computed(() => {
    const r = this.report();
    return r
      ? rate(r.purchaseUnitsValue, r.purchaseUnitsValue + r.purchaseInstallationValue)
      : null;
  });
  protected readonly recalledRate = computed(() => {
    const cycle = this.report()?.cycle;
    return cycle ? rate(cycle.recalledConfirmedCount, cycle.recalledCount) : null;
  });
  /** The quotes of the same period nobody was called back about. */
  protected readonly notRecalledRate = computed(() => {
    const r = this.report();
    return r
      ? rate(
          r.cohortConfirmedCount - r.cycle.recalledConfirmedCount,
          r.issuedCount - r.cycle.recalledCount,
        )
      : null;
  });
  protected readonly maxOpen = computed(() =>
    Math.max(1, ...(this.report()?.cycle.open ?? []).map((a) => a.count)),
  );
  protected readonly maxIssued = computed(() =>
    Math.max(1, ...(this.report()?.months ?? []).map((m) => m.issuedCount)),
  );

  constructor() {
    this.requests
      .pipe(
        switchMap((query) =>
          this.api.get(query).pipe(
            map((report) => ({ report, query })),
            catchError(() => of(null)),
          ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe((result) => {
        this.report.set(result?.report ?? null);
        this.applied.set(result?.query ?? null);
        this.failed.set(result === null);
        this.loading.set(false);
      });
    this.load();
  }

  protected load(): void {
    if (!validSalesRange(this.from, this.to)) return;
    this.loading.set(true);
    this.failed.set(false);
    this.report.set(null);
    this.applied.set(null);
    this.requests.next({
      from: this.from,
      to: this.to,
      storeId: this.storeId ?? undefined,
      operatorId: this.operatorId ?? undefined,
      department: this.department || undefined,
      sourceId: this.sourceId ?? undefined,
    });
  }

  protected async download(): Promise<void> {
    const report = this.report();
    const query = this.applied();
    if (!report || !query) return;
    const translate = (key: string) => this.transloco.translate(key);
    const all = translate('table.any');
    const rows = [
      ...salesRows(report, translate),
      ...(this.breakdown()?.exportRows(translate) ?? []),
      ...(this.operations()?.exportRows(translate) ?? []),
    ];
    // Capture the applied scope, not unsubmitted changes to the filter form.
    rows.splice(
      1,
      0,
      [translate('workspace.store'), '', query.storeId ?? all],
      [translate('statistics.operator'), '', query.operatorId ?? all],
      [translate('statistics.department'), '', query.department ?? all],
      [translate('statistics.clientSource'), '', query.sourceId ?? all],
    );
    const blob = await exportFile(rows, 'csv');
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `sales-${report.from}-${report.to}.csv`;
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
