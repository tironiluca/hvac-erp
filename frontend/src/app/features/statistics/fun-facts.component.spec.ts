import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { Observable, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import type { FunFacts, StatisticsQuery } from '../../core/models/statistics.model';
import { StatisticsService } from '../../core/services/statistics.service';
import { FunFactsComponent } from './fun-facts.component';

const none: FunFacts = {
  from: '2026-12-01',
  to: '2026-12-31',
  installed: null,
  favouriteWeekday: null,
  recordDay: null,
  longestStreak: null,
  fastestYes: null,
  mostRemade: null,
  lowGwpShare: null,
};

describe('FunFactsComponent', () => {
  const funFacts = vi.fn<(query: StatisticsQuery) => Observable<FunFacts>>();
  const query = { from: '2026-12-01', to: '2026-12-31', storeId: 2, operatorId: 3 };

  async function show() {
    TestBed.configureTestingModule({
      imports: [FunFactsComponent, TranslocoTestingModule.forRoot({ langs: { en: {} } })],
      providers: [provideRouter([]), { provide: StatisticsService, useValue: { funFacts } }],
    });
    const fixture = TestBed.createComponent(FunFactsComponent);
    fixture.componentRef.setInput('query', query);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture.nativeElement as HTMLElement;
  }

  it('has a card for each record of the same filters, with a link to its quote', async () => {
    funFacts.mockReturnValue(
      of({
        ...none,
        installed: { btu: 1234000, units: 95 },
        favouriteWeekday: { day: 'Friday', count: 4, total: 9 },
        recordDay: { date: '2026-12-07', count: 3, value: 12345.6 },
        longestStreak: { from: '2026-12-03', to: '2026-12-08', days: 4 },
        fastestYes: { quoteId: 7, reference: '7/1', hours: 1.5 },
        mostRemade: { quoteId: 9, reference: '9/2.1', remakes: 3 },
        lowGwpShare: 0.75,
      }),
    );
    const el = await show();
    expect(funFacts).toHaveBeenCalledExactlyOnceWith(query);
    const values = [...el.querySelectorAll('strong')].map((s) =>
      s.textContent!.replace(/\s+/g, ' ').trim(),
    );
    expect(values).toEqual([
      '1.5 en.statistics.fun.units.hours',
      '€12,346',
      '4 en.statistics.fun.units.days',
      'Friday',
      '3 en.statistics.fun.units.remakes',
      '1,234,000 en.statistics.fun.units.btu',
      '75%',
    ]);
    expect([...el.querySelectorAll('a')].map((a) => a.getAttribute('href'))).toEqual([
      '/quotes/7',
      '/quotes/9',
    ]);
  });

  it('counts a slower yes in days, and leaves out what there is nothing to tell about', async () => {
    funFacts.mockReturnValue(
      of({ ...none, fastestYes: { quoteId: 7, reference: '7/1', hours: 60 } }),
    );
    const el = await show();
    expect(
      [...el.querySelectorAll('strong')].map((s) => s.textContent!.replace(/\s+/g, ' ').trim()),
    ).toEqual(['2.5 en.statistics.fun.units.days']);
  });

  it('shows nothing for a period without a record, and says when it cannot load', async () => {
    funFacts.mockReturnValue(of(none));
    expect((await show()).textContent!.trim()).toBe('');
    TestBed.resetTestingModule();
    funFacts.mockReturnValue(throwError(() => new Error('down')));
    expect((await show()).querySelector('[role=alert]')?.textContent).toContain(
      'statistics.fun.loadError',
    );
  });
});
