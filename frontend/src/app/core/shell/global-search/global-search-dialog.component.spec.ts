import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { MatDialogRef } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { GlobalSearchResult } from '../../models/search.model';
import { SearchService } from '../../services/search.service';
import {
  GlobalSearchDialogComponent,
  isSearchable,
  searchEntries,
} from './global-search-dialog.component';

const RESULT: GlobalSearchResult = {
  clients: {
    items: [{ id: 1, fullName: 'Mario Rossi', code: 'CP1', city: 'Milano', phone: '333 1' }],
    hasMore: true,
  },
  quotes: {
    items: [
      {
        id: 7,
        number: 12,
        version: 1,
        revision: 2,
        clientName: 'Mario Rossi',
        status: 'Confirmed',
        createdAt: '2026-01-01T00:00:00Z',
      },
    ],
    hasMore: false,
  },
  repairs: {
    items: [
      {
        id: 9,
        type: 'Revision',
        status: 'New',
        clientName: 'Mario Rossi',
        description: 'Yearly check',
        insertedAt: '2026-01-01T00:00:00Z',
      },
    ],
    hasMore: false,
  },
};

describe('global search entries', () => {
  it('needs two characters of text, or a number', () => {
    expect(isSearchable('')).toBe(false);
    expect(isSearchable('r')).toBe(false);
    expect(isSearchable('ro')).toBe(true);
    expect(isSearchable('7')).toBe(true);
    expect(isSearchable('#7')).toBe(true);
  });

  it('lists each kind in order, with a row for the rest of a kind that has more', () => {
    const entries = searchEntries(RESULT, 'ross');

    expect(entries.map((e) => e.kind)).toEqual(['clients', 'clients', 'quotes', 'repairs']);
    expect(entries[0]).toMatchObject({
      title: 'Mario Rossi',
      commands: ['/clients', 1],
    });
    expect(entries[0].details.map((d) => d.text)).toEqual(['CP1', 'Milano', '333 1']);
    expect(entries[1]).toMatchObject({
      title: 'search.showAll',
      translate: true,
      commands: ['/clients'],
      queryParams: { search: 'ross' },
    });
    expect(entries[2]).toMatchObject({ title: '#12/1.2 · Mario Rossi', commands: ['/quotes', 7] });
    expect(entries[2].details[0].key).toBe('quotes.statuses.confirmed');
    expect(entries[3]).toMatchObject({ icon: 'event_repeat', commands: ['/repairs', 9] });
  });
});

describe('GlobalSearchDialogComponent', () => {
  let fixture: ComponentFixture<GlobalSearchDialogComponent>;
  let search: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;
  let close: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    vi.useFakeTimers();
    search = vi.fn(() => of(RESULT));
    navigate = vi.fn(() => Promise.resolve(true));
    close = vi.fn();
    TestBed.configureTestingModule({
      imports: [
        GlobalSearchDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: {
            en: { search: { none: 'Nothing for {{term}}', hint: 'Type', failed: 'Failed' } },
          },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
          preloadLangs: true,
        }),
      ],
      providers: [
        { provide: SearchService, useValue: { search } },
        { provide: Router, useValue: { navigate } },
        { provide: MatDialogRef, useValue: { close } },
      ],
    });
    fixture = TestBed.createComponent(GlobalSearchDialogComponent);
    fixture.detectChanges();
  });

  afterEach(() => vi.useRealTimers());

  const input = () => fixture.nativeElement.querySelector('input') as HTMLInputElement;
  const options = () =>
    [...fixture.nativeElement.querySelectorAll('[role="option"]')] as HTMLElement[];
  const message = () =>
    (
      fixture.nativeElement.querySelector('.global-search__message') as HTMLElement | null
    )?.textContent?.trim();

  function type(term: string) {
    input().value = term;
    input().dispatchEvent(new Event('input'));
    fixture.detectChanges();
    vi.advanceTimersByTime(200);
    fixture.detectChanges();
  }

  function press(key: string) {
    input().dispatchEvent(new KeyboardEvent('keydown', { key }));
    fixture.detectChanges();
  }

  it('asks once the typing pauses and shows the matches', () => {
    type('r');
    expect(search).not.toHaveBeenCalled();
    expect(message()).toBe('Type');

    type('ross');
    expect(search).toHaveBeenCalledExactlyOnceWith('ross');
    expect(options().length).toBe(4);
    expect(options()[0].getAttribute('aria-selected')).toBe('true');
  });

  it('moves with the arrow keys, wrapping, and opens the row on Enter', () => {
    type('ross');
    press('ArrowUp');
    expect(options()[3].getAttribute('aria-selected')).toBe('true');
    press('ArrowDown');
    press('ArrowDown');
    press('ArrowDown');
    press('Enter');

    expect(close).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/quotes', 7], { queryParams: undefined });
  });

  it('says when nothing matched, and when the search failed', () => {
    search.mockReturnValueOnce(
      of({
        clients: { items: [], hasMore: false },
        quotes: { items: [], hasMore: false },
        repairs: { items: [], hasMore: false },
      }),
    );
    type('zzz');
    expect(message()).toBe('Nothing for zzz');

    search.mockReturnValueOnce(throwError(() => new Error('offline')));
    type('zzzz');
    expect(message()).toBe('Failed');
  });
});
