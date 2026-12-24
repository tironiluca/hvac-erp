import { DecimalPipe, PercentPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, input } from '@angular/core';
import { rxResource } from '@angular/core/rxjs-interop';
import { TranslocoModule } from '@jsverse/transloco';
import type { StatisticsQuery } from '../../core/models/statistics.model';
import { StatisticsService } from '../../core/services/statistics.service';
import { rate } from './sales-report';

/** How the work goes in the report's period and store: the wait for an installation, repairs, and jobs done. */
@Component({
  selector: 'hvac-operations-report',
  imports: [DecimalPipe, PercentPipe, TranslocoModule],
  templateUrl: './operations-report.component.html',
  styleUrl: './operations-report.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class OperationsReportComponent {
  private readonly api = inject(StatisticsService);

  /** What the report shows. Only its period and store matter here. */
  readonly query = input.required<StatisticsQuery>();

  protected readonly found = rxResource({
    params: () => ({ from: this.query().from, to: this.query().to, storeId: this.query().storeId }),
    stream: ({ params }) => this.api.operations(params),
  });
  protected readonly report = computed(() =>
    this.found.hasValue() ? this.found.value() : undefined,
  );
  /** Of the jobs somebody gave a result. */
  protected readonly doneRate = computed(() => {
    const jobs = this.report()?.jobs;
    return jobs ? rate(jobs.done, jobs.done + jobs.notDone) : null;
  });

  protected readonly crews = computed(() =>
    (this.report()?.crews ?? []).map((crew) => ({
      ...crew,
      rate: rate(crew.bookedHalfDays, crew.availableHalfDays),
    })),
  );

  /** The same figures, for the report's CSV. */
  exportRows(translate: (key: string) => string): (string | number)[][] {
    const r = this.report();
    if (!r) return [];
    const period = `${r.from} – ${r.to}`;
    const row = (key: string, value: number | null, when = period) => [
      translate('statistics.work.' + key),
      when,
      value ?? '',
    ];
    return [
      row('leadTime', r.installations.medianDays),
      row('leadTimeCount', r.installations.count),
      row('leadTimeWithin30', r.installations.within30Days),
      ...r.repairs.flatMap((repairs) => {
        const type = translate('repairs.types.' + repairs.type);
        return [
          row('openedCount', repairs.openedCount, type),
          row('closedCount', repairs.closedCount, type),
          row('closedDays', repairs.medianDays, type),
          row('closedWithin7', repairs.within7Days, type),
        ];
      }),
      row('jobsDone', r.jobs.done),
      row('jobsNotDone', r.jobs.notDone),
      row('jobsOpen', r.jobs.open),
      ...this.crews().flatMap((crew) => {
        const number =
          crew.crew === null
            ? translate('statistics.work.noCrew')
            : `${translate('installations.crew')} ${crew.crew}`;
        const name = [number, crew.storeName].filter(Boolean).join(' · ');
        return [
          row('crewAvailable', crew.availableHalfDays, name),
          row('crewBooked', crew.bookedHalfDays, name),
          row('crewExtra', crew.extraHalfDays, name),
        ];
      }),
    ];
  }
}
