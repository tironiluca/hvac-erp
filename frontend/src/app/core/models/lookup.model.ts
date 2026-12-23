import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';

/** Every reference-list entry: retired ones (`active` false) stay on the records that name them. */
export interface ReferenceEntry {
  id: number;
  active: boolean;
}

export type ClientSource = ApiSchemas['ClientSourceDto'];

/** Highest crew number accepted by the installer API. */
export const MAX_CREW = 99;

export type Installer = ApiSchemas['InstallerDto'];

/** The key of an installer's private calendar (`CalendarFeedKeyDto`). */
export type CalendarFeedKey = ApiSchemas['CalendarFeedKeyDto'];

export type Operator = ApiSchemas['OperatorDto'];

export type ProductType = ApiSchemas['ProductTypeDto'];

export type ServiceItem = ApiSchemas['ServiceItemDto'];

export type ExtraType = ApiSchemas['ExtraTypeDto'];

export type ProductPriceList = ApiSchemas['ProductPriceListDto'];

/** A row from one of the Phase 8c enum-replacement lookup tables (`GET /api/lookups/*`). */
export type LookupItem = ApiSchemas['LookupItemDto'];

export type VatOptionLookup = Narrow<
  ApiSchemas['VatOptionDto'],
  { blendShape: 'Split' | 'Flat' | 'None' }
>;

export type RepairStatusLookup = ApiSchemas['RepairStatusDto'];

/** A refrigerant gas with its global warming potential (`GET /api/lookups/refrigerants`). */
export type Refrigerant = ApiSchemas['RefrigerantDto'];

/** What an F-Gas record does to the gas of the unit (backend `FGasMovements`): puts it in, takes it out or neither. */
export type FGasMovement = 'Charge' | 'Recovery' | 'None';

export type FGasRecordType = Narrow<ApiSchemas['FGasRecordTypeDto'], { movement: FGasMovement }>;

/** One rung of a price list's cascading discount ladder. */
export type DiscountTier = ApiSchemas['DiscountTierDto'];

export type Product = ApiSchemas['ProductDto'];

/** Stored `Product.category` values (backend `ProductCategories`). */
export type ProductCategory = 'Outdoor' | 'Indoor';

/** What `GET /api/lookups/products` is asked for (`ProductLookupQuery`). */
export type ProductLookupQuery = Narrow<
  ApiQuery<'/api/lookups/products'>,
  { category?: ProductCategory; ids?: number[]; within?: number[] }
>;

/** How a quote amount is set on a quote (backend `AmountModes`): fixed €, or % of the equipment list total. */
export type AmountMode = 'Fixed' | 'Percent';

/** The built-in calculations an incentive scheme can use (backend `IncentiveKinds`). */
export type IncentiveKind = 'QuoteAmount' | 'InvoiceDiscount';

/**
 * A tax incentive, fee, invoice discount or per-line option, with its calculation parameters
 * (`GET /api/lookups/incentive-schemes`). The quote form's price preview mirrors the server
 * calculation from these fields.
 */
export type IncentiveScheme = Narrow<ApiSchemas['IncentiveSchemeDto'], { kind: IncentiveKind }>;

/** One row of a structural lookup as a platform administrator edits it (`/api/platform/lookups`). */
export type StructuralLookup = ApiSchemas['StructuralLookupDto'];

/** Everything of a structural lookup row but its code, which never changes. */
export type UpdateStructuralLookupRequest = ApiSchemas['UpdateStructuralLookupRequest'];

export type CreateRefrigerantRequest = ApiSchemas['CreateRefrigerantRequest'];
