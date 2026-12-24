import type { OpenQuotesAge, Statistics, StatisticsWeek } from '../../core/models/statistics.model';

export function rate(numerator: number, denominator: number): number | null {
  return denominator > 0 ? numerator / denominator : null;
}

export function monthKey(year: number, month: number): string {
  return year + '-' + String(month).padStart(2, '0');
}

/** `8–30`, or `91+` for the oldest. */
export function ageRange(age: OpenQuotesAge): string {
  return age.toDays === null ? age.fromDays + '+' : age.fromDays + '–' + age.toDays;
}

/**
 * The weeks in rows of a month, five places each, null for a week that is not in the report. A week goes with the month
 * of its Thursday, where most of it falls.
 */
export function weeksByMonth(
  weeks: StatisticsWeek[],
): { year: number; month: number; weeks: (StatisticsWeek | null)[] }[] {
  const months: ReturnType<typeof weeksByMonth> = [];
  for (const week of weeks) {
    const thursday = new Date(Date.parse(week.monday) + 3 * 86_400_000);
    const [year, month] = [thursday.getUTCFullYear(), thursday.getUTCMonth() + 1];
    let row = months.at(-1);
    if (row?.year !== year || row.month !== month)
      months.push((row = { year, month, weeks: Array(5).fill(null) }));
    row.weeks[Math.floor((thursday.getUTCDate() - 1) / 7)] = week;
  }
  return months;
}

/** A date range of at most 366 inclusive UTC calendar dates. */
export function validSalesRange(from: string, to: string): boolean {
  const validDay = (day: string) => {
    const parsed = new Date(day + 'T00:00:00Z');
    return (
      /^\d{4}-\d{2}-\d{2}$/.test(day) &&
      !Number.isNaN(parsed.getTime()) &&
      parsed.toISOString().slice(0, 10) === day &&
      !day.startsWith('0000-') &&
      day !== '9999-12-31'
    );
  };
  return (
    validDay(from) &&
    validDay(to) &&
    from <= to &&
    (Date.parse(to) - Date.parse(from)) / 86_400_000 < 366
  );
}

export function salesRows(
  report: Statistics,
  translate: (key: string) => string,
): (string | number)[][] {
  const period = report.from + ' – ' + report.to;
  const percentage = (n: number, d: number) => {
    const result = rate(n, d);
    return result === null ? '' : Math.round(result * 10000) / 100;
  };
  const row = (key: string, value: string | number, when = period) => [translate(key), when, value];
  return [
    ['statistics.metric', 'statistics.period', 'statistics.value'].map(translate),
    row('statistics.issuedRecords', report.issuedCount),
    row('statistics.issuedValue', report.issuedValue),
    row('statistics.cohortConfirmed', report.cohortConfirmedCount),
    row('statistics.cohortConfirmedValue', report.cohortConfirmedValue),
    row(
      'statistics.countConversionPercent',
      percentage(report.cohortConfirmedCount, report.issuedCount),
    ),
    row(
      'statistics.valueConversionPercent',
      percentage(report.cohortConfirmedValue, report.issuedValue),
    ),
    row('statistics.purchases', report.purchaseCount),
    row('statistics.purchaseValue', report.purchaseValue),
    row(
      'statistics.averageOrder',
      report.purchaseCount
        ? Math.round((100 * report.purchaseValue) / report.purchaseCount) / 100
        : '',
    ),
    row('statistics.purchaseUnitsValue', report.purchaseUnitsValue),
    row('statistics.purchaseInstallationValue', report.purchaseInstallationValue),
    row('statistics.cycle.won', report.cycle.closedCount),
    row('statistics.cycle.medianDays', report.cycle.medianDays ?? ''),
    row('statistics.cycle.within7', report.cycle.closedWithin7Days),
    row('statistics.cycle.within30', report.cycle.closedWithin30Days),
    row('statistics.cycle.remakes', report.cycle.averageRemakes ?? ''),
    row('statistics.cycle.recalledCount', report.cycle.recalledCount),
    row('statistics.cycle.recalledConfirmed', report.cycle.recalledConfirmedCount),
    ...report.cycle.open.flatMap((age) => [
      row('statistics.cycle.openCount', age.count, ageRange(age)),
      row('statistics.cycle.openValue', age.value, ageRange(age)),
    ]),
    ...report.months.flatMap((m) => {
      const month = monthKey(m.year, m.month);
      return [
        row('statistics.issuedRecords', m.issuedCount, month),
        row('statistics.cohortConfirmed', m.confirmedCount, month),
        row('statistics.issuedValue', m.issuedValue, month),
        row('statistics.cohortConfirmedValue', m.confirmedValue, month),
      ];
    }),
    ...report.weeks.flatMap((w) => [
      row('statistics.weeks.issued', w.issuedCount, w.monday),
      row('statistics.weeks.purchases', w.purchaseCount, w.monday),
    ]),
  ];
}
