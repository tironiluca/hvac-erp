import { ProductAdmin } from '../../../core/models/catalogue.model';
import { REFERENCE_LISTS, referenceBody, visibleFields } from './reference-lists';
import { sortFields } from '../../../shared/data-table/data-table.model';

describe('reference lists', () => {
  it('sends trimmed text, numbers as numbers and empty values as null', () => {
    const body = referenceBody(REFERENCE_LISTS.installers, {
      name: '  Marco  ',
      crew: '3',
      department: '   ',
      mobile: '',
      email: null,
      fGasCertificateNumber: ' P-1 ',
      fGasCertificateExpiresOn: new Date(2030, 5, 30),
      storeId: 5,
      active: false,
    });

    expect(body).toEqual({
      name: 'Marco',
      crew: 3,
      department: null,
      mobile: null,
      email: null,
      fGasCertificateNumber: 'P-1',
      fGasCertificateExpiresOn: '2030-06-30T00:00:00',
      storeId: 5,
      active: false,
    });
  });

  it('drops the expiry of a certificate taken away', () => {
    const body = referenceBody(REFERENCE_LISTS.installers, {
      name: 'Marco',
      fGasCertificateNumber: ' ',
      fGasCertificateExpiresOn: new Date(2030, 5, 30),
    });
    expect(body).toMatchObject({ fGasCertificateNumber: null, fGasCertificateExpiresOn: null });
  });

  it('keeps an entry active unless told otherwise', () => {
    expect(referenceBody(REFERENCE_LISTS.clientSources, { description: 'Web' })).toEqual({
      description: 'Web',
      active: true,
    });
  });

  it('sends a code in capitals, flags as flags and amounts as numbers', () => {
    const body = referenceBody(REFERENCE_LISTS.extraTypes, {
      code: ' wiring_2 ',
      label: 'Wiring',
      defaultPrice: '12.5',
      installationHours: '0.5',
      sortOrder: 3,
      quantityBased: true,
      excludedFromVat: null,
      description: '',
      active: true,
    });

    expect(body).toEqual({
      code: 'WIRING_2',
      label: 'Wiring',
      defaultPrice: 12.5,
      installationHours: 0.5,
      sortOrder: 3,
      quantityBased: true,
      excludedFromVat: false,
      description: null,
      active: true,
    });
  });

  it('sends a price list without active, its ladder in order without blank steps', () => {
    const body = referenceBody(REFERENCE_LISTS.priceLists, {
      description: 'Retail',
      vat: 22,
      markup: '30',
      initialDiscount: 0,
      transportFee: 0,
      wasteDisposalFee: 0,
      depositFee: 0,
      coversExternalCode: false,
      discountTiers: [10, '', 5],
    });

    expect(body['discountTiers']).toEqual([10, 5]);
    expect(body['markup']).toBe(30);
    expect('active' in body).toBe(false);
  });

  it('sends every field of a product, its empty prices and figures as null', () => {
    const body = referenceBody(REFERENCE_LISTS.products, {
      brand: ' Daikin ',
      model: 'RXF35',
      category: 'Outdoor',
      priceListId: 2,
      price: '900.5',
      pricePrepared: '',
      extraPrice: 0,
      isHydronic: false,
      refrigerantGas: 'R32',
      wifi: true,
      stock: '4',
      active: true,
    });

    // The fields of `UpsertProductRequest`, which `ProductAdminDto` has too (beside what the API works out).
    const fields: Record<keyof Omit<ProductAdmin, 'id' | 'priceList' | 'hasPhoto'>, true> = {
      brand: true,
      model: true,
      category: true,
      ean: true,
      priceListId: true,
      price: true,
      extraPrice: true,
      pricePrepared: true,
      priceNotPrepared: true,
      isHydronic: true,
      hydronicPrice: true,
      maxBtu: true,
      power: true,
      refrigerantGas: true,
      maxLiters: true,
      coolingClass: true,
      heatingClass: true,
      noiseLevel: true,
      dimensions: true,
      color: true,
      wifi: true,
      filters: true,
      accessories: true,
      stock: true,
      location: true,
      stockNotes: true,
      coverCode: true,
      refWarranty: true,
      active: true,
    };
    expect(Object.keys(body).sort()).toEqual(Object.keys(fields).sort());
    expect(body).toMatchObject({
      brand: 'Daikin',
      priceListId: 2,
      price: 900.5,
      pricePrepared: null,
      hydronicPrice: null,
      stock: 4,
      wifi: true,
      accessories: null,
    });
  });

  it('shows and sends only the parameters of an incentive scheme’s calculation', () => {
    const config = REFERENCE_LISTS.incentiveSchemes;
    const values = {
      kind: 'InvoiceDiscount',
      code: 'discount',
      label: 'Discount',
      sortOrder: 1,
      percent: 8,
      defaultAmount: 100,
      addToPrice: true,
      chargeBeforeVat: true,
      customerShare: '50',
      threshold: 2000,
      rateBelowThreshold: 1.3,
      rateAboveThreshold: 1.2,
      roundingStep: 50,
      requiresVat: true,
      pdfInvoiceDiscountNote: 'Left over',
    };

    const discount = referenceBody(config, values);
    expect(discount).toMatchObject({
      percent: 50,
      threshold: 2000,
      requiresVat: true,
      defaultAmount: null,
      addToPrice: false,
      chargeBeforeVat: false,
      pdfInvoiceDiscountNote: null,
    });
    expect('customerShare' in discount).toBe(false);

    const amount = referenceBody(config, { ...values, kind: 'QuoteAmount' });
    expect(amount).toMatchObject({
      percent: 8,
      defaultAmount: 100,
      chargeBeforeVat: true,
      threshold: null,
      roundingStep: null,
      requiresVat: false,
    });

    const keys = (more: object) =>
      visibleFields(config, { ...values, kind: 'QuoteAmount', ...more }).map((f) => f.key);
    expect(keys({})).toContain('chargeBeforeVat');
    expect(keys({ addToPrice: false })).not.toContain('chargeBeforeVat');
    expect(keys({})).not.toContain('threshold');
  });

  it('sorts only by the fields the API allows', () => {
    // ReferenceListService's and CatalogueService's ListSort keys; another one answers 400.
    const sorts = (kind: keyof typeof REFERENCE_LISTS) =>
      sortFields(REFERENCE_LISTS[kind].columns, REFERENCE_LISTS[kind].summary).sort();
    expect(sorts('installers')).toEqual(['crew', 'department', 'name', 'store']);
    expect(sorts('operators')).toEqual(['code', 'name']);
    expect(sorts('clientSources')).toEqual(['description']);
    expect(sorts('products')).toEqual(['brand', 'model', 'price', 'stock']);
    expect(sorts('productTypes')).toEqual(['name']);
    expect(sorts('serviceItems')).toEqual(['code', 'name', 'price']);
    expect(sorts('extraTypes')).toEqual(['code', 'defaultPrice', 'label', 'sortOrder']);
    expect(sorts('incentiveSchemes')).toEqual(['code', 'kind', 'label', 'sortOrder']);
    expect(sorts('priceLists')).toEqual(['description']);
  });

  it('opens each list on a sort the API allows', () => {
    for (const config of Object.values(REFERENCE_LISTS)) {
      const sort = config.sort.replace(/:desc$/, '');
      expect(sortFields(config.columns, config.summary)).toContain(sort);
    }
  });
});
