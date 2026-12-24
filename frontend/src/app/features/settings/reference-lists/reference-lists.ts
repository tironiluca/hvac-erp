import { formatDate, formatNumber } from '@angular/common';
import { inject, Injectable } from '@angular/core';
import { map, Observable } from 'rxjs';
import {
  ClientSource,
  ExtraType,
  IncentiveKind,
  Installer,
  MAX_CREW,
  Operator,
  ProductCategory,
  ServiceItem,
} from '../../../core/models/lookup.model';
import {
  IncentiveSchemeAdmin,
  PriceListAdmin,
  ProductAdmin,
  ProductTypeAdmin,
} from '../../../core/models/catalogue.model';
import { LookupsService } from '../../../core/services/lookups.service';
import { TenantAdminService } from '../../../core/services/tenant-admin.service';
import { ListEntry, ReferenceListKind } from '../../../core/services/reference-lists.service';
import { joinDetails } from '../../../core/layout/compact-layout';
import { toLocalDateTimeIso } from '../../../core/utils/date.util';
import { DataTableColumn, DataTableSummary } from '../../../shared/data-table/data-table.model';

/** An amount as the `number: '1.2-2'` pipe of the tables writes it (the app's default locale), in euro. */
export const amount = (value: number) => `${formatNumber(value, 'en-US', '1.2-2')} €`;

/** Where the options of a select field or filter come from. */
export type ReferenceOptions = 'productTypes' | 'priceLists' | 'stores';

/** One choice of a select field or filter. */
export interface ReferenceOption {
  id: number;
  name: string;
  /** False when it is no longer in use: a form offers it only to the entry that has it. */
  active?: boolean;
}

/** Loads the options of the select fields and filters. */
@Injectable({ providedIn: 'root' })
export class ReferenceOptionsLoader {
  private readonly lookups = inject(LookupsService);
  private readonly admin = inject(TenantAdminService);

  load(source: ReferenceOptions): Observable<ReferenceOption[]> {
    switch (source) {
      case 'productTypes':
        return this.lookups.getProductTypes();
      case 'priceLists':
        return this.lookups
          .getProductPriceLists()
          .pipe(map((lists) => lists.map(({ id, description }) => ({ id, name: description }))));
      case 'stores':
        return this.admin
          .getStores()
          .pipe(
            map((stores) => stores.map((s) => ({ id: s.id, name: s.name, active: s.isActive }))),
          );
    }
  }
}

/** Whether a company has several stores to tell apart: with one, no list or form mentions it. */
export const severalStores = (options: readonly ReferenceOption[] | undefined): boolean =>
  (options?.length ?? 0) > 1;

/** The raw values of an entry's form, by field key. */
export type ReferenceValues = Record<string, unknown>;

/**
 * One field of an entry's form; its label is `referenceLists.fields.<key>`. `tiers` is a list of
 * percentages (a discount ladder); `date` a calendar day; `choice` picks one of `choices`, a fixed set of codes labelled
 * `referenceLists.choices.<key>.<code>`.
 */
export interface ReferenceField {
  key: string;
  type: 'text' | 'email' | 'int' | 'decimal' | 'bool' | 'date' | 'select' | 'choice' | 'tiers';
  /** The entry's property, when it is not `key`: two fields can read one that means two things. */
  property?: string;
  /** Whether the field applies to the values entered so far; one that does not is hidden and sent empty. */
  visible?: (values: ReferenceValues) => boolean;
  required?: boolean;
  maxLength?: number;
  min?: number;
  max?: number;
  /** The most decimals a `decimal` takes. */
  decimals?: number;
  /** Text the value must match (codes). */
  pattern?: RegExp;
  /** Set when the entry is added, read-only after (codes): always, or for the entries it says. */
  fixedOnEdit?: boolean | ((entry: ListEntry) => boolean);
  /** Why it is read-only, as a key under `referenceLists` (default `fixedHint`). */
  fixedHint?: string;
  /** Sent in capitals. */
  upper?: boolean;
  /** The value of a new entry. */
  initial?: string | number | boolean | null;
  /** Shown after the value: `%`, `€` or a unit. */
  suffix?: '%' | '€' | 'BTU/h' | 'kW' | 'l' | 'h';
  /** A line under the field on what it does, as a key under `referenceLists`. */
  hint?: string;
  /** Opens a titled part of a long form, as a key under `referenceLists.parts`. */
  part?: string;
  /** The options of a `select`; one of the company's `stores` shows only when it has several. */
  options?: ReferenceOptions;
  /** What choosing none means, as a key under `referenceLists` (default `none`). */
  noneLabel?: string;
  /** The codes of a `choice`. */
  choices?: readonly string[];
  /** Takes the whole row of the form. */
  wide?: boolean;
}

/** A filter of a list beside the status one: one of a fixed set of codes, or an entry of another list. */
export type ReferenceFilter = { key: string } & (
  | { choices: readonly string[]; options?: undefined }
  | { options: ReferenceOptions; choices?: undefined }
);

/** What one list shows and edits. Texts are under `referenceLists.<kind>`. */
export interface ReferenceListConfig<T extends ListEntry = ListEntry> {
  kind: ReferenceListKind;
  /** The default order (`field` or `field:desc`). */
  sort: string;
  columns: DataTableColumn<T>[];
  /** Columns shown as amounts (`1.234,50 €`). */
  amounts?: string[];
  /** Columns holding one of a field's `choices`, shown by its label. */
  choices?: string[];
  summary: DataTableSummary<T>;
  fields: ReferenceField[];
  /** The list's filters beside the status one, labelled `referenceLists.fields.<key>`. */
  filters?: readonly ReferenceFilter[];
  /** Whether an entry has a photo (products). */
  photo?: boolean;
  /** Whether an entry's past prices are kept (products). */
  priceHistory?: boolean;
  /** The key of the field a worked example goes before, recomputed as the form changes (incentive schemes). */
  exampleBefore?: string;
  /** Whether entries are retired (`active`) rather than only deleted: a status filter, column and toggle. */
  retire: boolean;
  /** The entry's name in messages and the delete prompt. */
  name: (entry: T) => string;
  /**
   * Why an entry can be neither retired nor deleted, as a key under `referenceLists`; null when it can.
   */
  locked?: (entry: T) => string | null;
}

/** Limits the API enforces (`ReferenceListService`). */
export const MAX_CERTIFICATE = 50;

const STATUS: DataTableColumn<ListEntry> = {
  key: 'active',
  header: 'admin.status',
  exportValue: (e, t) => t(e.active ? 'admin.active' : 'referenceLists.retired'),
};
const STATUS_COMPACT: DataTableColumn<ListEntry> = {
  key: 'activeCompact',
  header: 'admin.status',
  layout: 'compact',
  align: 'end',
};

/** The column naming the store an entry is for, shown only when the company has several. */
export const STORE_COLUMN = 'store';

const INSTALLERS: ReferenceListConfig<Installer> = {
  kind: 'installers',
  sort: 'name',
  columns: [
    { key: 'name', header: 'referenceLists.fields.name', sort: 'name', value: (i) => i.name },
    {
      key: 'crew',
      header: 'referenceLists.fields.crew',
      sort: 'crew',
      value: (i) => i.crew,
      align: 'end',
    },
    {
      key: 'department',
      header: 'referenceLists.fields.department',
      sort: 'department',
      value: (i) => i.department,
    },
    {
      key: STORE_COLUMN,
      header: 'referenceLists.fields.storeId',
      sort: 'store',
      exportValue: (i, t) => i.storeName ?? t('referenceLists.everyStore'),
    },
    { key: 'mobile', header: 'referenceLists.fields.mobile', value: (i) => i.mobile },
    { key: 'email', header: 'referenceLists.fields.email', value: (i) => i.email },
    {
      key: 'fGasCertificate',
      header: 'referenceLists.fields.fGasCertificateNumber',
      exportValue: (i) =>
        joinDetails(
          i.fGasCertificateNumber,
          i.fGasCertificateExpiresOn &&
            formatDate(i.fGasCertificateExpiresOn.slice(0, 10), 'dd/MM/yyyy', 'en'),
        ),
    },
    STATUS,
    STATUS_COMPACT,
  ],
  summary: {
    header: 'referenceLists.fields.name',
    sort: 'name',
    primary: (i) => i.name,
    secondary: (i) =>
      joinDetails(i.crew ? `#${i.crew}` : null, i.department, i.storeName, i.mobile),
  },
  fields: [
    { key: 'name', type: 'text', required: true, maxLength: 100, wide: true },
    { key: 'crew', type: 'int', min: 1, max: MAX_CREW },
    { key: 'department', type: 'text', maxLength: 100 },
    {
      key: 'storeId',
      type: 'select',
      options: 'stores',
      noneLabel: 'everyStore',
      hint: 'storeHint',
      wide: true,
    },
    { key: 'mobile', type: 'text', maxLength: 30 },
    { key: 'email', type: 'email', maxLength: 150 },
    {
      key: 'fGasCertificateNumber',
      type: 'text',
      maxLength: MAX_CERTIFICATE,
      part: 'fGasCertificate',
      hint: 'certificateHint',
    },
    {
      key: 'fGasCertificateExpiresOn',
      type: 'date',
      visible: (v) => String(v['fGasCertificateNumber'] ?? '').trim() !== '',
    },
  ],
  filters: [{ key: 'storeId', options: 'stores' }],
  retire: true,
  name: (i) => i.name,
};

const OPERATORS: ReferenceListConfig<Operator> = {
  kind: 'operators',
  sort: 'name',
  columns: [
    { key: 'code', header: 'referenceLists.fields.code', sort: 'code', value: (o) => o.code },
    { key: 'name', header: 'referenceLists.fields.name', sort: 'name', value: (o) => o.name },
    {
      key: 'extension',
      header: 'referenceLists.fields.extension',
      value: (o) => o.extension,
      align: 'end',
    },
    { key: 'email', header: 'referenceLists.fields.email', value: (o) => o.email },
    STATUS,
    STATUS_COMPACT,
  ],
  summary: {
    header: 'referenceLists.fields.name',
    sort: 'name',
    primary: (o) => o.name,
    secondary: (o) => joinDetails(o.code, o.email),
  },
  fields: [
    { key: 'code', type: 'text', required: true, maxLength: 50 },
    { key: 'name', type: 'text', required: true, maxLength: 100 },
    { key: 'extension', type: 'int', min: 0 },
    { key: 'email', type: 'email', maxLength: 150 },
  ],
  retire: true,
  name: (o) => o.name,
};

const CLIENT_SOURCES: ReferenceListConfig<ClientSource> = {
  kind: 'clientSources',
  sort: 'description',
  columns: [
    {
      key: 'description',
      header: 'referenceLists.fields.description',
      sort: 'description',
      value: (s) => s.description,
    },
    STATUS,
    STATUS_COMPACT,
  ],
  summary: {
    header: 'referenceLists.fields.description',
    sort: 'description',
    primary: (s) => s.description,
  },
  fields: [{ key: 'description', type: 'text', required: true, maxLength: 150, wide: true }],
  retire: true,
  name: (s) => s.description,
};

const PRODUCT_CATEGORIES: readonly ProductCategory[] = ['Outdoor', 'Indoor'];

const PRODUCTS: ReferenceListConfig<ProductAdmin> = {
  kind: 'products',
  sort: 'brand',
  columns: [
    { key: 'brand', header: 'referenceLists.fields.brand', sort: 'brand', value: (p) => p.brand },
    { key: 'model', header: 'referenceLists.fields.model', sort: 'model', value: (p) => p.model },
    {
      key: 'category',
      header: 'referenceLists.fields.category',
      exportValue: (p, t) => (p.category ? t(`referenceLists.choices.category.${p.category}`) : ''),
    },
    {
      key: 'priceList',
      header: 'referenceLists.fields.priceListId',
      value: (p) => p.priceList,
    },
    {
      key: 'refrigerantGas',
      header: 'referenceLists.fields.refrigerantGas',
      value: (p) => p.refrigerantGas,
    },
    {
      key: 'price',
      header: 'referenceLists.fields.price',
      sort: 'price',
      align: 'end',
      exportValue: (p) => p.price,
    },
    {
      key: 'stock',
      header: 'referenceLists.fields.stock',
      sort: 'stock',
      value: (p) => p.stock,
      align: 'end',
    },
    STATUS,
    STATUS_COMPACT,
  ],
  amounts: ['price'],
  choices: ['category'],
  filters: [
    { key: 'category', choices: PRODUCT_CATEGORIES },
    { key: 'priceListId', options: 'priceLists' },
  ],
  summary: {
    header: 'referenceLists.fields.brand',
    sort: 'brand',
    primary: (p) => `${p.brand} ${p.model}`,
    secondary: (p) => joinDetails(p.priceList, amount(p.price)),
  },
  fields: [
    { key: 'brand', type: 'text', required: true, maxLength: 100 },
    { key: 'model', type: 'text', required: true, maxLength: 100 },
    { key: 'category', type: 'choice', choices: PRODUCT_CATEGORIES, required: true },
    { key: 'ean', type: 'text', maxLength: 13, hint: 'eanHint' },
    {
      key: 'priceListId',
      type: 'select',
      options: 'priceLists',
      required: true,
      wide: true,
      part: 'prices',
    },
    {
      key: 'price',
      type: 'decimal',
      required: true,
      min: 0,
      decimals: 2,
      suffix: '€',
      hint: 'priceHint',
    },
    {
      key: 'extraPrice',
      type: 'decimal',
      required: true,
      min: 0,
      decimals: 2,
      suffix: '€',
      initial: 0,
    },
    { key: 'pricePrepared', type: 'decimal', min: 0, decimals: 2, suffix: '€' },
    { key: 'priceNotPrepared', type: 'decimal', min: 0, decimals: 2, suffix: '€' },
    { key: 'isHydronic', type: 'bool', initial: false },
    {
      key: 'hydronicPrice',
      type: 'decimal',
      min: 0,
      decimals: 2,
      suffix: '€',
      hint: 'hydronicHint',
    },
    { key: 'maxBtu', type: 'decimal', min: 0, decimals: 2, suffix: 'BTU/h', part: 'technical' },
    { key: 'power', type: 'decimal', min: 0, decimals: 2, suffix: 'kW' },
    { key: 'refrigerantGas', type: 'text', maxLength: 20, hint: 'gasHint' },
    { key: 'maxLiters', type: 'decimal', min: 0, decimals: 2, suffix: 'l' },
    { key: 'coolingClass', type: 'text', maxLength: 100 },
    { key: 'heatingClass', type: 'text', maxLength: 100 },
    { key: 'noiseLevel', type: 'text', maxLength: 100 },
    { key: 'dimensions', type: 'text', maxLength: 100 },
    { key: 'color', type: 'text', maxLength: 100 },
    { key: 'wifi', type: 'bool', initial: false },
    { key: 'filters', type: 'text', maxLength: 500, wide: true },
    { key: 'accessories', type: 'text', maxLength: 500, wide: true },
    { key: 'stock', type: 'int', required: true, min: 0, initial: 0, part: 'warehouse' },
    { key: 'location', type: 'text', maxLength: 100 },
    { key: 'stockNotes', type: 'text', maxLength: 500, wide: true },
    { key: 'coverCode', type: 'text', maxLength: 100 },
    { key: 'refWarranty', type: 'text', maxLength: 500 },
  ],
  photo: true,
  priceHistory: true,
  retire: true,
  name: (p) => `${p.brand} ${p.model}`,
};

const PRODUCT_TYPES: ReferenceListConfig<ProductTypeAdmin> = {
  kind: 'productTypes',
  sort: 'name',
  columns: [
    { key: 'name', header: 'referenceLists.fields.name', sort: 'name', value: (t) => t.name },
    {
      key: 'description',
      header: 'referenceLists.fields.description',
      value: (t) => t.description,
    },
    {
      key: 'serviceItems',
      header: 'referenceLists.fields.serviceItemCount',
      value: (t) => t.serviceItems,
      align: 'end',
    },
  ],
  summary: {
    header: 'referenceLists.fields.name',
    sort: 'name',
    primary: (t) => t.name,
    secondary: (t) => t.description,
  },
  fields: [
    { key: 'name', type: 'text', required: true, maxLength: 100, wide: true },
    { key: 'description', type: 'text', maxLength: 500, wide: true },
  ],
  retire: false,
  name: (t) => t.name,
};

const SERVICE_ITEMS: ReferenceListConfig<ServiceItem> = {
  kind: 'serviceItems',
  sort: 'name',
  columns: [
    { key: 'name', header: 'referenceLists.fields.name', sort: 'name', value: (s) => s.name },
    { key: 'code', header: 'referenceLists.fields.code', sort: 'code', value: (s) => s.code },
    {
      key: 'price',
      header: 'referenceLists.fields.price',
      sort: 'price',
      align: 'end',
      exportValue: (s) => s.price,
    },
    STATUS,
    STATUS_COMPACT,
  ],
  amounts: ['price'],
  summary: {
    header: 'referenceLists.fields.name',
    sort: 'name',
    primary: (s) => s.name,
    secondary: (s) => joinDetails(s.code, amount(s.price)),
  },
  fields: [
    { key: 'name', type: 'text', required: true, maxLength: 150, wide: true },
    { key: 'price', type: 'decimal', required: true, min: 0, suffix: '€', initial: 0 },
    { key: 'productTypeId', type: 'select', options: 'productTypes' },
    { key: 'description', type: 'text', maxLength: 500, wide: true },
  ],
  retire: true,
  name: (s) => s.name,
  // The quote pricing reads these rows by code (`InstallationCostItems`).
  locked: (s) => (s.code ? 'engineRow' : null),
};

const CODE = /^[A-Za-z0-9_]+$/;

const EXTRA_TYPES: ReferenceListConfig<ExtraType> = {
  kind: 'extraTypes',
  sort: 'sortOrder',
  columns: [
    {
      key: 'sortOrder',
      header: 'referenceLists.fields.sortOrder',
      sort: 'sortOrder',
      value: (e) => e.sortOrder,
      align: 'end',
    },
    { key: 'label', header: 'referenceLists.fields.label', sort: 'label', value: (e) => e.label },
    { key: 'code', header: 'referenceLists.fields.code', sort: 'code', value: (e) => e.code },
    {
      key: 'defaultPrice',
      header: 'referenceLists.fields.defaultPrice',
      sort: 'defaultPrice',
      exportValue: (e) => e.defaultPrice,
      align: 'end',
    },
    STATUS,
    STATUS_COMPACT,
  ],
  amounts: ['defaultPrice'],
  summary: {
    header: 'referenceLists.fields.label',
    sort: 'label',
    primary: (e) => e.label,
    secondary: (e) => joinDetails(e.code, amount(e.defaultPrice)),
  },
  fields: [
    {
      key: 'code',
      type: 'text',
      required: true,
      maxLength: 50,
      pattern: CODE,
      fixedOnEdit: true,
      upper: true,
    },
    { key: 'label', type: 'text', required: true, maxLength: 150 },
    { key: 'defaultPrice', type: 'decimal', required: true, min: 0, suffix: '€', initial: 0 },
    {
      key: 'installationHours',
      type: 'decimal',
      required: true,
      min: 0,
      max: 100,
      decimals: 2,
      suffix: 'h',
      initial: 0,
      hint: 'installationHoursHint',
    },
    { key: 'sortOrder', type: 'int', required: true, min: 0, initial: 0 },
    { key: 'quantityBased', type: 'bool', initial: false },
    { key: 'excludedFromVat', type: 'bool', initial: false },
    { key: 'description', type: 'text', maxLength: 500, wide: true },
  ],
  retire: true,
  name: (e) => e.label,
};

const percent = (value: number) => `${value}%`;

const INCENTIVE_KINDS: readonly IncentiveKind[] = ['QuoteAmount', 'InvoiceDiscount'];
const isKind = (kind: IncentiveKind) => (values: ReferenceValues) => values['kind'] === kind;
const isQuoteAmount = isKind('QuoteAmount');
const isInvoiceDiscount = isKind('InvoiceDiscount');
/** The least a figure that must be above zero can be, at two decimals. */
const ABOVE_ZERO = 0.01;

const INCENTIVE_SCHEMES: ReferenceListConfig<IncentiveSchemeAdmin> = {
  kind: 'incentiveSchemes',
  sort: 'sortOrder',
  columns: [
    {
      key: 'sortOrder',
      header: 'referenceLists.fields.sortOrder',
      sort: 'sortOrder',
      value: (s) => s.sortOrder,
      align: 'end',
    },
    { key: 'label', header: 'referenceLists.fields.label', sort: 'label', value: (s) => s.label },
    { key: 'code', header: 'referenceLists.fields.code', sort: 'code', value: (s) => s.code },
    {
      key: 'kind',
      header: 'referenceLists.fields.kind',
      sort: 'kind',
      exportValue: (s, t) => t(`referenceLists.choices.kind.${s.kind}`),
    },
    {
      key: 'quotes',
      header: 'referenceLists.fields.quoteCount',
      value: (s) => s.quotes,
      align: 'end',
    },
    STATUS,
    STATUS_COMPACT,
  ],
  choices: ['kind'],
  summary: {
    header: 'referenceLists.fields.label',
    sort: 'label',
    primary: (s) => s.label,
    secondary: (s) =>
      joinDetails(
        s.code,
        s.percent != null
          ? percent(s.percent)
          : s.defaultAmount != null
            ? amount(s.defaultAmount)
            : null,
      ),
  },
  fields: [
    {
      key: 'kind',
      type: 'choice',
      choices: INCENTIVE_KINDS,
      required: true,
      initial: 'QuoteAmount',
      fixedOnEdit: true,
      wide: true,
    },
    {
      key: 'code',
      type: 'text',
      required: true,
      maxLength: 50,
      pattern: CODE,
      fixedOnEdit: true,
      upper: true,
    },
    { key: 'label', type: 'text', required: true, maxLength: 150 },
    // What `QuotePricingService` reads for a quote amount…
    {
      key: 'defaultAmount',
      type: 'decimal',
      min: 0,
      decimals: 2,
      suffix: '€',
      visible: isQuoteAmount,
    },
    {
      key: 'percent',
      type: 'decimal',
      min: 0,
      max: 100,
      decimals: 2,
      suffix: '%',
      visible: isQuoteAmount,
    },
    { key: 'addToPrice', type: 'bool', initial: false, visible: isQuoteAmount },
    {
      key: 'chargeBeforeVat',
      type: 'bool',
      initial: false,
      visible: (values) => isQuoteAmount(values) && values['addToPrice'] === true,
    },
    {
      key: 'includeInInvoiceDiscountBasis',
      type: 'bool',
      initial: false,
      visible: isQuoteAmount,
      wide: true,
    },
    // …and for an invoice discount, whose `percent` is what the customer pays.
    {
      key: 'threshold',
      type: 'decimal',
      required: true,
      min: 0,
      decimals: 2,
      suffix: '€',
      visible: isInvoiceDiscount,
    },
    {
      key: 'roundingStep',
      type: 'decimal',
      required: true,
      min: ABOVE_ZERO,
      decimals: 2,
      suffix: '€',
      visible: isInvoiceDiscount,
    },
    {
      key: 'rateBelowThreshold',
      type: 'decimal',
      required: true,
      min: ABOVE_ZERO,
      decimals: 2,
      visible: isInvoiceDiscount,
    },
    {
      key: 'rateAboveThreshold',
      type: 'decimal',
      required: true,
      min: ABOVE_ZERO,
      decimals: 2,
      visible: isInvoiceDiscount,
    },
    {
      key: 'customerShare',
      property: 'percent',
      type: 'decimal',
      required: true,
      min: ABOVE_ZERO,
      max: 100,
      decimals: 2,
      suffix: '%',
      visible: isInvoiceDiscount,
      // Saved quotes read the share from the scheme (`QuoteMappingExtensions.CustomerAmount`).
      fixedOnEdit: (entry) => (entry as IncentiveSchemeAdmin).quotes > 0,
      fixedHint: 'shareHint',
    },
    { key: 'sortOrder', type: 'int', required: true, min: 0, initial: 0 },
    { key: 'requiresVat', type: 'bool', initial: false, visible: isInvoiceDiscount },
    { key: 'requiresConfirmation', type: 'bool', initial: false, visible: isInvoiceDiscount },
    { key: 'description', type: 'text', maxLength: 500, wide: true },
    { key: 'pdfLabel', type: 'text', maxLength: 200, wide: true },
    {
      key: 'pdfInvoiceDiscountNote',
      type: 'text',
      maxLength: 200,
      wide: true,
      visible: isQuoteAmount,
    },
  ],
  exampleBefore: 'description',
  retire: true,
  name: (s) => s.label,
};

const PRICE_LISTS: ReferenceListConfig<PriceListAdmin> = {
  kind: 'priceLists',
  sort: 'description',
  columns: [
    {
      key: 'description',
      header: 'referenceLists.fields.description',
      sort: 'description',
      value: (p) => p.description,
    },
    { key: 'vat', header: 'referenceLists.fields.vat', value: (p) => percent(p.vat), align: 'end' },
    {
      key: 'markup',
      header: 'referenceLists.fields.markup',
      value: (p) => percent(p.markup),
      align: 'end',
    },
    {
      key: 'discountTiers',
      header: 'referenceLists.fields.discountTiers',
      value: (p) => p.discountTiers.map(percent).join(' + '),
    },
    {
      key: 'products',
      header: 'referenceLists.fields.productCount',
      value: (p) => p.products,
      align: 'end',
    },
  ],
  summary: {
    header: 'referenceLists.fields.description',
    sort: 'description',
    primary: (p) => p.description,
    secondary: (p) => joinDetails(percent(p.vat), p.discountTiers.map(percent).join(' + ')),
  },
  fields: [
    { key: 'description', type: 'text', required: true, maxLength: 200, wide: true },
    { key: 'vat', type: 'decimal', required: true, min: 0, max: 100, suffix: '%', initial: 22 },
    { key: 'markup', type: 'decimal', required: true, min: 0, suffix: '%', initial: 0 },
    {
      key: 'initialDiscount',
      type: 'decimal',
      required: true,
      min: 0,
      max: 100,
      suffix: '%',
      initial: 0,
    },
    { key: 'transportFee', type: 'decimal', required: true, min: 0, suffix: '€', initial: 0 },
    { key: 'wasteDisposalFee', type: 'decimal', required: true, min: 0, suffix: '€', initial: 0 },
    { key: 'depositFee', type: 'decimal', required: true, min: 0, suffix: '€', initial: 0 },
    { key: 'coversExternalCode', type: 'bool', initial: false },
    { key: 'discountTiers', type: 'tiers', min: 0, max: 100, wide: true },
  ],
  retire: false,
  name: (p) => p.description,
};

/** The most rungs a discount ladder takes (`CatalogueService.MaxDiscountTiers`). */
export const MAX_DISCOUNT_TIERS = 10;

export const REFERENCE_LISTS: Record<ReferenceListKind, ReferenceListConfig> = {
  installers: INSTALLERS as unknown as ReferenceListConfig,
  operators: OPERATORS as unknown as ReferenceListConfig,
  clientSources: CLIENT_SOURCES as unknown as ReferenceListConfig,
  products: PRODUCTS as unknown as ReferenceListConfig,
  productTypes: PRODUCT_TYPES as unknown as ReferenceListConfig,
  serviceItems: SERVICE_ITEMS as unknown as ReferenceListConfig,
  extraTypes: EXTRA_TYPES as unknown as ReferenceListConfig,
  incentiveSchemes: INCENTIVE_SCHEMES as unknown as ReferenceListConfig,
  priceLists: PRICE_LISTS as unknown as ReferenceListConfig,
};

type BodyValue = string | number | boolean | number[] | null;

const isBlank = (raw: unknown) => raw === null || raw === undefined || raw === '';

/** The fields that apply to the values entered so far. */
export function visibleFields(
  config: Pick<ReferenceListConfig, 'fields'>,
  values: ReferenceValues,
): ReferenceField[] {
  return config.fields.filter((field) => field.visible?.(values) ?? true);
}

/**
 * The request body of a form's values: text trimmed (empty → null, codes in capitals), numbers as
 * numbers (empty → null), flags as flags, a ladder as its percentages in order, and `active` for a
 * list whose entries are retired. A field that does not apply is sent empty (null, or false).
 */
export function referenceBody(
  config: Pick<ReferenceListConfig, 'fields' | 'retire'>,
  values: ReferenceValues,
): Record<string, BodyValue> {
  const body: Record<string, BodyValue> = {};
  if (config.retire) {
    body['active'] = values['active'] !== false;
  }
  const visible = new Set(visibleFields(config, values));
  for (const field of config.fields) {
    const property = field.property ?? field.key;
    if (!visible.has(field)) {
      // A field that does apply may already have set the same property.
      body[property] ??= field.type === 'bool' ? false : null;
      continue;
    }
    const raw = values[field.key];
    switch (field.type) {
      case 'int':
      case 'decimal':
      case 'select':
        body[property] = isBlank(raw) ? null : Number(raw);
        break;
      case 'bool':
        body[property] = raw === true;
        break;
      case 'tiers':
        body[property] = ((raw as unknown[] | null) ?? []).filter((v) => !isBlank(v)).map(Number);
        break;
      case 'date':
        body[property] = raw instanceof Date ? toLocalDateTimeIso(raw) : null;
        break;
      default: {
        const text = typeof raw === 'string' ? raw.trim() : '';
        body[property] = text === '' ? null : field.upper ? text.toUpperCase() : text;
      }
    }
  }
  return body;
}
