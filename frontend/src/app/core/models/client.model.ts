import type { ApiQuery, ApiSchemas, Narrow } from '../api/api-types';
import { QuoteListItem } from './quote.model';
import { RepairListItem } from './repair.model';

export type Client = ApiSchemas['ClientDto'];

export type UpsertClientRequest = ApiSchemas['UpsertClientRequest'];

/** What is typed for a client, to look for others it may already be (`POST /api/clients/matches`). */
export type ClientMatchRequest = ApiSchemas['ClientMatchRequest'];

/** A client who may be the one being entered, and what they share. */
export type ClientMatch = ApiSchemas['ClientMatchDto'];

/** Two clients who may be the same (`GET /api/clients/duplicates`). */
export type ClientDuplicate = ApiSchemas['ClientDuplicateDto'];

/** What merging one client into another would do, and what is in the way. */
export type ClientMergePreview = ApiSchemas['ClientMergePreviewDto'];

/** One of the two clients of a merge, and how much they have. */
export type ClientMergeSide = ApiSchemas['ClientMergeSideDto'];

/** A field a merge can take from either client. */
export type ClientField = ApiSchemas['ClientField'];

export type MergeClientsRequest = ApiSchemas['MergeClientsRequest'];

/** A page of the client registry: `search` matches name, code, phone or mobile; sortable by `fullName`, `code`, `city`, `source`. */
export type ClientListQuery = ApiQuery<'/api/clients'>;

/**
 * Everything held about one client, for a data-access request (`GET /api/clients/{id}/export`):
 * their registry entry and every quote, ERP order, repair, installation and F-Gas record naming
 * them. Saved as a file as it comes; the SPA reads only what names the file.
 */
export type ClientDataExport = ApiSchemas['ClientDataExportDto'];

/** The client page (`GET /api/clients/{id}/overview`): the client and the newest records naming them. */
export type ClientOverview = Narrow<
  ApiSchemas['ClientOverviewDto'],
  {
    quotes: { items: QuoteListItem[]; total: number };
    repairs: { items: RepairListItem[]; total: number };
  }
>;

export type ClientAppointment = ApiSchemas['ClientAppointmentDto'];

export type ClientFGasRecord = ApiSchemas['ClientFGasRecordDto'];

export type ClientDocument = ApiSchemas['ClientDocumentDto'];
