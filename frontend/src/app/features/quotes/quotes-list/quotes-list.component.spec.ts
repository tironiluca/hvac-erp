import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Params, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { BehaviorSubject, of } from 'rxjs';
import { vi } from 'vitest';
import { StoreSummary } from '../../../core/models/branding.model';
import { QuoteListItem } from '../../../core/models/quote.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { quoteLabel } from '../quote-display';
import { QuotesListComponent } from './quotes-list.component';

const quote = (id: number, extra: Partial<QuoteListItem> = {}): QuoteListItem => ({
  id,
  number: id,
  version: 1,
  revision: 0,
  clientId: 1,
  clientName: 'Rossi',
  clientCode: 'C1',
  department: 'Store',
  createdAt: '2026-12-0' + id + 'T10:00:00Z',
  currentStatus: 'Draft',
  finalPrice: 1234.5,
  storeId: 1,
  storeName: 'Main',
  ...extra,
});

describe('QuotesListComponent', () => {
  let list: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;

  /** `stores`: those the list mixes (`CurrentUserService.listStores`); none for one store in view. */
  function setup(params: Params = {}, stores: StoreSummary[] = []) {
    list = vi.fn(() =>
      of({
        items: [quote(2, { revision: 1, currentStatus: 'Confirmed' }), quote(1)],
        total: 2,
        page: 1,
        size: 25,
      }),
    );
    navigate = vi.fn(() => Promise.resolve(true));
    const queryParamMap = new BehaviorSubject(convertToParamMap(params));
    TestBed.configureTestingModule({
      imports: [
        QuotesListComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: QuotesService, useValue: { list } },
        {
          provide: ActivatedRoute,
          useValue: { queryParamMap, snapshot: { queryParamMap: queryParamMap.value } },
        },
        { provide: Router, useValue: { navigate } },
        { provide: CurrentUserService, useValue: { listStores: signal(stores) } },
      ],
    });
    const fixture = TestBed.createComponent(QuotesListComponent);
    fixture.detectChanges();
    TestBed.tick();
    fixture.detectChanges();
    const component = fixture.componentInstance as unknown as {
      query: { setFilter(key: string, value: unknown): void };
    };
    return { el: fixture.nativeElement as HTMLElement, component };
  }

  const navigatedTo = () =>
    (navigate.mock.calls.at(-1) as [unknown[], { queryParams: Params }])[1].queryParams;

  it('opens newest first and shows number, client, status and price', () => {
    const { el } = setup();

    expect(list).toHaveBeenCalledWith({ page: 1, size: 25, sort: 'createdAt:desc' });
    const first = [
      ...el.querySelectorAll('tr.mat-mdc-row')[0].querySelectorAll('td:not(.data-table__select)'),
    ].map((td) => td.textContent!.trim());
    expect(first.slice(0, 4)).toEqual([
      '2/1.1',
      'Rossi (C1)',
      'quotes.departments.Store',
      'quotes.statuses.confirmed',
    ]);
    expect(el.querySelector('td.data-table__end')!.textContent).toContain('€');
  });

  it('asks for the status, department, sort and search the URL describes, ignoring unknown values', () => {
    setup({ status: 'SurveyDone', department: 'Moon', sort: 'finalPrice:desc', search: '12' });

    expect(list).toHaveBeenCalledWith({
      status: 'SurveyDone',
      page: 1,
      size: 25,
      sort: 'finalPrice:desc',
      search: '12',
    });
  });

  it("asks for the quotes with a follow-up due by today, the user's own or anyone's", () => {
    vi.useFakeTimers({ toFake: ['Date'], now: new Date(2026, 11, 22, 0, 30) });
    try {
      setup({ followUp: 'mine' });
      const shared = { page: 1, size: 25, sort: 'createdAt:desc', followUpBy: '2026-12-22' };
      expect(list).toHaveBeenCalledWith({ ...shared, followUpMine: true });

      TestBed.resetTestingModule();
      setup({ followUp: 'all' });
      expect(list).toHaveBeenCalledWith({ ...shared, followUpMine: false });

      // What the dashboard says needs attention counts from today too, and can be left.
      TestBed.resetTestingModule();
      const { el } = setup({ attention: 'IdleQuotes' });
      expect(list).toHaveBeenCalledWith({
        page: 1,
        size: 25,
        sort: 'createdAt:desc',
        attention: 'IdleQuotes',
        today: '2026-12-22',
      });
      const chip = el.querySelector('hvac-attention-filter mat-chip')!;
      expect(chip.textContent).toContain('attention.kinds.IdleQuotes');
      chip.querySelector('button')!.click();
      expect(navigatedTo()).toMatchObject({ attention: null });
    } finally {
      vi.useRealTimers();
    }
  });

  it('filters through the URL from the first page, and opens a quote', () => {
    const { el, component } = setup({ page: '2' });

    component.query.setFilter('status', 'Confirmed');
    expect(navigatedTo()).toMatchObject({ page: null, status: 'Confirmed', department: null });

    (el.querySelector('tr.mat-mdc-row') as HTMLElement).click();
    expect(navigate).toHaveBeenLastCalledWith(['/quotes', 2]);
  });

  it('has no store column or filter while every row is of the one store in view', () => {
    const { el } = setup({ storeId: '2' });

    expect(el.querySelector('hvac-store-filter')).toBeNull();
    const headers = [...el.querySelectorAll('th')].map((th) => th.textContent!.trim());
    expect(headers).not.toContain('workspace.store');
    // The filter is still read from a link, and the API keeps it within the caller's stores.
    expect(list).toHaveBeenCalledWith({ page: 1, size: 25, sort: 'createdAt:desc', storeId: 2 });
  });

  it('shows the store of each row after the client and filters by store while several are mixed', () => {
    const stores = [
      { id: 1, name: 'Main', city: null },
      { id: 2, name: 'Branch', city: null },
    ];
    const { el, component } = setup({ sort: 'store' }, stores);

    expect(list).toHaveBeenCalledWith({ page: 1, size: 25, sort: 'store:asc' });
    expect(el.querySelector('hvac-store-filter')).not.toBeNull();
    const first = [
      ...el.querySelectorAll('tr.mat-mdc-row')[0].querySelectorAll('td:not(.data-table__select)'),
    ].map((td) => td.textContent!.trim());
    expect(first.slice(0, 3)).toEqual(['2/1.1', 'Rossi (C1)', 'Main']);

    component.query.setFilter('storeId', 2);
    expect(navigatedTo()).toMatchObject({ page: null, storeId: 2 });
  });

  it('writes numbers the way the office does', () => {
    expect(quoteLabel({ number: 12, version: 2, revision: 0 })).toBe('12/2');
    expect(quoteLabel({ number: 12, version: 2, revision: 3 })).toBe('12/2.3');
  });
});
