import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, Router, convertToParamMap, provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { UnitMatrix, UpdateUnitMatrixRequest } from '../../../core/models/catalogue.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { aProduct } from '../../../testing/api-fixtures';
import { SettingsTrailService } from '../layout/settings-trail';
import { UnitMatricesComponent } from './unit-matrices.component';
import { UnitMatrixComponent } from './unit-matrix.component';

const outdoor = aProduct({ id: 1, brand: 'Acme', model: 'OUT-3' });
const indoor = (productId: number, size: string | null) => ({
  productId,
  brand: 'Acme',
  model: `IN-${productId}`,
  active: true,
  size,
});
const NONE: UnitMatrix = { maxIndoorUnits: null, source: null, indoorUnits: [], combinations: [] };
const OTHERS: UnitMatrix = {
  maxIndoorUnits: 2,
  source: 'Book 2026, p. 12',
  indoorUnits: [indoor(5, '20'), indoor(6, '35')],
  combinations: [{ sizes: '20+35', coolingKw: 5.2, heatingKw: null }],
};
const listed = (productId: number, model: string) => ({
  productId,
  brand: 'Acme',
  model,
  active: true,
  maxIndoorUnits: 2,
  indoorUnits: 2,
  combinations: 1,
  source: null,
  updatedAt: '2026-12-01T10:00:00Z',
  updatedBy: 'admin@example.com',
});

describe('compatible units settings', () => {
  afterEach(() => vi.restoreAllMocks());

  function configure(
    stored: UnitMatrix,
    update = (_: number, r: UpdateUnitMatrixRequest) =>
      of({ ...stored, ...r } as unknown as UnitMatrix),
  ) {
    const service = {
      list: vi.fn(() => of([listed(1, 'OUT-3'), listed(2, 'OUT-2')])),
      get: vi.fn((id: number) => of(id === 1 ? stored : OTHERS)),
      update: vi.fn(update),
      delete: vi.fn(() => of(undefined)),
    };
    const snackbar = { success: vi.fn(), error: vi.fn() };
    TestBed.configureTestingModule({
      imports: [
        UnitMatrixComponent,
        UnitMatricesComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ productId: '1' }) } },
        },
        { provide: UnitMatricesService, useValue: service },
        { provide: LookupsService, useValue: { getProducts: () => of([outdoor]) } },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    return { service, snackbar, navigate };
  }

  function open(stored = NONE, update?: Parameters<typeof configure>[1]) {
    const mocks = configure(stored, update);
    const fixture = TestBed.createComponent(UnitMatrixComponent);
    fixture.detectChanges();
    const component = fixture.componentInstance;
    const { controls } = component['form'];
    const change = (does: () => void) => {
      does();
      component['form'].markAsDirty();
      fixture.detectChanges();
    };
    const submit = () =>
      (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>(
        'button[type=submit]',
      )!;
    return { ...mocks, fixture, component, controls, change, submit };
  }

  it('saves the units with their sizes and the combinations as typed', () => {
    const { component, controls, change, submit, service, snackbar } = open();
    expect(TestBed.inject(SettingsTrailService).detail()).toBe('Acme OUT-3');
    expect(submit().disabled).toBe(true);

    component['add'](aProduct({ id: 5, brand: 'Acme', model: 'IN-5' }));
    component['add'](aProduct({ id: 5, brand: 'Acme', model: 'IN-5' }));
    expect(controls.units.length).toBe(1);
    change(() => {
      controls.maxIndoorUnits.setValue(3);
      controls.units.at(0).controls.size.setValue(' 25 ');
      controls.combinations.setValue('25+25 5,2 6\n25');
    });
    submit().click();

    expect(service.update).toHaveBeenCalledExactlyOnceWith(1, {
      maxIndoorUnits: 3,
      source: null,
      indoorUnits: [{ productId: 5, size: '25' }],
      combinations: [
        { sizes: '25+25', coolingKw: 5.2, heatingKw: 6 },
        { sizes: '25', coolingKw: null, heatingKw: null },
      ],
    });
    expect(snackbar.success).toHaveBeenCalled();
  });

  it('says what is missing before it can be saved', () => {
    const { component, controls, change, submit } = open(OTHERS);
    const typed = (does: () => void) => {
      change(does);
      return [component['note']()?.key, submit().disabled];
    };

    expect(typed(() => undefined)).toEqual([undefined, false]);
    expect(typed(() => controls.combinations.setValue('20+35\n50+20'))).toEqual([
      'unusedSizes',
      false,
    ]);
    expect(typed(() => controls.combinations.setValue('20+20+35'))).toEqual(['tooLong', true]);
    expect(typed(() => controls.combinations.setValue('20/35'))).toEqual([undefined, true]);
    expect(controls.combinations.errors).toEqual({ unreadable: { line: 1 } });
    expect(typed(() => controls.combinations.setValue('20+35'))).toEqual([undefined, false]);
    expect(typed(() => controls.units.at(0).controls.size.setValue(''))).toEqual([
      'sizeMissing',
      true,
    ]);
    expect(typed(() => controls.combinations.setValue(''))).toEqual([undefined, false]);
    expect(typed(() => controls.maxIndoorUnits.setValue(21))).toEqual([undefined, true]);
    expect(typed(() => controls.units.clear())).toEqual(['noUnits', true]);
  });

  it("starts from another outdoor unit's, and goes back to its own", () => {
    const { component, controls, submit, service, fixture } = open();
    expect(component['others']().map((o) => o.productId)).toEqual([2]);

    component['startFrom'](2);
    fixture.detectChanges();
    expect(controls.combinations.value).toBe('20+35 5.2');
    expect(controls.units.getRawValue().map((u) => [u.productId, u.size])).toEqual([
      [5, '20'],
      [6, '35'],
    ]);
    expect(submit().disabled).toBe(false);
    expect(service.update).not.toHaveBeenCalled();

    component['revert']();
    expect(controls.units.length).toBe(0);
    expect(component['form'].pristine).toBe(true);
  });

  it('deletes it once confirmed, and says why the API refused a change', () => {
    const { component, change, submit, service, snackbar, navigate } = open(OTHERS, () =>
      throwError(
        () => new HttpErrorResponse({ status: 400, error: { detail: 'Not an indoor unit.' } }),
      ),
    );
    change(() => undefined);
    submit().click();
    expect(snackbar.error).toHaveBeenCalledWith('Not an indoor unit.');
    expect(submit().disabled).toBe(false);

    const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
    component['delete']();
    expect(service.delete).not.toHaveBeenCalled();
    confirm.mockReturnValue(true);
    component['delete']();
    expect(service.delete).toHaveBeenCalledExactlyOnceWith(1);
    expect(navigate).toHaveBeenCalledWith(['/settings/company/unit-matrices']);
  });

  it('lists the outdoor units that have one, and opens the one searched for', async () => {
    const { navigate } = configure(NONE);
    const fixture = TestBed.createComponent(UnitMatricesComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    const rows = [...(fixture.nativeElement as HTMLElement).querySelectorAll('tr.mat-mdc-row')].map(
      (r) => r.textContent,
    );
    expect(rows.length).toBe(2);
    expect(rows[0]).toContain('Acme OUT-3');

    fixture.componentInstance['open'](outdoor);
    expect(navigate).toHaveBeenCalledWith(['/settings/company/unit-matrices', 1]);
  });
});
