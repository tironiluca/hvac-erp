import type { Dashboard } from '../../core/models/dashboard.model';
import { fromLocalDateIso, toLocalDateIso } from '../../core/utils/date.util';
import { daysOf } from '../../shared/planned-time/planned-time';

export interface ReportMetric {
  label: string;
  count: number;
}

export interface InstallationDay {
  date: string;
  count: number;
}

/** The dashboard already aggregates within the caller's company and selected stores.
 * Keep only counts here, not the underlying customer records.
 */
export function reportSnapshot(data: Dashboard) {
  const quoteMetrics: ReportMetric[] = [
    { label: 'dashboard.awaitingSurvey', count: data.quotes.awaitingSurvey },
    { label: 'dashboard.awaitingRecall', count: data.quotes.awaitingRecall },
    { label: 'dashboard.awaitingConfirmation', count: data.quotes.awaitingConfirmation },
  ];
  const openQuotes = quoteMetrics.reduce((sum, metric) => sum + metric.count, 0);
  const openRepairs = data.openRepairsByStatus.reduce((sum, status) => sum + status.count, 0);
  const start = fromLocalDateIso(data.weekStart.slice(0, 10))!;
  // What was not done is planned again as another installation.
  const installations = data.weekInstallations.filter((job) => job.status !== 'NotDone');
  const days: InstallationDay[] = Array.from({ length: 7 }, (_, index) => {
    const day = new Date(start);
    day.setDate(day.getDate() + index);
    const date = toLocalDateIso(day);
    return {
      date,
      // Work of several days is on each of them; the week's total has it once.
      count: installations.filter((job) => daysOf(job).some((d) => d.day === date)).length,
    };
  });

  return {
    openQuotes,
    confirmedLast30Days: data.quotes.confirmedLast30Days,
    openRepairs,
    urgentOpenRepairs: data.urgentOpenRepairs,
    quoteMetrics,
    repairMetrics: data.openRepairsByStatus.map((status) => ({
      label: 'repairs.statuses.' + status.status,
      count: status.count,
    })),
    days,
    installations: installations.length,
    maxDaily: Math.max(1, ...days.map((day) => day.count)),
  };
}

export type ReportSnapshot = ReturnType<typeof reportSnapshot>;

/** Export only aggregate counts, with the time basis of each metric explicit. */
export function reportRows(
  report: ReportSnapshot,
  translate: (key: string) => string,
): (string | number)[][] {
  const metric = (key: string, count: number, period: string) => [translate(key), period, count];
  const snapshot = translate('statistics.snapshot');
  const recent = translate('statistics.last30Days');
  const week = report.days.map((day) => day.date);
  return [
    ['statistics.metric', 'statistics.period', 'statistics.count'].map(translate),
    metric('statistics.openQuotes', report.openQuotes, snapshot),
    metric('statistics.confirmedQuotes', report.confirmedLast30Days, recent),
    metric('statistics.openRepairs', report.openRepairs, snapshot),
    metric('statistics.urgentRepairs', report.urgentOpenRepairs, snapshot),
    ...report.quoteMetrics.map((row) => metric(row.label, row.count, snapshot)),
    ...report.repairMetrics.map((row) => metric(row.label, row.count, snapshot)),
    metric('statistics.installations', report.installations, week[0] + ' – ' + week[6]),
    ...report.days.map((day) => metric('statistics.installations', day.count, day.date)),
  ];
}
