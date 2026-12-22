import type { ApiQuery, ApiSchemas } from '../api/api-types';

export type Client = ApiSchemas['ClientDto'];

export type UpsertClientRequest = ApiSchemas['UpsertClientRequest'];

/** A page of the client registry: `search` matches name, code, phone or mobile; sortable by `fullName`, `code`, `city`, `source`. */
export type ClientListQuery = ApiQuery<'/api/clients'>;

/**
 * Everything held about one client, for a data-access request (`GET /api/clients/{id}/export`):
 * their registry entry and every quote, ERP order, repair, installation and F-Gas record naming
 * them. Saved as a file as it comes; the SPA reads only what names the file.
 */
export type ClientDataExport = ApiSchemas['ClientDataExportDto'];
