import { BreakpointObserver, BreakpointState, MediaMatcher } from '@angular/cdk/layout';
import { Component, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { BehaviorSubject } from 'rxjs';
import { vi } from 'vitest';
import { PagedResult } from '../../core/models/paging.model';
import { DataTableCellDirective, DataTableSummaryCellDirective } from './data-table-cell.directive';
import { DataTableComponent, SEARCH_DEBOUNCE_MS } from './data-table.component';
import { DataTableColumn, DataTableSummary } from './data-table.model';
import { ListState } from './list-query';
import { TableSelection } from './table-selection';

interface Row {
  id: number;
  name: string;
  city?: string;
  phone?: string;
}

const COLUMNS: DataTableColumn<Row>[] = [
  { key: 'name', header: 'test.name', sort: 'name', value: (r) => r.name },
  { key: 'city', header: 'test.city', value: (r) => r.city },
  { key: 'amount', header: 'test.amount', sort: 'amount', align: 'end', value: (r) => r.id * 10 },
  { key: 'phone', header: 'test.phone', layout: 'compact' },
];

const SUMMARY: DataTableSummary<Row> = {
  header: 'test.summary',
  sort: 'name',
  primary: (r) => r.name,
  secondary: (r) => r.city,
};

/** A list query whose sort round-trips the way the URL does; paging and search are only recorded. */
function makeQuery() {
  const state = signal<ListState>({
    page: 1,
    size: 25,
    sort: { field: 'name', direction: 'asc' },
    search: '',
    filters: {},
  });
  const columnKeys = signal<readonly string[] | null>(null);
  return {
    state,
    columnKeys,
    setColumnKeys: vi.fn((keys: readonly string[] | null) => columnKeys.set(keys)),
    narrowed: signal(false),
    pageSizes: [25, 50, 100],
    setPage: vi.fn(),
    setSort: vi.fn((sort: ListState['sort']) => state.update((s) => ({ ...s, sort, page: 1 }))),
    setSearch: vi.fn(),
  };
}

function makeList() {
  return {
    result: signal<PagedResult<Row> | undefined>(undefined),
    loading: signal(true),
    failed: signal(false),
    reload: vi.fn(),
  };
}

@Component({
  imports: [DataTableComponent, DataTableCellDirective, DataTableSummaryCellDirective],
  template: `
    <hvac-data-table
      label="test.label"
      searchLabel="test.search"
      emptyText="test.empty"
      [columns]="columns"
      [summary]="summary"
      [query]="query"
      [list]="list"
      [selection]="selection()"
      (rowClick)="opened.push($event)"
    >
      <span hvacTableFilters class="test-filter">filter</span>
      <button hvacBulkActions class="test-bulk" type="button">bulk</button>
      <ng-template hvacCell="phone" let-row>
        <a class="test-phone" [href]="'tel:' + row.phone">{{ row.phone }}</a>
      </ng-template>
      @if (customSummary()) {
        <ng-template hvacSummaryCell let-row>
          <span class="hvac-table__primary">{{ row.name }} <b class="test-flag">!</b></span>
        </ng-template>
      }
    </hvac-data-table>
  `,
})
class HostComponent {
  columns = COLUMNS;
  summary = SUMMARY;
  query = makeQuery();
  list = makeList();
  opened: Row[] = [];
  readonly customSummary = signal(false);
  readonly selection = signal<TableSelection<Row, number> | undefined>(undefined);
}

const rows = (count: number, from = 1): Row[] =>
  Array.from({ length: count }, (_, i) => ({
    id: from + i,
    name: `Client ${from + i}`,
    city: 'Milano',
    phone: '02 555',
  }));

describe('DataTableComponent', () => {
  let fixture: ComponentFixture<HostComponent>;
  let host: HostComponent;
  let breakpoint: BehaviorSubject<BreakpointState>;

  function setup() {
    breakpoint = new BehaviorSubject<BreakpointState>({ matches: false, breakpoints: {} });
    TestBed.configureTestingModule({
      imports: [
        HostComponent,
        TranslocoTestingModule.forRoot({
          langs: {
            en: {
              table: {
                range: '{{from}}–{{to}} of {{total}}',
                nextPage: 'Next page',
                moveEarlier: 'Move {{column}} earlier',
                moveLater: 'Move {{column}} later',
                resetColumns: 'Reset columns',
              },
            },
          },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
          preloadLangs: true,
        }),
      ],
      providers: [
        { provide: BreakpointObserver, useValue: { observe: () => breakpoint } },
        { provide: MediaMatcher, useValue: { matchMedia: () => ({ matches: false }) } },
      ],
    });
    fixture = TestBed.createComponent(HostComponent);
    host = fixture.componentInstance;
    fixture.detectChanges();
  }

  function show(items: Row[], total = items.length, page = 1, size = 25) {
    host.list.result.set({ items, total, page, size });
    host.list.loading.set(false);
    fixture.detectChanges();
  }

  const el = () => fixture.nativeElement as HTMLElement;
  const text = (selector: string) =>
    [...el().querySelectorAll(selector)].map((e) => e.textContent!.trim());
  const header = (label: string) =>
    [...el().querySelectorAll<HTMLElement>('th')].find((th) => th.textContent!.trim() === label)!;

  afterEach(() => vi.useRealTimers());

  it('shows a spinner until the first page arrives, with the search box and the filters above', () => {
    setup();

    expect(el().querySelector('.hvac-loading mat-spinner')).not.toBeNull();
    expect(el().querySelector('table')).toBeNull();
    expect(el().querySelector('mat-paginator')).toBeNull();
    expect(el().querySelector('.data-table__toolbar .test-filter')).not.toBeNull();
    expect(text('mat-label')).toEqual(['test.search']);
  });

  it('renders the wide columns: values, custom cells, alignment, and the table’s name', () => {
    setup();
    show(rows(2));

    expect(text('th')).toEqual(['test.name', 'test.city', 'test.amount']);
    expect(text('tr.mat-mdc-row td:first-child')).toEqual(['Client 1', 'Client 2']);
    expect(text('tr.mat-mdc-row:first-child td')).toEqual(['Client 1', 'Milano', '10']);
    expect(el().querySelector('td.data-table__end')?.textContent?.trim()).toBe('10');
    expect(el().querySelector('table')?.getAttribute('aria-label')).toBe('test.label');
  });

  it('treats the URL’s visible column keys as an ordered whitelist, falling back when none remain', () => {
    setup();
    show(rows(1));
    host.query.columnKeys.set(['amount', 'missing', 'phone', 'amount', 'name']);
    fixture.detectChanges();

    expect(text('th')).toEqual(['test.amount', 'test.name']);
    expect(text('tr.mat-mdc-row td')).toEqual(['10', 'Client 1']);

    host.query.columnKeys.set(['unknown', 'phone']);
    fixture.detectChanges();
    expect(text('th')).toEqual(['test.name', 'test.city', 'test.amount']);
  });

  it('lets the user hide, show, reorder and reset wide columns without changing the list query', () => {
    setup();
    show(rows(1));
    const toggle = el().querySelector<HTMLButtonElement>('button[aria-expanded]')!;
    toggle.click();
    fixture.detectChanges();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');

    const check = (index: number) => {
      el()
        .querySelectorAll<HTMLInputElement>('.data-table__columns input[type="checkbox"]')
        [index].click();
      fixture.detectChanges();
    };
    check(1); // hide the city
    expect(text('th')).toEqual(['test.name', 'test.amount']);
    expect(host.query.setColumnKeys).toHaveBeenLastCalledWith(['name', 'amount']);

    el().querySelector<HTMLButtonElement>('button[aria-label="Move test.amount earlier"]')!.click();
    fixture.detectChanges();
    expect(text('th')).toEqual(['test.amount', 'test.name']);

    check(2); // show the hidden city again, at the end
    expect(text('th')).toEqual(['test.amount', 'test.name', 'test.city']);
    [...el().querySelectorAll<HTMLButtonElement>('.data-table__columns button')]
      .find((button) => button.textContent?.trim() === 'Reset columns')!
      .click();
    fixture.detectChanges();
    expect(host.query.setColumnKeys).toHaveBeenLastCalledWith(null);
    expect(text('th')).toEqual(['test.name', 'test.city', 'test.amount']);
    expect(host.query.setPage).not.toHaveBeenCalled();
    expect(host.query.setSort).not.toHaveBeenCalled();
    expect(host.query.setSearch).not.toHaveBeenCalled();
  });

  it('cannot hide the last column and leaves the compact summary and trailing column alone', () => {
    setup();
    show(rows(1));
    host.query.columnKeys.set(['amount']);
    fixture.detectChanges();
    el().querySelector<HTMLButtonElement>('button[aria-expanded]')!.click();
    fixture.detectChanges();

    const checked = el().querySelector<HTMLInputElement>('.data-table__columns input:checked')!;
    expect(checked.disabled).toBe(true);
    checked.click();
    expect(host.query.setColumnKeys).not.toHaveBeenCalled();

    breakpoint.next({ matches: true, breakpoints: {} });
    fixture.detectChanges();
    expect(text('th')).toEqual(['test.summary', 'test.phone']);
    expect(el().querySelector('.data-table__columns')).toBeNull();
    expect(el().querySelector('button[aria-expanded]')).toBeNull();

    breakpoint.next({ matches: false, breakpoints: {} });
    fixture.detectChanges();
    expect(text('th')).toEqual(['test.amount']);
  });

  it('swaps to the summary cell and the compact columns on narrow screens', () => {
    setup();
    show(rows(1));

    breakpoint.next({ matches: true, breakpoints: {} });
    fixture.detectChanges();

    expect(text('th')).toEqual(['test.summary', 'test.phone']);
    expect(text('.hvac-table__primary')).toEqual(['Client 1']);
    expect(text('.hvac-table__secondary')).toEqual(['Milano']);
    expect(
      el()
        .querySelector<HTMLAnchorElement>('td.hvac-table__trailing a.test-phone')
        ?.getAttribute('href'),
    ).toBe('tel:02 555');
  });

  it('renders a summary template in place of the two lines when one is given', () => {
    setup();
    host.customSummary.set(true);
    show(rows(1));
    breakpoint.next({ matches: true, breakpoints: {} });
    fixture.detectChanges();

    expect(text('.hvac-table__primary')).toEqual(['Client 1 !']);
    expect(el().querySelector('.hvac-table__summary .test-flag')).not.toBeNull();
    expect(el().querySelector('.hvac-table__secondary')).toBeNull();
  });

  it('opens a row on click and on Enter', () => {
    setup();
    const [first, second] = rows(2);
    show([first, second]);
    const [rowOne, rowTwo] = el().querySelectorAll<HTMLElement>('tr.mat-mdc-row');

    rowOne.click();
    rowTwo.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));

    expect(host.opened).toEqual([first, second]);
    expect(rowTwo.getAttribute('tabindex')).toBe('0');
  });

  it('sorts by a sortable header, toggling the direction of the active one', () => {
    setup();
    show(rows(1));

    header('test.name').click();
    fixture.detectChanges();
    expect(host.query.setSort).toHaveBeenLastCalledWith({ field: 'name', direction: 'desc' });

    header('test.amount').click();
    fixture.detectChanges();
    expect(host.query.setSort).toHaveBeenLastCalledWith({ field: 'amount', direction: 'asc' });
    expect(header('test.amount').getAttribute('aria-sort')).toBe('ascending');

    header('test.amount').click();
    expect(host.query.setSort).toHaveBeenLastCalledWith({ field: 'amount', direction: 'desc' });

    header('test.city').click();
    expect(host.query.setSort).toHaveBeenCalledTimes(3);
  });

  it('sorts by the summary’s field from the compact header', () => {
    setup();
    show(rows(1));
    breakpoint.next({ matches: true, breakpoints: {} });
    fixture.detectChanges();

    header('test.summary').click();

    expect(host.query.setSort).toHaveBeenLastCalledWith({ field: 'name', direction: 'desc' });
  });

  it('pages with the paginator, which shows the range of the total', () => {
    setup();
    show(rows(25), 60);

    expect(el().querySelector('.mat-mdc-paginator-range-label')?.textContent?.trim()).toBe(
      '1–25 of 60',
    );

    el().querySelector<HTMLButtonElement>('button[aria-label="Next page"]')!.click();

    expect(host.query.setPage).toHaveBeenLastCalledWith(2, 25);
  });

  it('says the list is empty, or that nothing matches when a search or filter narrows it', () => {
    setup();
    show([]);
    expect(text('.hvac-empty')).toEqual(['test.empty']);
    expect(el().querySelector('mat-paginator')).toBeNull();

    host.query.narrowed.set(true);
    fixture.detectChanges();
    expect(text('.hvac-empty')).toEqual(['table.noMatch']);
  });

  it('offers to retry a failed load', () => {
    setup();
    host.list.failed.set(true);
    host.list.loading.set(false);
    fixture.detectChanges();

    expect(el().querySelector('[role="alert"]')?.textContent).toContain('table.error');
    el().querySelector<HTMLButtonElement>('[role="alert"] button')!.click();

    expect(host.list.reload).toHaveBeenCalled();
  });

  it('keeps the previous page, dimmed, under a progress bar while the next one loads', () => {
    setup();
    show(rows(1));

    host.list.loading.set(true);
    fixture.detectChanges();

    expect(el().querySelector('mat-progress-bar')).not.toBeNull();
    expect(el().querySelector('table.data-table__table--stale')).not.toBeNull();
    expect(text('tr.mat-mdc-row td:first-child')).toEqual(['Client 1']);
  });

  it('goes to the last page when the page asked for is past the end', () => {
    setup();
    show([], 60, 5, 25);

    expect(host.query.setPage).toHaveBeenCalledWith(3, 25, { replaceUrl: true });
  });

  it('searches once typing pauses, and follows a search changed from the URL', () => {
    vi.useFakeTimers();
    setup();
    const input = el().querySelector<HTMLInputElement>('input[type="search"]')!;

    input.value = 'ro';
    input.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(100);
    input.value = ' rossi ';
    input.dispatchEvent(new Event('input'));
    vi.advanceTimersByTime(SEARCH_DEBOUNCE_MS);
    expect(host.query.setSearch.mock.calls).toEqual([['rossi']]);

    host.query.state.update((s) => ({ ...s, search: 'bianchi' }));
    fixture.detectChanges();
    expect(input.value).toBe('bianchi');
    expect(host.query.setSearch).toHaveBeenCalledTimes(1);
  });

  it('clears the search at once', () => {
    setup();
    host.query.state.update((s) => ({ ...s, search: 'rossi' }));
    fixture.detectChanges();

    el().querySelector<HTMLButtonElement>('button[aria-label="table.clearSearch"]')!.click();

    expect(host.query.setSearch).toHaveBeenCalledWith('');
  });

  describe('with a selection', () => {
    function setupSelectable() {
      setup();
      host.selection.set(
        new TableSelection<Row, number>(
          (r) => r.id,
          (r) => r.name,
        ),
      );
      fixture.detectChanges();
      show(rows(3));
    }
    const boxes = () => [...el().querySelectorAll<HTMLInputElement>('td mat-checkbox input')];
    const pageBox = () => el().querySelector<HTMLInputElement>('th mat-checkbox input')!;

    it('puts a checkbox before each row; ticking one does not open it and shows the bar', () => {
      setupSelectable();

      expect(el().querySelector('.data-table__bulk')).toBeNull();
      expect(boxes().map((b) => b.getAttribute('aria-label'))).toEqual([
        'table.selectRow',
        'table.selectRow',
        'table.selectRow',
      ]);
      boxes()[1].click();
      fixture.detectChanges();

      expect(host.opened).toEqual([]);
      expect(host.selection()!.ids()).toEqual([2]);
      expect(el().querySelector('.data-table__bulk .test-bulk')).not.toBeNull();
      expect(el().querySelector('.data-table__toolbar .test-bulk')).toBeNull();
      expect(el().querySelectorAll('tr.data-table__row--selected')).toHaveLength(1);
      expect(pageBox().indeterminate).toBe(true);
    });

    it('ticks the whole page from the header and clears from the bar', () => {
      setupSelectable();

      pageBox().click();
      fixture.detectChanges();
      expect(host.selection()!.count()).toBe(3);
      expect(pageBox().checked).toBe(true);

      const clear = [...el().querySelectorAll<HTMLButtonElement>('.data-table__bulk button')].find(
        (b) => b.textContent!.includes('table.clearSelection'),
      )!;
      clear.click();
      fixture.detectChanges();
      expect(host.selection()!.count()).toBe(0);
      expect(el().querySelector('.data-table__bulk')).toBeNull();
    });

    it('keeps the ticks across pages and sorts, and drops them when the search or a filter changes', () => {
      setupSelectable();
      boxes()[0].click();
      fixture.detectChanges();

      host.query.state.update((q) => ({
        ...q,
        page: 2,
        sort: { field: 'amount', direction: 'desc' },
      }));
      fixture.detectChanges();
      expect(host.selection()!.ids()).toEqual([1]);

      host.query.state.update((q) => ({ ...q, filters: { city: 'Roma' } }));
      fixture.detectChanges();
      expect(host.selection()!.count()).toBe(0);

      host.selection()!.toggle(rows(1)[0]);
      host.query.state.update((q) => ({ ...q, search: 'client' }));
      fixture.detectChanges();
      expect(host.selection()!.count()).toBe(0);
    });
  });
});
