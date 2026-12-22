import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Params, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { BehaviorSubject, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { FGasRegisterItem, FGasTotal } from '../../../core/models/fgas-record.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { FGasRecordsService } from '../../../core/services/fgas-records.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { FGasRegisterComponent } from './fgas-register.component';

const record = (id: number, extra: Partial<FGasRegisterItem> = {}): FGasRegisterItem => ({
  id,
  storeId: 1,
  storeName: 'Main',
  recordedAt: '2026-12-10T12:00:00Z',
  clientId: 1,
  clientName: 'Verdi',
  quoteId: 40,
  repairId: null,
  reference: '12/1',
  gasType: 'R32',
  type: 'InitialCharge',
  kilogramsOfGas: 1.2,
  co2EquivalentTonnes: 0.81,
  leakFound: null,
  hasExtraCharge: false,
  signature: {
    technicianId: 3,
    technicianName: 'Marco',
    technicianCertificate: 'P-1',
    companyCertificate: 'C-1',
  },
  void: null,
  ...extra,
});

const TOTALS: FGasTotal[] = [
  {
    gasType: 'R32',
    records: 3,
    kilograms: 1.5,
    refillKilograms: 0.3,
    recoveredKilograms: 0.7,
    co2EquivalentTonnes: 1.0125,
  },
  {
    gasType: 'R410A',
    records: 1,
    kilograms: 0.5,
    refillKilograms: 0,
    recoveredKilograms: 0,
    co2EquivalentTonnes: null,
  },
];

describe('FGasRegisterComponent', () => {
  let register: ReturnType<typeof vi.fn>;
  let registerTotals: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;
  let queryParamMap: BehaviorSubject<ReturnType<typeof convertToParamMap>>;

  function setup(params: Params = {}, totals = () => of(TOTALS)) {
    const items = [
      record(4),
      record(3, {
        quoteId: null,
        repairId: 9,
        reference: '#9',
        gasType: 'R410A',
        type: 'LeakCheck',
        kilogramsOfGas: 0,
        co2EquivalentTonnes: null,
        leakFound: true,
        hasExtraCharge: true,
        signature: {
          technicianId: null,
          technicianName: null,
          technicianCertificate: null,
          companyCertificate: null,
        },
        void: { voidedAt: '2026-12-11T09:00:00Z', voidedBy: 'Ada', reason: 'Typed twice' },
      }),
    ];
    register = vi.fn(() => of({ items, total: 2, page: 1, size: 25 }));
    registerTotals = vi.fn(totals);
    navigate = vi.fn(() => Promise.resolve(true));
    queryParamMap = new BehaviorSubject(convertToParamMap(params));
    TestBed.configureTestingModule({
      imports: [
        FGasRegisterComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: FGasRecordsService, useValue: { register, registerTotals } },
        {
          provide: LookupsService,
          useValue: { getFGasRecordTypes: () => of([]), getInstallers: () => of([]) },
        },
        {
          provide: ActivatedRoute,
          useValue: { queryParamMap, snapshot: { queryParamMap: queryParamMap.value } },
        },
        { provide: Router, useValue: { navigate } },
        { provide: CurrentUserService, useValue: { listStores: signal([]) } },
      ],
    });
    const fixture = TestBed.createComponent(FGasRegisterComponent);
    const settle = () => {
      fixture.detectChanges();
      TestBed.tick();
      fixture.detectChanges();
    };
    settle();
    return { el: fixture.nativeElement as HTMLElement, settle };
  }

  const gases = (el: HTMLElement) =>
    [...el.querySelectorAll<HTMLButtonElement>('.fgas-totals__gas')].map((b) => ({
      button: b,
      text: [...b.children].map((s) => s.textContent!.replace(/\s+/g, ' ').trim()).join(' '),
      pressed: b.getAttribute('aria-pressed'),
    }));
  const navigatedTo = () =>
    (navigate.mock.calls.at(-1) as [unknown[], { queryParams: Params }])[1].queryParams;

  it('lists the records newest first and opens the quote or repair of each', () => {
    const { el } = setup();

    expect(register).toHaveBeenCalledWith({ page: 1, size: 25, sort: 'recordedAt:desc' });
    const rows = [...el.querySelectorAll<HTMLElement>('tr.mat-mdc-row')];
    const cells = (row: HTMLElement) =>
      [...row.querySelectorAll('td:not(.data-table__select)')].map((td) =>
        td.textContent!.replace(/\s+/g, ' ').trim(),
      );
    expect(cells(rows[0]).slice(1)).toEqual([
      'Verdi',
      '12/1',
      'R32',
      '1.20',
      '0.81',
      'fgas.types.InitialCharge',
      'Marco P-1',
      '-',
    ]);
    expect(cells(rows[1]).slice(2)).toEqual([
      '#9',
      'R410A',
      '0.00',
      '-',
      expect.stringMatching(/^fgas\.types\.LeakCheck\s*fgas\.leak\.found$/),
      '-',
      expect.stringMatching(/11\/12\/2026\s*Typed twice/),
    ]);

    rows[0].click();
    expect(navigate).toHaveBeenLastCalledWith(['/quotes', 40]);
    rows[1].click();
    expect(navigate).toHaveBeenLastCalledWith(['/repairs', 9]);
  });

  it('asks for whole local days, the last one included', () => {
    setup({ from: '2026-12-01', to: '2026-12-31', type: 'TopUp', technicianId: '3' });

    const moments = {
      from: new Date(2026, 11, 1).toISOString(),
      to: new Date(2027, 0, 1).toISOString(),
      type: 'TopUp',
      technicianId: 3,
    };
    expect(register).toHaveBeenCalledWith({
      ...moments,
      page: 1,
      size: 25,
      sort: 'recordedAt:desc',
    });
    expect(registerTotals).toHaveBeenCalledWith(moments);
  });

  it('shows the kilograms per gas and narrows the list to the one pressed', () => {
    const { el } = setup({ page: '2' });

    const [r32, r410a] = gases(el);
    expect(r32.text).toContain('R32 1.50 kg');
    expect(r32.text).toContain('fgas.register.refills');
    expect(r32.text).toContain('fgas.register.recovered · 1.01 t CO₂e');
    expect(r410a.text).not.toMatch(/fgas.register.(refills|recovered)|CO₂e/);
    expect([r32.pressed, r410a.pressed]).toEqual(['false', 'false']);

    r410a.button.click();
    expect(navigatedTo()).toMatchObject({ gasType: 'R410A', page: null });
  });

  it('releases the chosen gas, even when no record of it is left', () => {
    const { el } = setup({ gasType: 'r290' });

    const chosen = gases(el).at(-1)!;
    expect([chosen.text.startsWith('R290 0.00 kg'), chosen.pressed]).toEqual([true, 'true']);
    chosen.button.click();
    expect(navigatedTo()).toMatchObject({ gasType: null });
  });

  it('does not add up again for another page, order or gas', () => {
    const { settle } = setup();

    queryParamMap.next(convertToParamMap({ page: '2', sort: 'gas:asc', gasType: 'R32' }));
    settle();

    expect(register).toHaveBeenCalledTimes(2);
    expect(registerTotals).toHaveBeenCalledTimes(1);
  });

  it('leaves the totals out when they cannot be read', () => {
    const { el } = setup({ gasType: 'R32' }, () => throwError(() => new Error('offline')));

    expect(gases(el)).toEqual([]);
    expect(el.querySelectorAll('tr.mat-mdc-row').length).toBe(2);
  });
});
