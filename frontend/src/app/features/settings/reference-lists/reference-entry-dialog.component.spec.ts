import { TestBed } from '@angular/core/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';
import { HttpErrorResponse } from '@angular/common/http';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Operator } from '../../../core/models/lookup.model';
import { IncentiveSchemeAdmin, PriceListAdmin } from '../../../core/models/catalogue.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { ReferenceListsService } from '../../../core/services/reference-lists.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import {
  ReferenceEntryDialogComponent,
  ReferenceEntryDialogData,
} from './reference-entry-dialog.component';
import { REFERENCE_LISTS, ReferenceField, ReferenceOption } from './reference-lists';
import {
  anExtraType,
  anIncentiveScheme,
  anInstaller,
  aServiceItem,
} from '../../../testing/api-fixtures';

const operator: Operator = {
  id: 5,
  code: 'OP1',
  name: 'Anna',
  extension: 12,
  email: null,
  active: true,
};
const engineRow = aServiceItem({ id: 7, code: 'BASE_SYSTEM_1', name: 'Single split', price: 400 });
const wiring = anExtraType({ id: 3 });
const retail: PriceListAdmin = {
  id: 4,
  description: 'Retail',
  vat: 22,
  markup: 30,
  initialDiscount: 0,
  transportFee: 0,
  wasteDisposalFee: 0,
  depositFee: 0,
  coversExternalCode: false,
  discountTiers: [10, 5],
  products: 2,
};

const discount: IncentiveSchemeAdmin = {
  ...anIncentiveScheme({
    id: 9,
    code: 'DISCOUNT',
    label: 'Invoice discount',
    kind: 'InvoiceDiscount',
    percent: 50,
    requiresVat: true,
    requiresConfirmation: true,
    threshold: 2000,
    rateBelowThreshold: 1.3,
    rateAboveThreshold: 1.2,
    roundingStep: 50,
    sortOrder: 1,
  }),
  pdfLabel: null,
  pdfInvoiceDiscountNote: null,
  quotes: 0,
};

describe('ReferenceEntryDialogComponent', () => {
  let lists: {
    create: ReturnType<typeof vi.fn>;
    update: ReturnType<typeof vi.fn>;
    delete: ReturnType<typeof vi.fn>;
  };
  let snackbar: { success: ReturnType<typeof vi.fn>; error: ReturnType<typeof vi.fn> };
  let close: ReturnType<typeof vi.fn>;

  const store = (id: number, isActive = true) => ({ id, name: `Store ${id}`, isActive });

  function setup(data: ReferenceEntryDialogData, stores = [store(1)]) {
    lists = {
      create: vi.fn(() => of(operator)),
      update: vi.fn(() => of(operator)),
      delete: vi.fn(() => of(undefined)),
    };
    snackbar = { success: vi.fn(), error: vi.fn() };
    close = vi.fn();
    TestBed.configureTestingModule({
      imports: [
        ReferenceEntryDialogComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: MAT_DIALOG_DATA, useValue: data },
        { provide: MatDialogRef, useValue: { close } },
        { provide: ReferenceListsService, useValue: lists },
        { provide: SnackbarService, useValue: snackbar },
        {
          provide: LookupsService,
          useValue: { getProductTypes: () => of([{ id: 1, name: 'Split' }]) },
        },
        { provide: TenantAdminService, useValue: { getStores: () => of(stores) } },
      ],
    });
    // The logic under test is form state and the request it sends, not the template.
    return TestBed.createComponent(ReferenceEntryDialogComponent).componentInstance as unknown as {
      form: ReferenceEntryDialogComponent['form'];
      locked: string | null;
      installer: { id: number } | null;
      fields(): readonly ReferenceField[];
      options(field: ReferenceField): ReferenceOption[];
      submit(): void;
      remove(): void;
      addStep(key: string): void;
      removeStep(key: string, index: number): void;
    };
  }

  afterEach(() => vi.restoreAllMocks());

  it('adds an active entry from the list fields', () => {
    const dialog = setup({ config: REFERENCE_LISTS.operators });
    expect(dialog.form.invalid).toBe(true);
    dialog.form.patchValue({ code: ' OP2 ', name: 'Bruno', extension: '7' });

    dialog.submit();

    expect(lists.create).toHaveBeenCalledWith('operators', {
      code: 'OP2',
      name: 'Bruno',
      extension: 7,
      email: null,
      active: true,
    });
    expect(close).toHaveBeenCalledWith('saved');
  });

  it('gives an address for their calendar to an installer who still works here', () => {
    const { installers, operators } = REFERENCE_LISTS;
    expect(setup({ config: installers, entry: anInstaller({ id: 4 }) }).installer?.id).toBe(4);
    for (const data of [
      { config: installers },
      { config: installers, entry: anInstaller({ active: false }) },
      { config: operators, entry: operator },
    ]) {
      TestBed.resetTestingModule();
      expect(setup(data).installer).toBeNull();
    }
  });

  it('retires an entry it edits', () => {
    const dialog = setup({ config: REFERENCE_LISTS.operators, entry: operator });
    expect(dialog.form.value['name']).toBe('Anna');
    dialog.form.controls['active'].setValue(false);

    dialog.submit();

    expect(lists.update).toHaveBeenCalledWith(
      'operators',
      5,
      expect.objectContaining({ code: 'OP1', extension: 12, active: false }),
    );
  });

  it('edits the last day of an installer certificate as a calendar day', () => {
    const entry = anInstaller({
      id: 3,
      fGasCertificateNumber: 'P-1',
      fGasCertificateExpiresOn: '2030-06-30T00:00:00Z',
    });
    const dialog = setup({ config: REFERENCE_LISTS.installers, entry });
    const last = dialog.form.controls['fGasCertificateExpiresOn'];
    expect(last.value).toEqual(new Date(2030, 5, 30));
    last.setValue(new Date(2035, 5, 30));

    dialog.submit();

    expect(lists.update.mock.calls[0][2]).toMatchObject({
      fGasCertificateNumber: 'P-1',
      fGasCertificateExpiresOn: '2035-06-30T00:00:00',
    });
  });

  it('asks which store an installer works for only when the company has several', () => {
    const entry = anInstaller({ storeId: 3, storeName: 'Store 3' });
    const storeField = (dialog: ReturnType<typeof setup>) =>
      dialog.fields().find((f) => f.key === 'storeId');
    expect(storeField(setup({ config: REFERENCE_LISTS.installers, entry }))).toBeUndefined();

    TestBed.resetTestingModule();
    const stores = [store(1), store(2, false), store(3, false)];
    const dialog = setup({ config: REFERENCE_LISTS.installers, entry }, stores);
    // A closed store is offered only to who already works there.
    expect(dialog.options(storeField(dialog)!).map((o) => o.id)).toEqual([1, 3]);

    dialog.form.controls['storeId'].setValue(null);
    dialog.submit();
    expect(lists.update.mock.calls[0][2]).toMatchObject({ storeId: null });
  });

  it('refuses a crew outside 1–99', () => {
    const dialog = setup({ config: REFERENCE_LISTS.installers });
    dialog.form.patchValue({ name: 'Marco', crew: 100 });

    dialog.submit();

    expect(dialog.form.invalid).toBe(true);
    expect(lists.create).not.toHaveBeenCalled();
  });

  it('shows why an entry in use cannot be deleted, and stays open', () => {
    vi.spyOn(window, 'confirm').mockReturnValue(true);
    const dialog = setup({ config: REFERENCE_LISTS.operators, entry: operator });
    lists.delete.mockReturnValue(
      throwError(
        () =>
          new HttpErrorResponse({
            status: 409,
            error: { detail: "'Anna' is named on 2 record(s), so it cannot be deleted." },
          }),
      ),
    );

    dialog.remove();

    expect(lists.delete).toHaveBeenCalledWith('operators', 5);
    expect(snackbar.error).toHaveBeenCalledWith(expect.stringContaining('named on 2 record(s)'));
    expect(close).not.toHaveBeenCalled();
  });

  it('edits a price list ladder step by step, up to ten steps', () => {
    const dialog = setup({ config: REFERENCE_LISTS.priceLists, entry: retail });
    expect('active' in dialog.form.controls).toBe(false);
    dialog.removeStep('discountTiers', 0);
    dialog.addStep('discountTiers');
    dialog.form.controls['discountTiers'].setValue([5, 2.5]);

    dialog.submit();

    expect(lists.update).toHaveBeenCalledWith(
      'priceLists',
      4,
      expect.objectContaining({ vat: 22, markup: 30, discountTiers: [5, 2.5] }),
    );
    for (let i = 0; i < 12; i++) dialog.addStep('discountTiers');
    expect(dialog.form.controls['discountTiers'].value).toHaveLength(10);
  });

  it('refuses a percentage above 100 on the ladder', () => {
    const dialog = setup({ config: REFERENCE_LISTS.priceLists, entry: retail });
    dialog.form.controls['discountTiers'].setValue([120, 5]);

    dialog.submit();

    expect(lists.update).not.toHaveBeenCalled();
  });

  it('keeps a service item the pricing reads active, and offers no delete', () => {
    const dialog = setup({ config: REFERENCE_LISTS.serviceItems, entry: engineRow });
    expect(dialog.locked).toBe('engineRow');
    expect(dialog.form.controls['active'].disabled).toBe(true);
    dialog.form.patchValue({ price: 450 });

    dialog.submit();

    expect(lists.update).toHaveBeenCalledWith(
      'serviceItems',
      7,
      expect.objectContaining({ price: 450, active: true }),
    );
  });

  it('keeps an extra type code as it was added', () => {
    const dialog = setup({ config: REFERENCE_LISTS.extraTypes, entry: wiring });
    expect(dialog.form.controls['code'].disabled).toBe(true);

    dialog.submit();

    expect(lists.update).toHaveBeenCalledWith(
      'extraTypes',
      3,
      expect.objectContaining({ code: 'WIRING', quantityBased: true, excludedFromVat: false }),
    );
  });

  it('asks an incentive scheme only for the parameters of the calculation picked', () => {
    const dialog = setup({ config: REFERENCE_LISTS.incentiveSchemes });
    dialog.form.patchValue({ code: 'fee', label: 'Fee', percent: 8 });
    expect(dialog.form.valid).toBe(true);

    dialog.form.controls['kind'].setValue('InvoiceDiscount');
    expect(dialog.form.controls['percent'].disabled).toBe(true);
    expect(dialog.form.valid).toBe(false);
    dialog.form.patchValue({
      threshold: 2000,
      rateBelowThreshold: 1.225,
      rateAboveThreshold: 1.2,
      roundingStep: 50,
      customerShare: 50,
    });
    // The API keeps two decimals and refuses more.
    expect(dialog.form.controls['rateBelowThreshold'].invalid).toBe(true);
    dialog.form.controls['rateBelowThreshold'].setValue(1.3);

    dialog.submit();

    expect(lists.create).toHaveBeenCalledWith(
      'incentiveSchemes',
      expect.objectContaining({
        code: 'FEE',
        kind: 'InvoiceDiscount',
        percent: 50,
        threshold: 2000,
      }),
    );
  });

  it('keeps the calculation of an incentive scheme, and the customer’s share once quotes show it', () => {
    const unused = setup({ config: REFERENCE_LISTS.incentiveSchemes, entry: discount });
    expect(unused.form.controls['kind'].disabled).toBe(true);
    expect(unused.form.controls['customerShare'].enabled).toBe(true);

    TestBed.resetTestingModule();
    const used = setup({
      config: REFERENCE_LISTS.incentiveSchemes,
      entry: { ...discount, quotes: 3 } as IncentiveSchemeAdmin,
    });
    expect(used.form.controls['customerShare'].disabled).toBe(true);
    used.form.controls['rateAboveThreshold'].setValue(1.25);
    expect(used.form.controls['customerShare'].disabled).toBe(true);

    used.submit();

    expect(lists.update).toHaveBeenCalledWith(
      'incentiveSchemes',
      9,
      expect.objectContaining({ percent: 50, rateAboveThreshold: 1.25, kind: 'InvoiceDiscount' }),
    );
  });

  it('refuses a code with spaces or punctuation', () => {
    const dialog = setup({ config: REFERENCE_LISTS.extraTypes });
    dialog.form.patchValue({ code: 'two words', label: 'Two' });

    dialog.submit();

    expect(dialog.form.controls['code'].invalid).toBe(true);
    expect(lists.create).not.toHaveBeenCalled();
  });
});
