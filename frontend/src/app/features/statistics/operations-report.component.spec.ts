import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import type { Operations, OperationsQuery } from '../../core/models/statistics.model';
import { StatisticsService } from '../../core/services/statistics.service';
import { OperationsReportComponent } from './operations-report.component';

const report: Operations = {
  from: '2026-12-01',
  to: '2026-12-31',
  installations: { count: 4, medianDays: 12.5, within30Days: 3 },
  repairs: [
    { type: 'Repair', openedCount: 9, closedCount: 5, medianDays: 6, within7Days: 3 },
    { type: 'Revision', openedCount: 1, closedCount: 0, medianDays: null, within7Days: 0 },
  ],
  jobs: { done: 19, notDone: 1, open: 7 },
  crews: [
    {
      crew: 1,
      storeId: 2,
      storeName: 'Branch',
      installers: 2,
      availableHalfDays: 80,
      bookedHalfDays: 60,
      extraHalfDays: 4,
    },
    {
      crew: null,
      storeId: null,
      storeName: null,
      installers: 1,
      availableHalfDays: 0,
      bookedHalfDays: 0,
      extraHalfDays: 0,
    },
  ],
};

describe('OperationsReportComponent', () => {
  const operations = vi.fn<(query: OperationsQuery) => Observable<Operations>>();

  async function show() {
    TestBed.configureTestingModule({
      imports: [OperationsReportComponent, TranslocoTestingModule.forRoot({ langs: { en: {} } })],
      providers: [{ provide: StatisticsService, useValue: { operations } }],
    });
    const fixture = TestBed.createComponent(OperationsReportComponent);
    fixture.componentRef.setInput('query', {
      from: '2026-12-01',
      to: '2026-12-31',
      storeId: 2,
      operatorId: 3,
      department: 'Field',
    });
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return { component: fixture.componentInstance, el: fixture.nativeElement as HTMLElement };
  }

  it('asks for the period and store only, and shows a dash for what has no figure', async () => {
    operations.mockReturnValue(of(report));
    const { component, el } = await show();
    expect(operations).toHaveBeenCalledExactlyOnceWith({
      from: '2026-12-01',
      to: '2026-12-31',
      storeId: 2,
    });
    // 19 of the 20 with a result: the seven still open say nothing yet.
    expect([...el.querySelectorAll('strong')].map((s) => s.textContent)).toEqual([
      '12.5',
      '6',
      '—',
      '95%',
    ]);

    const rows = component.exportRows((key) => key);
    expect(rows).toHaveLength(20);
    expect(rows).toContainEqual([
      'statistics.work.crewBooked',
      'installations.crew 1 · Branch',
      60,
    ]);
    expect(
      [...el.querySelectorAll('li')].map((li) => li.textContent!.replace(/\s+/g, ' ').trim()),
    ).toEqual([
      'en.statistics.work.crew · Branch75% · 60 / 80 + 4',
      'en.statistics.work.noCrew— · 0 / 0',
    ]);
    expect(rows).toContainEqual(['statistics.work.closedDays', 'repairs.types.Revision', '']);
    expect(rows).toContainEqual(['statistics.work.jobsDone', '2026-12-01 – 2026-12-31', 19]);
  });

  it('says when it cannot load, and leaves the CSV without it', async () => {
    operations.mockReturnValue(throwError(() => new Error('down')));
    const { component, el } = await show();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('statistics.work.loadError');
    expect(component.exportRows((key) => key)).toEqual([]);
  });
});
