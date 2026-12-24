import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { ErpExportsService } from '../../../core/services/erp-exports.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { ErpExportList, ErpExportListItem } from '../../../core/models/erp-export.model';
import { ErpExportFilter, ErpExportsComponent } from './erp-exports.component';

const item = (quoteId: number, status: ErpExportListItem['status']): ErpExportListItem => ({
  quoteId,
  quoteNumber: `${quoteId}/1`,
  clientName: 'Client',
  status,
  attempts: status === 'Failed' ? 8 : 1,
  erpOrderNumber: status === 'Sent' ? `ERP-${quoteId}` : null,
  lastError: status === 'Sent' ? null : 'HTTP 503',
  createdAt: '2026-12-01T10:00:00Z',
  sentAt: status === 'Sent' ? '2026-12-01T10:01:00Z' : null,
  nextAttemptAt: null,
  erpState: status === 'Sent' ? 'Invoiced' : null,
  invoiceNumber: status === 'Sent' ? `FT-${quoteId}` : null,
});

const list = (items: ErpExportListItem[]): ErpExportList => ({
  enabled: true,
  failed: 2,
  pending: 1,
  sent: 1,
  items,
  truncated: false,
  stalled: 1,
  stalledAfterHours: 48,
});

describe('ErpExportsComponent', () => {
  let exports: { getList: ReturnType<typeof vi.fn>; retry: ReturnType<typeof vi.fn> };
  let snackbar: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };

  function setup(show?: string) {
    exports = {
      getList: vi.fn(() =>
        of(list([item(1, 'Failed'), item(2, 'Sent'), item(3, 'Failed'), item(4, 'Pending')])),
      ),
      retry: vi.fn(() => of(2)),
    };
    snackbar = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        ErpExportsComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: ErpExportsService, useValue: exports },
        { provide: SnackbarService, useValue: snackbar },
        { provide: Router, useValue: { navigate: vi.fn() } },
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { queryParamMap: convertToParamMap(show ? { show } : {}) } },
        },
      ],
    });
    // The logic under test is selection, filtering and the requests sent, not the template.
    return TestBed.createComponent(ErpExportsComponent).componentInstance as unknown as {
      selected(): ReadonlySet<number>;
      allSelected(): boolean;
      count(filter: ErpExportFilter): number | null;
      setFilter(filter: ErpExportFilter): void;
      toggle(item: ErpExportListItem): void;
      toggleAll(): void;
      retrySelected(): void;
      when(item: ErpExportListItem): { key: string; date: string | null };
    };
  }

  it('opens on the orders the dashboard asks for, unless it knows no such state', () => {
    const component = setup('Stalled');
    expect(exports.getList).toHaveBeenCalledWith('Stalled');
    expect(component.count('Stalled')).toBe(1);
    TestBed.resetTestingModule();
    setup('Lost');
    expect(exports.getList).toHaveBeenCalledWith('Failed');
  });

  it('opens on the failed orders, with a count per state', () => {
    const component = setup();

    expect(exports.getList).toHaveBeenCalledWith('Failed');
    expect([
      component.count('Failed'),
      component.count('Pending'),
      component.count('Sent'),
      component.count('All'),
    ]).toEqual([2, 1, 1, null]);
  });

  it('selects only failed orders and retries the selection, then reloads', () => {
    const component = setup();

    component.toggleAll();
    expect([...component.selected()]).toEqual([1, 3]);
    expect(component.allSelected()).toBe(true);

    component.toggle(item(3, 'Failed'));
    component.retrySelected();

    expect(exports.retry).toHaveBeenCalledWith([1]);
    expect(snackbar.success).toHaveBeenCalled();
    expect(exports.getList).toHaveBeenCalledTimes(2);
    expect(component.selected().size).toBe(0);
  });

  it('asks for every state under "All" and starts a new selection on a new filter', () => {
    const component = setup();
    component.toggleAll();

    component.setFilter('All');

    expect(exports.getList).toHaveBeenLastCalledWith(null);
    expect(component.selected().size).toBe(0);
  });

  it('sends nothing without a selection', () => {
    setup().retrySelected();

    expect(exports.retry).not.toHaveBeenCalled();
  });

  it('says when each kind of order was or will be handled', () => {
    const component = setup();

    expect(component.when(item(2, 'Sent'))).toEqual({
      key: 'erpExports.sentAt',
      date: '2026-12-01T10:01:00Z',
    });
    expect(component.when(item(1, 'Failed'))).toEqual({
      key: 'erpExports.queuedAt',
      date: '2026-12-01T10:00:00Z',
    });
    expect(component.when(item(4, 'Pending')).key).toBe('erpExports.nextRun');
    expect(
      component.when({ ...item(4, 'Pending'), nextAttemptAt: '2026-12-01T11:00:00Z' }),
    ).toEqual({
      key: 'erpExports.nextAttempt',
      date: '2026-12-01T11:00:00Z',
    });
  });
});
