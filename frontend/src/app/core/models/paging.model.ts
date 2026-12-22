import type { ApiQuery, ApiSchemas } from '../api/api-types';

/** One page of a list, with the rows matching the request across every page (`PagedResult` in the API). */
export type PagedResult<T> = Omit<ApiSchemas['ClientDtoPagedResult'], 'items'> & { items: T[] };

/**
 * What a list asks the API for. `sort` is `field`, `field:asc` or `field:desc`, with the field one the
 * list allows (the API answers 400 otherwise); `size` is at most {@link MAX_PAGE_SIZE}.
 */
export type PageQuery = Pick<ApiQuery<'/api/clients'>, 'page' | 'size' | 'sort' | 'search'>;

/** The largest page the API serves. */
export const MAX_PAGE_SIZE = 100;

/** Query parameters for a page request: empty and undefined values are left out. */
export function pageParams(query: object): Record<string, string | number> {
  const params: Record<string, string | number> = {};
  for (const [key, value] of Object.entries(query)) {
    if (value !== undefined && value !== null && value !== '') {
      params[key] = typeof value === 'number' ? value : String(value);
    }
  }
  return params;
}
