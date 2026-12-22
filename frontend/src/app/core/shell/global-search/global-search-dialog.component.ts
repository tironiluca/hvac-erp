import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { Router } from '@angular/router';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatProgressBarModule } from '@angular/material/progress-bar';
import { TranslocoModule } from '@jsverse/transloco';
import { catchError, debounceTime, distinctUntilChanged, map, of, switchMap, tap } from 'rxjs';
import { GlobalSearchResult } from '../../models/search.model';
import { SearchService } from '../../services/search.service';
import { quoteLabel, quoteStatusKey } from '../../../features/quotes/quote-display';

/** Text shorter than this finds only numbers, as on the server (`SearchService.MinimumLength`). */
export const MIN_TEXT_LENGTH = 2;

/** A whole number, or a quote number such as `12/1` or `12/1.2`, optionally after `#`. */
const NUMBER_PATTERN = /^#?\d+(\/\d+(\.\d+)?)?$/;

type SearchKind = 'clients' | 'quotes' | 'repairs';

/** One row of the result list: a record, or the link to the rest of a kind in its list. */
export interface SearchEntry {
  kind: SearchKind;
  icon: string;
  /** Text shown as is, or a translation key when {@link translate} is set. */
  title: string;
  /** Translation keys and values joined with ` · ` under the title. */
  details: { key?: string; text?: string }[];
  translate?: boolean;
  commands: (string | number)[];
  queryParams?: Record<string, string>;
}

/** Whether `term` is worth asking the server about: two characters of text, or a number. */
export function isSearchable(term: string): boolean {
  return term.length >= MIN_TEXT_LENGTH || NUMBER_PATTERN.test(term);
}

/** The rows for a result, grouped by kind, each group followed by a "show all" row when it has more. */
export function searchEntries(result: GlobalSearchResult, term: string): SearchEntry[] {
  const more = (kind: SearchKind, hasMore: boolean): SearchEntry[] =>
    hasMore
      ? [
          {
            kind,
            icon: 'more_horiz',
            title: 'search.showAll',
            translate: true,
            details: [],
            commands: ['/' + kind],
            queryParams: { search: term },
          },
        ]
      : [];
  return [
    ...result.clients.items.map<SearchEntry>((c) => ({
      kind: 'clients',
      icon: 'person',
      title: c.fullName,
      details: [
        { text: c.code },
        ...(c.city ? [{ text: c.city }] : []),
        ...(c.phone ? [{ text: c.phone }] : []),
      ],
      // There is no client page: the list opened on the client's code shows its row.
      commands: ['/clients'],
      queryParams: { search: c.code },
    })),
    ...more('clients', result.clients.hasMore),
    ...result.quotes.items.map<SearchEntry>((q) => ({
      kind: 'quotes',
      icon: 'request_quote',
      title: `#${quoteLabel(q)} · ${q.clientName}`,
      details: [{ key: 'quotes.statuses.' + quoteStatusKey(q.status) }],
      commands: ['/quotes', q.id],
    })),
    ...more('quotes', result.quotes.hasMore),
    ...result.repairs.items.map<SearchEntry>((r) => ({
      kind: 'repairs',
      icon: r.type === 'Revision' ? 'event_repeat' : 'build',
      title: `#${r.id} · ${r.clientName}`,
      details: [
        { key: 'repairs.types.' + r.type },
        { key: 'repairs.statuses.' + r.status },
        { text: r.description },
      ],
      commands: ['/repairs', r.id],
    })),
    ...more('repairs', result.repairs.hasMore),
  ];
}

/**
 * The toolbar's global search (`Ctrl+K`): clients, quotes and repairs as you type, moved through with
 * the arrow keys and opened with Enter or a click.
 */
@Component({
  selector: 'hvac-global-search-dialog',
  imports: [MatDialogModule, MatIconModule, MatProgressBarModule, TranslocoModule],
  templateUrl: './global-search-dialog.component.html',
  styleUrl: './global-search-dialog.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class GlobalSearchDialogComponent {
  private readonly dialogRef = inject(MatDialogRef<GlobalSearchDialogComponent>);
  private readonly router = inject(Router);
  private readonly searchService = inject(SearchService);

  protected readonly term = signal('');
  protected readonly loading = signal(false);
  protected readonly failed = signal(false);
  /** The term the shown entries answer, so a late reply never labels another term's rows. */
  protected readonly answered = signal<string | null>(null);
  protected readonly entries = signal<SearchEntry[]>([]);
  protected readonly active = signal(0);
  protected readonly searchable = computed(() => isSearchable(this.term().trim()));

  constructor() {
    toObservable(this.term)
      .pipe(
        map((term) => term.trim()),
        debounceTime(200),
        distinctUntilChanged(),
        tap((term) => {
          this.failed.set(false);
          this.loading.set(isSearchable(term));
        }),
        switchMap((term) =>
          !isSearchable(term)
            ? of({ term, entries: [] as SearchEntry[] })
            : this.searchService.search(term).pipe(
                map((result) => ({ term, entries: searchEntries(result, term) })),
                catchError(() => {
                  this.failed.set(true);
                  return of({ term, entries: [] as SearchEntry[] });
                }),
              ),
        ),
        takeUntilDestroyed(),
      )
      .subscribe(({ term, entries }) => {
        this.loading.set(false);
        this.answered.set(isSearchable(term) ? term : null);
        this.entries.set(entries);
        this.active.set(0);
      });
  }

  protected onInput(event: Event): void {
    this.term.set((event.target as HTMLInputElement).value);
  }

  /** Arrow keys move through the rows (wrapping), Enter opens the highlighted one. */
  protected onKeydown(event: KeyboardEvent): void {
    const count = this.entries().length;
    if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      if (count > 0) {
        const step = event.key === 'ArrowDown' ? 1 : -1;
        this.active.set((this.active() + step + count) % count);
        document.getElementById(this.optionId(this.active()))?.scrollIntoView({ block: 'nearest' });
      }
    } else if (event.key === 'Enter') {
      event.preventDefault();
      const entry = this.entries()[this.active()];
      if (entry) {
        this.open(entry);
      }
    }
  }

  protected open(entry: SearchEntry): void {
    this.dialogRef.close();
    void this.router.navigate(entry.commands, { queryParams: entry.queryParams });
  }

  protected optionId(index: number): string {
    return `global-search-option-${index}`;
  }

  /** Whether `index` starts a new kind, so the template can put the kind's heading above it. */
  protected startsGroup(index: number): boolean {
    const entries = this.entries();
    return index === 0 || entries[index - 1].kind !== entries[index].kind;
  }
}
