import { Client } from '../core/models/client.model';
import {
  ExtraType,
  IncentiveScheme,
  Product,
  ServiceItem,
  VatOptionLookup,
} from '../core/models/lookup.model';

// Whole API rows for specs: every field the API sends, `null` where a real row may have nothing, so a
// spec names only what it is about.

export const aClient = (values: Partial<Client> = {}): Client => ({
  id: 1,
  code: 'CP0001',
  fullName: 'Mario Rossi',
  address: null,
  city: null,
  phone: null,
  mobile: null,
  email: null,
  taxCode: null,
  shippingAddress: null,
  shippingCity: null,
  sourceId: null,
  sourceDescription: null,
  referredByClientId: null,
  ...values,
});

export const aProduct = (values: Partial<Product> = {}): Product => ({
  id: 1,
  priceListId: 1,
  brand: 'Daikin',
  model: 'M1',
  category: null,
  ean: null,
  maxBtu: null,
  power: null,
  price: 1000,
  hydronicPrice: null,
  isHydronic: false,
  priceNotPrepared: null,
  pricePrepared: null,
  refrigerantGas: 'R32',
  wifi: false,
  active: true,
  stock: 0,
  discountTiers: [],
  ...values,
});

export const aServiceItem = (values: Partial<ServiceItem> = {}): ServiceItem => ({
  id: 1,
  code: null,
  name: 'Wall bracket',
  description: null,
  price: 40,
  productTypeId: null,
  active: true,
  ...values,
});

export const anExtraType = (values: Partial<ExtraType> = {}): ExtraType => ({
  id: 1,
  code: 'WIRING',
  label: 'Wiring',
  description: null,
  defaultPrice: 20,
  quantityBased: true,
  excludedFromVat: false,
  sortOrder: 1,
  active: true,
  ...values,
});

export const aVatOption = (values: Partial<VatOptionLookup> = {}): VatOptionLookup => ({
  code: 'Exempt',
  label: 'Exempt',
  color: null,
  sortOrder: 1,
  blendShape: 'None',
  machinesMultiplier: 1,
  installationMultiplier: 1,
  pdfLabel: '',
  active: true,
  ...values,
});

export const anIncentiveScheme = (values: Partial<IncentiveScheme> = {}): IncentiveScheme => ({
  id: 1,
  code: 'DEDUCTION',
  label: 'Deduction',
  description: null,
  kind: 'QuoteAmount',
  defaultAmount: null,
  percent: null,
  addToPrice: false,
  chargeBeforeVat: false,
  includeInInvoiceDiscountBasis: false,
  requiresVat: false,
  requiresConfirmation: false,
  threshold: null,
  rateBelowThreshold: null,
  rateAboveThreshold: null,
  roundingStep: null,
  sortOrder: 0,
  active: true,
  ...values,
});
