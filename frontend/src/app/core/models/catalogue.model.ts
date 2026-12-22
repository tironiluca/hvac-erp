import type { ApiSchemas, Narrow } from '../api/api-types';
import { IncentiveKind, ProductCategory } from './lookup.model';

/** A product for the Admin: every field of the catalogue entry (`ProductAdminDto`). */
export type ProductAdmin = Narrow<
  ApiSchemas['ProductAdminDto'],
  { category: ProductCategory | null }
>;

/** What a product cost from `validFrom` on, until the next change (`ProductPriceDto`). */
export type ProductPrice = ApiSchemas['ProductPriceDto'];

/** A product type for the Admin, with how many service items it classifies (`ProductTypeAdminDto`). */
export type ProductTypeAdmin = ApiSchemas['ProductTypeAdminDto'];

/** A price list for the Admin: figures, the discount ladder in order, products using it (`PriceListAdminDto`). */
export type PriceListAdmin = ApiSchemas['PriceListAdminDto'];

/** An incentive scheme for the Admin: its calculation, its PDF texts, quotes carrying it (`IncentiveSchemeAdminDto`). */
export type IncentiveSchemeAdmin = Narrow<
  ApiSchemas['IncentiveSchemeAdminDto'],
  { kind: IncentiveKind }
>;
