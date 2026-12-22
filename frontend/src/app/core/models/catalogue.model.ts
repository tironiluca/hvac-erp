import { IncentiveScheme } from './lookup.model';

/** A product type for the Admin, with how many service items it classifies (`ProductTypeAdminDto`). */
export interface ProductTypeAdmin {
  id: number;
  name: string;
  description?: string | null;
  serviceItems: number;
}

/** A price list for the Admin: figures, the discount ladder in order, products using it (`PriceListAdminDto`). */
export interface PriceListAdmin {
  id: number;
  description: string;
  vat: number;
  markup: number;
  initialDiscount: number;
  transportFee: number;
  wasteDisposalFee: number;
  depositFee: number;
  coversExternalCode: boolean;
  discountTiers: number[];
  products: number;
}

/** An incentive scheme for the Admin: its calculation, its PDF texts, quotes carrying it (`IncentiveSchemeAdminDto`). */
export interface IncentiveSchemeAdmin extends IncentiveScheme {
  /** Printed in the quote PDF's pricing summary; the block title of an invoice discount. */
  pdfLabel?: string | null;
  /** Printed inside the invoice-discount block of a quote that has both. */
  pdfInvoiceDiscountNote?: string | null;
  quotes: number;
}
