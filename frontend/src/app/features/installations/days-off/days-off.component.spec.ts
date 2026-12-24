import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of } from 'rxjs';
import { vi } from 'vitest';
import { DayOff } from '../../../core/models/day-off.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { DaysOffService } from '../../../core/services/days-off.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { toLocalDateIso } from '../../../core/utils/date.util';
import { DaysOffComponent } from './days-off.component';

const entry = (values: Partial<DayOff>): DayOff => ({
  id: 1,
  installerId: null,
  installerName: null,
  name: null,
  firstDay: '2026-12-25T00:00:00Z',
  lastDay: '2026-12-25T00:00:00Z',
  slot: null,
  everyYear: false,
  ...values,
});
const ROWS = [
  entry({ name: 'Christmas', everyYear: true }),
  entry({ id: 2, installerId: 3, installerName: 'Anna', lastDay: '2027-01-06T00:00:00Z' }),
  entry({ id: 3, name: 'Stocktaking', slot: 'Morning' }),
];

describe('DaysOffComponent', () => {
  async function setup(url = '/', role = 'Sales') {
    const list = vi.fn((_: object) => of({ items: ROWS, total: 3, page: 1, size: 25 }));
    const open = vi.fn((..._: unknown[]) => ({ afterClosed: () => of(true) }));
    TestBed.configureTestingModule({
      imports: [
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([{ path: '', component: DaysOffComponent }]),
        { provide: DaysOffService, useValue: { list } },
        { provide: LookupsService, useValue: { getInstallers: () => of([]) } },
        { provide: MatDialog, useValue: { open } },
        { provide: CurrentUserService, useValue: { role: signal(role), listStores: signal([]) } },
      ],
    });
    const harness = await RouterTestingHarness.create();
    await harness.navigateByUrl(url, DaysOffComponent);
    harness.detectChanges();
    return { el: harness.routeNativeElement!, list, open };
  }

  it('says when and what, a holiday of every year without the year', async () => {
    const { el } = await setup();
    const rows = [...el.querySelectorAll('tr.mat-mdc-row')].map((r) =>
      [...r.querySelectorAll('td')]
        .map((c) => c.textContent!.replace(/\s+/g, ' ').trim())
        .filter(Boolean),
    );
    expect(rows).toEqual([
      ['25/12 · daysOff.everyYear', 'Christmas', 'daysOff.kinds.Closure'],
      ['25/12/2026 – 06/01/2027', 'Anna', 'daysOff.kinds.Leave'],
      ['25/12/2026 · installations.slots.Morning', 'Stocktaking', 'daysOff.kinds.Closure'],
    ]);
  });

  it('lists what is still to come, unless the past is asked for', async () => {
    const { list } = await setup();
    expect(list).toHaveBeenLastCalledWith(
      expect.objectContaining({ from: toLocalDateIso(new Date()) }),
    );
    TestBed.resetTestingModule();
    const all = await setup('/?past=true&installerId=3');
    const asked = all.list.mock.calls.at(-1)![0];
    expect(asked).toMatchObject({ installerId: 3 });
    expect(asked).not.toHaveProperty('from');
    expect(asked).not.toHaveProperty('past');
  });

  it('opens an entry, and reads the list again after a change', async () => {
    const { el, list, open } = await setup();
    el.querySelector<HTMLElement>('tr.mat-mdc-row')!.click();
    expect(open.mock.calls[0][1]).toMatchObject({ data: { entry: ROWS[0], editable: true } });
    expect(list).toHaveBeenCalledTimes(2);
  });

  it('is only read by who does not plan', async () => {
    const { el, open } = await setup('/', 'Warehouse');
    expect(el.querySelectorAll('.hvac-page__actions button')).toHaveLength(0);
    el.querySelector<HTMLElement>('tr.mat-mdc-row')!.click();
    expect(open.mock.calls[0][1]).toMatchObject({ data: { editable: false } });
  });
});
