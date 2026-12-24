import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Params, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { toLocalDateIso } from '../../../core/utils/date.util';
import { vi } from 'vitest';
import { RepairListItem } from '../../../core/models/repair.model';
import { UserRole } from '../../../core/models/branding.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { RepairsService } from '../../../core/services/repairs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { RepairsListComponent } from './repairs-list.component';

const repair = (id: number, extra: Partial<RepairListItem> = {}): RepairListItem => ({
  id,
  type: 'Repair',
  status: 'New',
  clientId: 1,
  clientName: 'Bianchi',
  brand: null,
  description: 'Leak',
  urgent: false,
  insertedAt: '2026-12-01T10:00:00Z',
  total: 80,
  storeId: 1,
  storeName: 'Main',
  ...extra,
});

describe('RepairsListComponent', () => {
  let list: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;
  let changeStatuses: ReturnType<typeof vi.fn>;
  let snackbar: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };

  function setup(params: Params = {}, role: UserRole = 'Sales') {
    changeStatuses = vi.fn(() => of({ changed: 1, unchanged: 1 }));
    snackbar = { success: vi.fn(), error: vi.fn() };
    list = vi.fn(() =>
      of({
        items: [repair(7, { urgent: true, brand: 'Daikin', status: 'Closed' }), repair(6)],
        total: 2,
        page: 1,
        size: 25,
      }),
    );
    navigate = vi.fn(() => Promise.resolve(true));
    const queryParamMap = new BehaviorSubject(convertToParamMap(params));
    TestBed.configureTestingModule({
      imports: [
        RepairsListComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: RepairsService, useValue: { list, changeStatuses } },
        {
          provide: LookupsService,
          useValue: {
            getRepairStatuses: () =>
              of([
                { code: 'New', active: true },
                { code: 'Scheduled', active: true },
                { code: 'Closed', active: false },
              ]),
          },
        },
        { provide: CurrentUserService, useValue: { role: signal(role), listStores: signal([]) } },
        { provide: SnackbarService, useValue: snackbar },
        {
          provide: ActivatedRoute,
          useValue: { queryParamMap, snapshot: { queryParamMap: queryParamMap.value } },
        },
        { provide: Router, useValue: { navigate } },
      ],
    });
    const fixture = TestBed.createComponent(RepairsListComponent);
    fixture.detectChanges();
    TestBed.tick();
    fixture.detectChanges();
    const component = fixture.componentInstance as unknown as {
      query: { setFilter(key: string, value: unknown): void };
      selection: { ids(): number[]; toggle(row: RepairListItem): void };
      changeStatus(status: string): void;
    };
    return { el: fixture.nativeElement as HTMLElement, component, fixture };
  }

  const navigatedTo = () =>
    (navigate.mock.calls.at(-1) as [unknown[], { queryParams: Params }])[1].queryParams;

  it('opens newest first, flagging urgent ones and showing the brand or a dash', () => {
    const { el } = setup();

    expect(list).toHaveBeenCalledWith({ page: 1, size: 25, sort: 'insertedAt:desc' });
    const rows = [...el.querySelectorAll('tr.mat-mdc-row')];
    expect(rows[0].querySelector('.repairs__urgent-icon')).not.toBeNull();
    expect(rows[1].querySelector('.repairs__urgent-icon')).toBeNull();
    // After the checkbox, the type and the client.
    expect(rows.map((r) => r.querySelectorAll('td')[3].textContent!.trim())).toEqual([
      'Daikin',
      '-',
    ]);
    expect(rows[0].querySelector('mat-chip')!.className).toContain('status-chip--closed');
  });

  it('asks for the status, type and urgency the URL describes', () => {
    setup({ status: 'InProgress', type: 'Revision', urgent: 'false', sort: 'total:desc' });

    expect(list).toHaveBeenCalledWith({
      status: 'InProgress',
      type: 'Revision',
      urgent: false,
      page: 1,
      size: 25,
      sort: 'total:desc',
    });
  });

  it('filters through the URL from the first page, and opens a repair', () => {
    const { el, component } = setup({ page: '3' });

    component.query.setFilter('urgent', true);
    expect(navigatedTo()).toMatchObject({ page: null, urgent: 'true' });

    component.query.setFilter('type', 'Revision');
    expect(navigatedTo()).toMatchObject({ page: null, type: 'Revision' });

    (el.querySelector('tr.mat-mdc-row') as HTMLElement).click();
    expect(navigate).toHaveBeenLastCalledWith(['/repairs', 7]);
  });

  it('moves the ticked repairs to a status in one request, then clears and reloads', () => {
    const { el, component, fixture } = setup();
    const boxes = el.querySelectorAll<HTMLInputElement>('td mat-checkbox input');
    boxes[0].click();
    boxes[1].click();
    fixture.detectChanges();
    expect(el.querySelector('.data-table__bulk')!.textContent).toContain('repairs.changeStatus');
    const loads = list.mock.calls.length;

    component.changeStatus('Scheduled');

    expect(changeStatuses).toHaveBeenCalledWith({ ids: [7, 6], status: 'Scheduled' });
    // The menu offers no retired status: the API would refuse it.
    expect((component as unknown as { bulkStatusChoices(): string[] }).bulkStatusChoices()).toEqual(
      ['New', 'Scheduled'],
    );
    expect(snackbar.success).toHaveBeenCalled();
    expect(component.selection.ids()).toEqual([]);
    expect(list.mock.calls.length).toBe(loads + 1);
  });

  it('keeps the ticks and says so when the change is refused', () => {
    const { component } = setup();
    changeStatuses.mockReturnValue(throwError(() => new Error('404')));
    component.selection.toggle(repair(6));

    component.changeStatus('Closed');

    expect(snackbar.error).toHaveBeenCalled();
    expect(component.selection.ids()).toEqual([6]);
  });

  it('offers the status change only to Sales and Admin; export stays for everyone', () => {
    const { el, component, fixture } = setup({}, 'Warehouse');
    component.selection.toggle(repair(6));
    fixture.detectChanges();

    const bar = el.querySelector('.data-table__bulk')!.textContent!;
    expect(bar).not.toContain('repairs.changeStatus');
    expect(bar).toContain('table.exportSelected');
  });

  it('narrows to what the dashboard says needs attention, as of today', () => {
    const { el } = setup({ attention: 'LateVisits' });

    expect(list).toHaveBeenCalledWith(
      expect.objectContaining({ attention: 'LateVisits', today: toLocalDateIso(new Date()) }),
    );
    expect(el.querySelector('hvac-attention-filter mat-chip')!.textContent).toContain(
      'attention.kinds.LateVisits',
    );
  });
});
