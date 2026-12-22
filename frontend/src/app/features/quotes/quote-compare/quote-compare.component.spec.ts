import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { QuoteDetail, QuoteListItem } from '../../../core/models/quote.model';
import { QuotesService } from '../../../core/services/quotes.service';
import { QuoteCompareComponent } from './quote-compare.component';

const base = {
  number: 12,
  version: 1,
  revision: 0,
  clientId: 9,
  clientName: 'Sample',
  department: 'Store',
  createdAt: '2026-01-01T00:00:00Z',
  currentStatus: 'Draft',
  predisposed: true,
  vat: 'Exempt',
  manualDiscount: 0,
  machinesPrice: 1000,
  installationPrice: 0,
  finalPrice: 1000,
  incentives: [],
  products: [],
  ductedUnits: [],
  serviceItems: [],
  extras: [],
  statusEvents: [],
  followUps: [],
  attachments: [],
};
const quotes = [
  { ...base, id: 1 },
  { ...base, id: 2, revision: 1, finalPrice: 1200 },
  { ...base, id: 3, version: 2 },
] as unknown as QuoteDetail[];

describe('QuoteCompareComponent', () => {
  async function open(url: string, getById = (id: number) => of(quotes.find((q) => q.id === id)!)) {
    TestBed.configureTestingModule({
      imports: [
        TranslocoTestingModule.forRoot({
          langs: { it: {} },
          translocoConfig: { availableLangs: ['it'], defaultLang: 'it' },
        }),
      ],
      providers: [
        provideRouter([{ path: 'quotes/:left/compare/:right', component: QuoteCompareComponent }]),
        {
          provide: QuotesService,
          useValue: {
            getById: vi.fn(getById),
            getSeries: () => of(quotes as unknown as QuoteListItem[]),
          },
        },
      ],
    });
    const harness = await RouterTestingHarness.create(url);
    harness.detectChanges();
    return harness;
  }
  const changedRows = (h: RouterTestingHarness) =>
    h.routeNativeElement!.querySelectorAll('.compare__row--changed');

  it('marks what changed, with the difference, and can show only that', async () => {
    const harness = await open('/quotes/1/compare/2');
    const page = harness.routeNativeElement!;

    expect(changedRows(harness)).toHaveLength(1);
    expect(changedRows(harness)[0].textContent).toContain('+200.00 €');
    expect(page.querySelectorAll('tbody tr').length).toBeGreaterThan(5);

    const component = harness.routeDebugElement!.componentInstance as QuoteCompareComponent;
    component['differencesOnly'].set(true);
    harness.detectChanges();
    expect(page.querySelectorAll('tbody tr')).toHaveLength(2); // the section and its one row
  });

  it('says so when the two are the same', async () => {
    const harness = await open('/quotes/1/compare/3');

    expect(harness.routeNativeElement!.querySelector('[role=status]')).not.toBeNull();
    expect(changedRows(harness)).toHaveLength(0);
  });

  it('puts another quote on a side, or swaps the two', async () => {
    const harness = await open('/quotes/1/compare/2');
    const component = harness.routeDebugElement!.componentInstance as QuoteCompareComponent;
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);

    component['pick']('right', 3);
    expect(navigate).toHaveBeenLastCalledWith(['/quotes', 1, 'compare', 3], { replaceUrl: true });
    component['pick']('left', 2);
    expect(navigate).toHaveBeenLastCalledWith(['/quotes', 2, 'compare', 1], { replaceUrl: true });
  });

  it('reads the new pair when only the address changes', async () => {
    const harness = await open('/quotes/1/compare/2');
    await harness.navigateByUrl('/quotes/1/compare/3');
    harness.detectChanges();

    expect(changedRows(harness)).toHaveLength(0);
  });

  it('reports quotes that cannot be loaded', async () => {
    const harness = await open('/quotes/1/compare/99', () => throwError(() => new Error('404')));

    expect(harness.routeNativeElement!.querySelector('[role=alert]')).not.toBeNull();
  });
});
