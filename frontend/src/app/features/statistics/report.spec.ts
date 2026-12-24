import type { Dashboard } from '../../core/models/dashboard.model';
import { reportRows, reportSnapshot } from './report';

const data: Dashboard = {
  weekStart: '2026-12-28T00:00:00Z',
  quotes: {
    awaitingSurvey: 2,
    awaitingRecall: 3,
    awaitingConfirmation: 4,
    confirmedLast30Days: 5,
    oldestOpen: [],
  },
  openRepairsByStatus: [
    { status: 'New', count: 6 },
    { status: 'Waiting', count: 2 },
  ],
  urgentOpenRepairs: 1,
  weekInstallations: [
    {
      id: 1,
      quoteId: 1,
      quoteNumber: '1/1',
      clientName: 'Sample client',
      city: null,
      date: '2026-12-28T00:00:00Z',
      slot: 'Morning',
      halfDays: null,
      installers: [],
      status: 'Planned',
    },
    {
      id: 2,
      quoteId: 2,
      quoteNumber: '2/1',
      clientName: 'Another client',
      city: null,
      date: '2027-01-03T00:00:00Z',
      slot: 'Afternoon',
      halfDays: null,
      installers: [],
      status: 'Planned',
    },
  ],
  recentActivity: [],
  erpExportsFailed: 0,
  followUps: { overdue: 0, today: 0, items: [] },
  today: { total: 0, done: 0, notDone: 0, items: [] },
};

describe('statistics report', () => {
  it('keeps the snapshot, rolling confirmations and selected week distinct across the year boundary', () => {
    const report = reportSnapshot(data);
    expect(report.openQuotes).toBe(9);
    expect(report.confirmedLast30Days).toBe(5);
    expect(report.openRepairs).toBe(8);
    expect(report.installations).toBe(2);
    expect(report.days.map((day) => day.count)).toEqual([1, 0, 0, 0, 0, 0, 1]);
    expect(report.days[6].date).toBe('2027-01-03');
  });

  it('counts work of several days on each of them, once in the week', () => {
    const [first] = data.weekInstallations;
    const long = { ...first, date: '2026-12-26T00:00:00Z', slot: 'FullDay', halfDays: 7 };
    const report = reportSnapshot({ ...data, weekInstallations: [long, first] });
    expect(report.days.map((day) => day.count)).toEqual([2, 1, 0, 0, 0, 0, 0]);
    expect(report.installations).toBe(2);
  });

  it('leaves out what was not done: it is planned again', () => {
    const [first, second] = data.weekInstallations;
    const report = reportSnapshot({
      ...data,
      weekInstallations: [
        { ...first, status: 'NotDone' },
        { ...second, status: 'Done' },
      ],
    });
    expect([report.installations, report.days[0].count, report.days[6].count]).toEqual([1, 0, 1]);
  });

  it('handles an empty week and never exports customer data', () => {
    const empty = reportSnapshot({ ...data, weekInstallations: [] });
    expect(empty.maxDaily).toBe(1);
    expect(empty.installations).toBe(0);
    const rows = reportRows(reportSnapshot(data), (key) => key);
    expect(rows).toContainEqual(['statistics.confirmedQuotes', 'statistics.last30Days', 5]);
    expect(rows).toContainEqual(['statistics.installations', '2026-12-28 – 2027-01-03', 2]);
    expect(JSON.stringify(rows)).not.toContain('Sample client');
  });
});
