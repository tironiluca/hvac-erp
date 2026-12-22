import type { ApiSchemas, Narrow } from '../api/api-types';
import { QuoteStatus } from './quote.model';
import { RepairStatus } from './repair.model';

/** One kind of record in a global search: the first matches and whether there are more (`SearchGroupDto`). */
export type SearchGroup<T> = Omit<ApiSchemas['SearchClientHitDtoSearchGroupDto'], 'items'> & {
  items: T[];
};

/** A client found by name, code, phone, mobile or tax code. `phone` is the mobile, else the landline. */
export type SearchClientHit = ApiSchemas['SearchClientHitDto'];

/** A quote found by its number (`12`, `12/1` or `12/1.2`). */
export type SearchQuoteHit = Narrow<ApiSchemas['SearchQuoteHitDto'], { status: QuoteStatus }>;

/** A repair or revision found by its number or its description. */
export type SearchRepairHit = Narrow<ApiSchemas['SearchRepairHitDto'], { status: RepairStatus }>;

/** What `GET /api/search` found (`GlobalSearchDto`). */
export type GlobalSearchResult = Narrow<
  ApiSchemas['GlobalSearchDto'],
  {
    clients: SearchGroup<SearchClientHit>;
    quotes: SearchGroup<SearchQuoteHit>;
    repairs: SearchGroup<SearchRepairHit>;
  }
>;
