import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { ClientsService } from '../../../core/services/clients.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { UnitMatricesService } from '../../../core/services/unit-matrices.service';
import { UnitMatrix } from '../../../core/models/catalogue.model';
import { IncentiveScheme, Product, VatOptionLookup } from '../../../core/models/lookup.model';
import { QuoteDetail } from '../../../core/models/quote.model';
import { QuoteFormComponent } from './quote-form.component';
import { AppModule } from '../../../core/models/app-module';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { anIncentiveScheme, aProduct, aVatOption } from '../../../testing/api-fixtures';

const external = aProduct({ id: 1, model: 'EXT', price: 1000 });
const internal: Product = { ...external, id: 2, model: 'INT', price: 300, power: 2500 };
const noMatrix: UnitMatrix = {
  maxIndoorUnits: null,
  source: null,
  indoorUnits: [],
  combinations: [],
};
const vatOptions: VatOptionLookup[] = [
  aVatOption({
    code: 'Standard22',
    label: '22%',
    sortOrder: 1,
    blendShape: 'Split',
    machinesMultiplier: 1.22,
    installationMultiplier: 2.2,
  }),
  aVatOption({
    code: 'Exempt',
    label: 'Esente',
    sortOrder: 2,
    blendShape: 'None',
    machinesMultiplier: 1,
    installationMultiplier: 1,
  }),
];
const client = { id: 9, code: 'CP0009', fullName: 'Mario Rossi' };
const schemes: IncentiveScheme[] = [
  anIncentiveScheme({
    id: 10,
    code: 'DEDUCTION',
    label: 'Deduction',
    kind: 'QuoteAmount',
    defaultAmount: 120,
    sortOrder: 10,
  }),
  anIncentiveScheme({
    id: 30,
    code: 'DISCOUNT',
    label: 'Invoice discount',
    kind: 'InvoiceDiscount',
    percent: 50,
    threshold: 2000,
    rateBelowThreshold: 1.3,
    rateAboveThreshold: 1.2,
    roundingStep: 50,
    requiresVat: true,
    requiresConfirmation: true,
    sortOrder: 30,
  }),
  anIncentiveScheme({
    id: 40,
    code: 'WARRANTY',
    label: 'Warranty',
    kind: 'QuoteAmount',
    percent: 8,
    defaultAmount: 100,
    addToPrice: true,
    chargeBeforeVat: true,
    sortOrder: 40,
  }),
];

function detail(overrides: Partial<QuoteDetail> = {}): QuoteDetail {
  return {
    id: 5,
    number: 12,
    version: 1,
    revision: 0,
    clientId: 9,
    clientName: 'Mario Rossi',
    department: 'Store',
    createdAt: '2026-01-01T00:00:00Z',
    currentStatus: 'Draft',
    surveyDone: false,
    recalled: false,
    confirmed: false,
    predisposed: true,
    vat: 'Exempt',
    manualDiscount: 0,
    machinesPrice: 1000,
    installationPrice: 0,
    rounding: 0,
    finalPrice: 1000,
    incentives: [],
    products: [
      {
        id: 1,
        productId: 1,
        brand: 'Daikin',
        model: 'EXT',
        role: 'ExternalUnit',
        quantity: 1,
        price: 1000,
        discountedPrice: 1000,
      },
    ],
    ductedUnits: [],
    serviceItems: [],
    extras: [],
    statusEvents: [],
    attachments: [],
    followUps: [],
    ...overrides,
  } as QuoteDetail;
}

const sentExport = {
  quoteId: 5,
  status: 'Sent' as const,
  connector: 'Http',
  attempts: 1,
  erpOrderNumber: 'ERP-2026-000001',
  createdAt: '',
};

describe('QuoteFormComponent', () => {
  let quotes: {
    getById: ReturnType<typeof vi.fn>;
    create: ReturnType<typeof vi.fn>;
    update: ReturnType<typeof vi.fn>;
    getErpExport: ReturnType<typeof vi.fn>;
    sendToErp: ReturnType<typeof vi.fn>;
    refreshErpStatus: ReturnType<typeof vi.fn>;
    getSeries: ReturnType<typeof vi.fn>;
    createRevision: ReturnType<typeof vi.fn>;
    createVersion: ReturnType<typeof vi.fn>;
    duplicate: ReturnType<typeof vi.fn>;
    delete: ReturnType<typeof vi.fn>;
    recall: ReturnType<typeof vi.fn>;
    confirm: ReturnType<typeof vi.fn>;
  };

  let getMatrix: ReturnType<typeof vi.fn>;

  function setup(
    params: Record<string, string> = {},
    loaded: QuoteDetail = detail(),
    modules?: AppModule[],
    query: Record<string, string> = {},
    matrix: UnitMatrix = noMatrix,
  ) {
    getMatrix = vi.fn(() => of(matrix));
    quotes = {
      getById: vi.fn(() => of(loaded)),
      getSeries: vi.fn(() => of([loaded])),
      createRevision: vi.fn(() => of(detail({ id: 78, revision: 1 }))),
      createVersion: vi.fn(() => of(detail({ id: 79, version: 2 }))),
      duplicate: vi.fn(() => of(detail({ id: 80, number: 13 }))),
      delete: vi.fn(() => of(undefined)),
      recall: vi.fn(() => of(undefined)),
      confirm: vi.fn(() => of(undefined)),
      create: vi.fn(() => of(detail({ id: 77 }))),
      update: vi.fn(() => of(detail())),
      getErpExport: vi.fn(() => of(null)),
      sendToErp: vi.fn(() =>
        of({
          quoteId: 5,
          status: 'Sent',
          connector: 'Http',
          attempts: 1,
          erpOrderNumber: 'ERP-2026-000001',
          createdAt: '',
        }),
      ),
      refreshErpStatus: vi.fn(() =>
        of({
          ...sentExport,
          erpState: 'Invoiced',
          erpStateLabel: '40 Invoiced',
          invoiceNumber: 'FT-2026-000001',
        }),
      ),
    };
    TestBed.configureTestingModule({
      imports: [
        QuoteFormComponent,
        TranslocoTestingModule.forRoot({
          langs: { it: {} },
          translocoConfig: { availableLangs: ['it'], defaultLang: 'it' },
        }),
      ],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap(params),
              queryParamMap: convertToParamMap(query),
            },
          },
        },
        { provide: QuotesService, useValue: quotes },
        { provide: UnitMatricesService, useValue: { get: getMatrix } },
        ...(modules
          ? [
              {
                provide: CurrentUserService,
                useValue: { moduleOn: (m: AppModule) => modules.includes(m) },
              },
            ]
          : []),
        { provide: ClientsService, useValue: { getById: () => of(client), search: () => of([]) } },
        { provide: SnackbarService, useValue: { success: vi.fn(), error: vi.fn(), info: vi.fn() } },
        {
          provide: LookupsService,
          useValue: {
            getOperators: () => of([]),
            getProducts: (query: { category?: string; ids?: number[] }) =>
              of(
                query.ids
                  ? [external, internal].filter((p) => query.ids!.includes(p.id))
                  : query.category === 'Outdoor'
                    ? [external]
                    : [internal],
              ),
            getServiceItems: () =>
              of([{ id: 1, code: 'BASE_SYSTEM_1', name: 'Single split', price: 400 }]),
            getVatOptions: () => of(vatOptions),
            getQuoteDepartments: () => of([]),
            getDuctSystemTypes: () => of([]),
            getExtraTypes: () => of([]),
            getIncentiveSchemes: () => of(schemes),
            getRefrigerants: () => of([]),
            getFGasRecordTypes: () => of([]),
            getInstallers: () => of([]),
          },
        },
      ],
    });
    // Constructed but not rendered: the logic under test is form state + pricing, not the template.
    return TestBed.createComponent(QuoteFormComponent).componentInstance;
  }

  it('starts with the client whose page asked for the quote', () => {
    const form = setup({}, detail(), undefined, { clientId: String(client.id) }) as unknown as {
      clientControl: { value: unknown };
    };
    expect(form.clientControl.value).toEqual(client);
  });

  it('renders the warranty with its mode and value for a saved quote', () => {
    setup(
      { id: '5' },
      detail({
        incentives: [
          {
            incentiveSchemeId: 40,
            code: 'WARRANTY',
            label: 'Warranty',
            kind: 'QuoteAmount',
            mode: 'Fixed',
            value: 100,
            amount: 100,
            customerAmount: null,
            requiresConfirmation: false,
            confirmed: false,
          },
        ],
      }),
    );
    const fixture = TestBed.createComponent(QuoteFormComponent);
    fixture.detectChanges();

    const rows = Array.from(
      fixture.nativeElement.querySelectorAll('.repeatable-row'),
    ) as HTMLElement[];
    const warranty = rows.find((r) => r.textContent?.includes('Warranty'))!;
    expect(warranty.querySelector('mat-select')).not.toBeNull();
    expect((warranty.querySelector('input[type=number]') as HTMLInputElement).value).toBe('100');
  });

  describe('what the external unit takes', () => {
    const takesTwo: UnitMatrix = {
      maxIndoorUnits: 2,
      source: 'Data book, p. 12',
      indoorUnits: [
        { productId: 2, brand: internal.brand, model: 'INT', active: true, size: '25' },
      ],
      combinations: [{ sizes: '25+25', coolingKw: 5, heatingKw: null }],
    };
    const withIndoor = (quantity: number, overrides: Partial<QuoteDetail> = {}) =>
      detail({
        products: [
          ...detail().products,
          {
            id: 2,
            productId: 2,
            brand: internal.brand,
            model: 'INT',
            role: 'InternalUnit',
            quantity,
            price: 300,
            discountedPrice: 300,
          },
        ],
        ...overrides,
      });
    const settle = async (component: QuoteFormComponent) => {
      TestBed.tick();
      await Promise.resolve();
      TestBed.tick();
      return component;
    };

    it('is read for the unit chosen, and says what goes with it', async () => {
      const component = await settle(setup({ id: '5' }, withIndoor(1), undefined, {}, takesTwo));
      expect(getMatrix).toHaveBeenCalledExactlyOnceWith(1);
      expect(component['estimate']().warning).toBe('sizesTogether');
      expect([...component['fitting']()[0]!]).toEqual([2]);
      expect(component['combination']()).toBeNull();

      component['form'].controls.internalUnits.at(0).controls.quantity.setValue(2);
      expect(component['estimate']().warning).toBeUndefined();
      expect(component['combination']()).toEqual(takesTwo.combinations[0]);
      expect(getMatrix).toHaveBeenCalledOnce();
    });

    it('leaves the choice open without a matrix, and is not asked for a confirmed quote', async () => {
      const component = await settle(setup({ id: '5' }, withIndoor(1)));
      expect(component['unitMatrix']()).toBeNull();
      expect(component['fitting']()).toEqual([null]);

      TestBed.resetTestingModule();
      await settle(
        setup(
          { id: '5' },
          withIndoor(1, { currentStatus: 'Confirmed', confirmed: true }),
          undefined,
          {},
          takesTwo,
        ),
      );
      expect(getMatrix).not.toHaveBeenCalled();
    });
  });

  describe('copies', () => {
    function open(loaded = detail()) {
      const component = setup({ id: '5' }, loaded);
      const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
      return { component, navigate };
    }

    it('opens the new revision, version or duplicate', () => {
      const { component, navigate } = open(detail({ currentStatus: 'Confirmed', confirmed: true }));

      component['newRevision']();
      expect(navigate).toHaveBeenLastCalledWith(['/quotes', 78]);
      component['newVersion']();
      expect(navigate).toHaveBeenLastCalledWith(['/quotes', 79]);
      vi.spyOn(TestBed.inject(MatDialog), 'open').mockReturnValue({
        afterClosed: () => of(4),
      } as never);
      component['duplicate']();
      expect(quotes.duplicate).toHaveBeenCalledWith(5, 4);
      expect(navigate).toHaveBeenLastCalledWith(['/quotes', 80]);
    });

    it('makes no duplicate when the dialog is cancelled', () => {
      const { component } = open();
      vi.spyOn(TestBed.inject(MatDialog), 'open').mockReturnValue({
        afterClosed: () => of(undefined),
      } as never);
      component['duplicate']();
      expect(quotes.duplicate).not.toHaveBeenCalled();
    });

    it('asks before leaving unsaved changes behind, until they are saved', () => {
      const { component } = open();
      const confirm = vi.spyOn(window, 'confirm').mockReturnValue(false);
      component['form'].markAsDirty();
      component['newRevision']();
      expect(confirm).toHaveBeenCalledOnce();
      expect(quotes.createRevision).not.toHaveBeenCalled();

      component['submit']();
      component['newRevision']();
      expect(confirm).toHaveBeenCalledOnce();
      expect(quotes.createRevision).toHaveBeenCalledWith(5);
    });

    it('shows why a copy or a deletion was refused', () => {
      const { component } = open();
      const refusal = throwError(() => ({ status: 400, error: { detail: 'Not compatible.' } }));
      quotes.createVersion.mockReturnValue(refusal);
      quotes.delete.mockReturnValue(refusal);
      vi.spyOn(window, 'confirm').mockReturnValue(true);

      component['newVersion']();
      component['deleteQuote']();

      expect(TestBed.inject(SnackbarService).error).toHaveBeenCalledTimes(2);
      expect(TestBed.inject(SnackbarService).error).toHaveBeenCalledWith('Not compatible.');
      expect(component['copying']()).toBe(false);
    });

    it('keeps the client of a saved quote', () => {
      const { component } = open();
      expect(component['clientControl'].disabled).toBe(true);
      component['submit']();
      expect(quotes.update).toHaveBeenCalledWith(5, expect.objectContaining({ clientId: 9 }));
    });
  });

  it('previews the price live from the form and the server-provided lookups', () => {
    const component = setup();
    component['form'].controls.vat.setValue('Standard22');
    // What the pickers do on a pick: set the id and hand the unit to the form.
    component['rememberProduct'](external);
    component['form'].controls.externalUnit.controls.productId.setValue(1);
    component['addInternalUnit']();
    component['rememberProduct'](internal);
    component['form'].controls.internalUnits.at(0).controls.productId.setValue(2);

    const estimate = component['estimate']();
    expect(estimate.machinesPrice).toBe(1300);
    expect(estimate.installationPrice).toBe(400);
    expect(estimate.finalPrice).toBeCloseTo(1978, 6);
  });

  it("loads a saved quote's units by id, so it is priced without the catalogue", () => {
    const component = setup({ id: '5' });

    expect([...component['knownProducts']().keys()]).toEqual([1]);
    expect(component['estimate']().machinesPrice).toBeGreaterThan(0);
  });

  it('does not submit without a selected client', async () => {
    const component = setup();
    component['form'].controls.externalUnit.controls.productId.setValue(1);

    await component['submit']();

    expect(quotes.create).not.toHaveBeenCalled();
  });

  it('creates the quote with mapped product lines and navigates to it', async () => {
    const component = setup();
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    component['clientControl'].setValue(client as never);
    component['form'].controls.vat.setValue('Exempt');
    component['form'].controls.externalUnit.controls.productId.setValue(1);

    await component['submit']();

    expect(quotes.create).toHaveBeenCalledTimes(1);
    const request = quotes.create.mock.calls[0][0];
    expect(request.clientId).toBe(9);
    expect(request.products).toEqual([{ productId: 1, role: 'ExternalUnit', quantity: 1 }]);
    expect(request.incentives).toEqual([]);
    expect(navigate).toHaveBeenCalledWith(['/quotes', 77], { replaceUrl: true });
  });

  it('offers a retired VAT option only to the quote that has it, and still prices with it', () => {
    vatOptions[1] = { ...vatOptions[1], active: false };
    try {
      const fresh = setup();
      expect(fresh['vatChoices']().map((v: { code: string }) => v.code)).toEqual(['Standard22']);

      TestBed.resetTestingModule();
      const saved = setup({ id: '5' }, detail({ vat: 'Exempt' }));
      expect(saved['vatChoices']().map((v: { code: string }) => v.code)).toEqual([
        'Standard22',
        'Exempt',
      ]);
      expect(saved['vatOptions']().length).toBe(2);
    } finally {
      vatOptions[1] = { ...vatOptions[1], active: true };
    }
  });

  it('loads an existing draft quote into an editable form', () => {
    const component = setup({ id: '5' });

    expect(quotes.getById).toHaveBeenCalledWith(5);
    expect(component['form'].controls.externalUnit.controls.productId.value).toBe(1);
    expect(component['form'].disabled).toBe(false);
  });

  it('sends selected schemes with the mode and value of quote amounts only', async () => {
    const component = setup();
    component['clientControl'].setValue(client as never);
    component['form'].controls.externalUnit.controls.productId.setValue(1);
    const [deduction, discount, warranty] = component['form'].controls.incentives.controls;
    deduction.patchValue({ selected: true, value: 90 });
    discount.patchValue({ selected: true, value: 5 }); // ignored: computed by the server
    warranty.patchValue({ selected: true });
    component['setAmountMode'](warranty, schemes[2], 'Fixed');

    await component['submit']();

    const request = quotes.create.mock.calls[0][0];
    expect(request.incentives).toEqual([
      { incentiveSchemeId: 10, mode: 'Fixed', value: 90 },
      { incentiveSchemeId: 30 },
      { incentiveSchemeId: 40, mode: 'Fixed', value: 100 },
    ]);
  });
  it("restores a saved quote's schemes into the form", () => {
    const component = setup(
      { id: '5' },
      detail({
        incentives: [
          {
            incentiveSchemeId: 40,
            code: 'WARRANTY',
            label: 'Warranty',
            kind: 'QuoteAmount',
            mode: 'Percent',
            value: 10,
            amount: 100,
            customerAmount: null,
            requiresConfirmation: false,
            confirmed: false,
          },
        ],
      }),
    );

    const [deduction, , warranty] = component['form'].controls.incentives.getRawValue();
    expect(deduction.selected).toBe(false);
    expect(warranty).toEqual({ incentiveSchemeId: 40, selected: true, mode: 'Percent', value: 10 });
  });
  it('offers a retired scheme only to the quote that carries it, which keeps it on save', async () => {
    schemes[2] = { ...schemes[2], active: false };
    try {
      const fresh = setup();
      expect(fresh['quoteSchemes']().map((s: IncentiveScheme) => s.code)).toEqual([
        'DEDUCTION',
        'DISCOUNT',
      ]);
      expect(fresh['form'].controls.incentives.length).toBe(2);

      TestBed.resetTestingModule();
      const saved = setup(
        { id: '5' },
        detail({
          incentives: [
            {
              incentiveSchemeId: 40,
              code: 'WARRANTY',
              label: 'Warranty',
              kind: 'QuoteAmount',
              mode: 'Percent',
              value: 10,
              amount: 100,
              customerAmount: null,
              requiresConfirmation: false,
              confirmed: false,
            },
          ],
        }),
      );
      saved['clientControl'].setValue(client as never);
      await saved['submit']();

      expect(quotes.update.mock.calls[0][1].incentives).toEqual([
        { incentiveSchemeId: 40, mode: 'Percent', value: 10 },
      ]);
    } finally {
      schemes[2] = { ...schemes[2], active: true };
    }
  });
  it('previews the warranty live: % of the equipment list, or a fixed amount once per quote', () => {
    const component = setup();
    const unit = component['form'].controls.externalUnit;
    component['rememberProduct'](external);
    unit.controls.productId.setValue(1);
    unit.controls.quantity.setValue(2);
    const warranty = component['form'].controls.incentives.at(2);
    warranty.patchValue({ selected: true });
    expect(component['estimate']().machinesPrice).toBe(2000 + 160); // default: 8% of 2000

    component['setAmountMode'](warranty, schemes[2], 'Fixed');

    expect(component['estimate']().machinesPrice).toBe(2000 + 100); // €100 for the whole quote
  });
  it("shows a confirmed quote's ERP status and sends it on request", () => {
    setup({ id: '5' }, detail({ currentStatus: 'Confirmed', confirmed: true }));
    quotes.getErpExport.mockReturnValue(
      of({
        quoteId: 5,
        status: 'Failed',
        connector: 'Http',
        attempts: 8,
        lastError: 'ERP answered 503',
        createdAt: '',
      }),
    );
    const fixture = TestBed.createComponent(QuoteFormComponent);
    fixture.detectChanges();

    const erp = fixture.nativeElement.querySelector('.quote-form__erp') as HTMLElement;
    expect(erp.textContent).toContain('ERP answered 503');

    fixture.componentInstance['sendToErp']();
    fixture.detectChanges();

    expect(quotes.sendToErp).toHaveBeenCalledWith(5);
    expect(fixture.componentInstance['erpExport']()?.erpOrderNumber).toBe('ERP-2026-000001');
  });

  it('leaves the ERP panel out, and asks the API nothing, while the ERP module is switched off', () => {
    setup({ id: '5' }, detail({ currentStatus: 'Confirmed', confirmed: true }), ['FGas']);
    const fixture = TestBed.createComponent(QuoteFormComponent);
    fixture.detectChanges();

    expect(quotes.getErpExport).not.toHaveBeenCalled();
    expect(fixture.nativeElement.querySelector('.quote-form__erp')).toBeNull();
    expect(fixture.nativeElement.querySelector('hvac-fgas-records-section')).not.toBeNull();
  });

  it('shows where a sent order stands in the ERP and checks it on request until it is final', () => {
    setup({ id: '5' }, detail({ currentStatus: 'Confirmed', confirmed: true }));
    quotes.getErpExport.mockReturnValue(
      of({ ...sentExport, erpState: 'InProgress', erpStateLabel: '20 In production' }),
    );
    const fixture = TestBed.createComponent(QuoteFormComponent);
    fixture.detectChanges();

    const state = () =>
      fixture.nativeElement.querySelector('.quote-form__erp-state') as HTMLElement;
    expect(state().textContent).toContain('quotes.erp.state.InProgress');
    expect(state().textContent).toContain('20 In production');

    (state().querySelector('button') as HTMLButtonElement).click();
    fixture.detectChanges();

    expect(quotes.refreshErpStatus).toHaveBeenCalledWith(5);
    expect(fixture.componentInstance['erpExport']()?.invoiceNumber).toBe('FT-2026-000001');
    expect(state().textContent).toContain('quotes.erp.state.Invoiced');
    expect(state().querySelector('button')).toBeNull(); // invoiced: nothing more to ask
  });

  it('records a recall with its notes and the day to call again, and nothing when cancelled', () => {
    const component = setup({ id: '5' }, detail({ currentStatus: 'SurveyDone', surveyDone: true }));
    const open = vi.spyOn(TestBed.inject(MatDialog), 'open');

    open.mockReturnValue({ afterClosed: () => of(undefined) } as never);
    component['recall']();
    expect(quotes.recall).not.toHaveBeenCalled();

    open.mockReturnValue({
      afterClosed: () => of({ note: 'No answer', dueDate: '2099-01-02' }),
    } as never);
    component['recall']();
    expect(quotes.recall).toHaveBeenCalledWith(5, {
      notes: 'No answer',
      followUpDate: '2099-01-02',
    });
  });

  it('locks the form when editing a confirmed quote', () => {
    const component = setup({ id: '5' }, detail({ currentStatus: 'Confirmed', confirmed: true }));

    expect(component['form'].disabled).toBe(true);
    expect(component['clientControl'].disabled).toBe(true);
  });

  describe('when someone else saves the quote meanwhile', () => {
    const labour = (quantity: number) => ({
      id: 1,
      serviceItemId: 1,
      name: 'Single split',
      quantity,
      unitPrice: 400,
      lineTotal: 400 * quantity,
    });
    const opened = detail({
      rowVersion: 'v1',
      installationPositionNotes: 'Third floor',
      serviceItems: [labour(1)] as never,
    });
    const theirs = detail({
      rowVersion: 'v2',
      installationPositionNotes: 'Second floor',
      serviceItems: [labour(3)] as never,
    });
    const stale = (rowVersion = 'v2') =>
      throwError(
        () =>
          new HttpErrorResponse({
            status: 409,
            error: { changed: { by: 'anna', at: '2026-03-02T09:00:00Z', rowVersion } },
          }),
      );

    function open(answer: string | undefined) {
      const component = setup({ id: '5' }, opened);
      const dialog = vi
        .spyOn(TestBed.inject(MatDialog), 'open')
        .mockReturnValue({ afterClosed: () => of(answer) } as never);
      const { controls } = component['form'];
      controls.installationPositionNotes.setValue('Fourth floor');
      controls.installationPositionNotes.markAsDirty();
      return {
        component,
        controls,
        dialog,
        sent: () => quotes.update.mock.calls.map(([, r]) => r.rowVersion),
      };
    }

    it('says so and keeps what was typed', async () => {
      const { component, controls, dialog, sent } = open(undefined);
      quotes.update.mockReturnValue(stale());
      await component['submit']();
      expect(dialog).toHaveBeenCalledOnce();
      expect(sent()).toEqual(['v1']);
      expect(controls.installationPositionNotes.value).toBe('Fourth floor');
      expect(component['form'].dirty).toBe(true);
      expect(component['saving']()).toBe(false);
    });

    it('loads theirs in place of what was typed, each line once', async () => {
      const { component, controls, sent } = open('reload');
      quotes.update.mockReturnValueOnce(stale());
      quotes.getById.mockReturnValue(of(theirs));
      await component['submit']();
      expect(controls.installationPositionNotes.value).toBe('Second floor');
      expect(controls.serviceItems.getRawValue()).toEqual([{ serviceItemId: 1, quantity: 3 }]);
      expect(component['form'].dirty).toBe(false);

      await component['submit']();
      expect(sent()).toEqual(['v1', 'v2']);
    });

    it('saves over theirs when told to, and the next save follows from it', async () => {
      const { component, sent } = open('replace');
      quotes.update.mockReturnValueOnce(stale()).mockReturnValue(of(detail({ rowVersion: 'v3' })));
      await component['submit']();
      await component['submit']();
      expect(sent()).toEqual(['v1', 'v2', 'v3']);
    });

    it('is not taken for having seen an edit that was read again only for its status', async () => {
      const { component, sent } = open(undefined);
      quotes.getById.mockReturnValue(of(theirs));
      component['reloadQuote'](5);
      expect(component['quote']()?.rowVersion).toBe('v2');
      quotes.update.mockReturnValue(stale());
      await component['submit']();
      expect(sent()).toEqual(['v1']);
    });

    it('does not confirm what was not seen, nor offers to', () => {
      const { component, dialog } = open('reload');
      quotes.confirm.mockReturnValue(stale());
      quotes.getById.mockReturnValue(of(theirs));
      component['confirmQuote']();
      expect(quotes.confirm.mock.calls).toEqual([[5, 'v1']]);
      expect(dialog.mock.calls[0][1]?.data).toMatchObject({ canReplace: false });
      expect(component['form'].controls.installationPositionNotes.value).toBe('Second floor');
    });
  });
});
