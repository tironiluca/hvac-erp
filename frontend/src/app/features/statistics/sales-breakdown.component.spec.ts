import { ComponentRef } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, Subject, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import type { SalesBreakdown, SalesBreakdownQuery } from '../../core/models/statistics.model';
import { StatisticsService } from '../../core/services/statistics.service';
import { SalesBreakdownComponent } from './sales-breakdown.component';

const query = { from: '2026-12-01', to: '2026-12-31', operatorId: 3 };
const byDepartment: SalesBreakdown = {
  by: 'Department',
  countsUnits: false,
  hasMore: false,
  rows: [
    { name: 'Field', issuedCount: 4, issuedValue: 900, confirmedCount: 1, confirmedValue: 200 },
    { name: null, issuedCount: 1, issuedValue: 50, confirmedCount: 0, confirmedValue: 0 },
  ],
};

describe('SalesBreakdownComponent', () => {
  const breakdown = vi.fn<(query: SalesBreakdownQuery) => Observable<SalesBreakdown>>();

  async function show(inputs: Partial<{ by: string; stores: boolean }> = {}) {
    TestBed.configureTestingModule({
      imports: [SalesBreakdownComponent, TranslocoTestingModule.forRoot({ langs: { en: {} } })],
      providers: [{ provide: StatisticsService, useValue: { breakdown } }],
    });
    const fixture = TestBed.createComponent(SalesBreakdownComponent);
    const ref: ComponentRef<SalesBreakdownComponent> = fixture.componentRef;
    ref.setInput('query', query);
    ref.setInput('departments', [{ code: 'Field', label: 'In the field' }]);
    for (const [key, value] of Object.entries(inputs)) ref.setInput(key, value);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return { fixture, ref, el: fixture.nativeElement as HTMLElement };
  }

  beforeEach(() => breakdown.mockReset());

  it("asks for the report's period and filters, and names departments and what is not set", async () => {
    breakdown.mockReturnValue(of(byDepartment));
    const { el, ref } = await show({ by: 'Department' });

    expect(breakdown).toHaveBeenCalledExactlyOnceWith({ ...query, by: 'Department' });
    const cells = [...el.querySelectorAll('tbody tr')].map((tr) =>
      [...tr.children].map((c) => c.textContent!.trim()),
    );
    expect(cells).toEqual([
      ['In the field', '1 / 4', '25%', '€200'],
      ['en.statistics.by.none', '0 / 1', '0%', '€0'],
    ]);
    const rows = ref.instance.exportRows((key) => key);
    expect(rows).toHaveLength(8);
    expect(rows[3]).toEqual([
      'statistics.by.quotes.confirmedValue',
      'statistics.by.Department: In the field',
      200,
    ]);
  });

  it('writes price ranges as amounts', async () => {
    const row = { issuedCount: 1, issuedValue: 1, confirmedCount: 0, confirmedValue: 0 };
    breakdown.mockReturnValue(
      of({
        ...byDepartment,
        by: 'PriceRange',
        rows: [
          { ...row, name: '1000-2000' },
          { ...row, name: '10000-' },
        ],
      }),
    );
    const { el } = await show({ by: 'PriceRange' });
    expect([...el.querySelectorAll('tbody th')].map((th) => th.textContent)).toEqual([
      '€1,000 – €2,000',
      '€10,000 +',
    ]);
  });

  it('keeps the table while the next one loads, and says when it cannot', async () => {
    breakdown.mockReturnValue(of(byDepartment));
    const { el, ref, fixture } = await show();
    const next = new Subject<SalesBreakdown>();
    breakdown.mockReturnValue(next);
    ref.setInput('by', 'Brand');
    fixture.detectChanges();
    expect(el.querySelector('table')!.getAttribute('aria-busy')).toBe('true');
    expect(el.querySelectorAll('tbody tr')).toHaveLength(2);

    next.error(new Error('down'));
    await fixture.whenStable();
    fixture.detectChanges();
    expect(el.querySelector('table')).toBeNull();
    expect(el.querySelector('[role=alert]')?.textContent).toContain('statistics.by.loadError');
    expect(ref.instance.exportRows((key) => key)).toEqual([]);
  });

  it('offers stores only where there are several, and starts with the error of a first failure', async () => {
    breakdown.mockReturnValue(throwError(() => new Error('down')));
    const options = (el: HTMLElement) => [...el.querySelectorAll('option')].map((o) => o.value);
    const { el } = await show();
    expect(options(el)).not.toContain('Store');
    expect(el.querySelector('[role=alert]')).not.toBeNull();
    TestBed.resetTestingModule();
    expect(options((await show({ stores: true })).el)).toContain('Store');
  });
});
