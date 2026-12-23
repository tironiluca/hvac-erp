import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import { AmountMode, IncentiveKind } from './lookup.model';
import { FloorPlanSketch } from './floor-plan-sketch.model';
import { ErpExportStatus, ErpOrderState } from './erp-export.model';

export type QuoteDepartment = 'Store' | 'Field';
export type VatOption = 'Standard22' | 'Reduced10' | 'Exempt';
export type ProductRole = ApiSchemas['ProductRole'];
export type DuctSystemType = 'Standard' | 'Airzone';
export type QuoteStatus = 'Draft' | 'SurveyDone' | 'Recalled' | 'Confirmed';

/**
 * A page of quotes: `search` matches the number or the client's name or code; sortable by `createdAt`
 * (the default, newest first), `number`, `client`, `department`, `status`, `finalPrice` and `store`;
 * `storeId` narrows to one of the user's stores, and `followUpBy` to quotes with a follow-up still to do
 * by that day (`followUpMine`: the user's own).
 */
export type QuoteListQuery = Narrow<
  ApiQuery<'/api/quotes'>,
  { status?: QuoteStatus; department?: QuoteDepartment }
>;

export type QuoteListItem = Narrow<
  ApiSchemas['QuoteListItemDto'],
  { department: QuoteDepartment; currentStatus: QuoteStatus }
>;

export type QuoteProduct = ApiSchemas['QuoteProductDto'];

/**
 * A quote-level incentive. `amount` is the entered amount, or for an invoice discount the
 * grossed-up total; `customerAmount` is what the customer pays under an invoice discount.
 */
export type QuoteIncentive = Narrow<
  ApiSchemas['QuoteIncentiveDto'],
  { kind: IncentiveKind; mode: AmountMode | null }
>;

export type QuoteServiceItemLine = ApiSchemas['QuoteServiceItemDto'];

/** One extra-work line on a quote, resolved against an {@link ExtraType} lookup row. */
export type QuoteExtraLine = ApiSchemas['QuoteExtraDto'];

export type QuoteStatusEvent = Narrow<ApiSchemas['QuoteStatusEventDto'], { status: QuoteStatus }>;

export type QuoteAttachment = ApiSchemas['QuoteAttachmentDto'];

export type DuctedUnitOutlet = Narrow<
  ApiSchemas['DuctedUnitOutletDto'],
  { systemType: DuctSystemType }
>;

export type DuctedUnit = Narrow<ApiSchemas['DuctedUnitDto'], { outlets: DuctedUnitOutlet[] }>;

export type QuoteDetail = Narrow<
  ApiSchemas['QuoteDetailDto'],
  {
    department: QuoteDepartment;
    currentStatus: QuoteStatus;
    vat: VatOption;
    incentives: QuoteIncentive[];
    ductedUnits: DuctedUnit[];
    statusEvents: QuoteStatusEvent[];
    floorPlanSketch: FloorPlanSketch | null;
  }
>;

export type QuoteProductInput = ApiSchemas['QuoteProductInput'];

/** An incentive on a quote; `mode` / `value` apply to `QuoteAmount` schemes (omitted: the scheme default). */
export type QuoteIncentiveInput = Narrow<
  ApiSchemas['QuoteIncentiveInput'],
  { mode?: AmountMode | null }
>;

export type DuctedUnitOutletInput = Narrow<
  ApiSchemas['DuctedUnitOutletInput'],
  { systemType: DuctSystemType }
>;

export type DuctedUnitInput = Narrow<
  ApiSchemas['DuctedUnitInput'],
  { outlets: DuctedUnitOutletInput[] }
>;

export type QuoteServiceItemInput = ApiSchemas['QuoteServiceItemInput'];

export type QuoteExtraInput = ApiSchemas['QuoteExtraInput'];

export type ConfirmQuoteRequest = ApiSchemas['ConfirmQuoteRequest'];

export type UpsertQuoteRequest = Narrow<
  ApiSchemas['UpsertQuoteRequest'],
  {
    department: QuoteDepartment;
    vat: VatOption;
    ductedUnits: DuctedUnitInput[];
    incentives?: QuoteIncentiveInput[] | null;
    floorPlanSketch?: FloorPlanSketch | null;
  }
>;

export type RecallQuoteRequest = ApiSchemas['RecallQuoteRequest'];

/** Something to do about a quote by a day (`dueDate`, date-only); done once `doneAt` is set. */
export type QuoteFollowUp = ApiSchemas['QuoteFollowUpDto'];

export type SaveFollowUpRequest = ApiSchemas['SaveFollowUpRequest'];

/** Someone a quote's follow-up can be given to. */
export type FollowUpOwner = ApiSchemas['FollowUpOwnerDto'];

export type QuotePdfResponse = ApiSchemas['QuotePdfResponse'];

/** A confirmed quote's export to the main ERP (backend `ErpExportDto`). */
export type ErpExport = Narrow<
  ApiSchemas['ErpExportDto'],
  { status: ErpExportStatus; erpState: ErpOrderState | null }
>;
