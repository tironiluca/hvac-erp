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

/** Which indoor units an outdoor one takes (`UnitMatrixDto`); without indoor units it has no matrix. */
export type UnitMatrix = ApiSchemas['UnitMatrixDto'];

/** Sizes of indoor units allowed together, and the capacity they give (`MatrixCombinationDto`). */
export type MatrixCombination = ApiSchemas['MatrixCombinationDto'];

/** An outdoor unit with a matrix, for the list (`UnitMatrixListItemDto`). */
export type UnitMatrixListItem = ApiSchemas['UnitMatrixListItemDto'];

/** What the Admin saves for an outdoor unit (`UpdateUnitMatrixRequest`). */
export type UpdateUnitMatrixRequest = ApiSchemas['UpdateUnitMatrixRequest'];

/** What a file of matrices would change, or has changed (`UnitMatrixImportDto`). */
export type UnitMatrixImport = ApiSchemas['UnitMatrixImportDto'];

/** What a file changes about one outdoor unit (`UnitMatrixImportItemDto`). */
export type UnitMatrixImportItem = ApiSchemas['UnitMatrixImportItemDto'];
