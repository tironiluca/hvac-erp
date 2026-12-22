import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import type { ApiQuery } from '../api/api-types';
import { PagedResult, pageParams } from '../models/paging.model';

/** The company's own lists an Admin keeps (`/api/admin/<list>`): reference lists and the catalogue. */
export type ReferenceListKind =
  | 'installers'
  | 'operators'
  | 'clientSources'
  | 'productTypes'
  | 'serviceItems'
  | 'extraTypes'
  | 'incentiveSchemes'
  | 'priceLists';

const PATHS: Record<ReferenceListKind, string> = {
  installers: 'installers',
  operators: 'operators',
  clientSources: 'client-sources',
  productTypes: 'product-types',
  serviceItems: 'service-items',
  extraTypes: 'extra-types',
  incentiveSchemes: 'incentive-schemes',
  priceLists: 'price-lists',
};

/** A page request of a reference list: `active` keeps only active (true) or retired (false) entries. */
export type ReferenceListQuery = ApiQuery<'/api/admin/installers'>;

/** Any entry of those lists: retired ones carry `active` false (lists without retiring have none). */
export interface ListEntry {
  id: number;
  active?: boolean;
}

/**
 * The company's reference lists (installers, operators, client sources) and catalogue (product types,
 * service items, extra types, incentive schemes, price lists), for its Admin. An entry a record names cannot be deleted
 * (409): where the list allows, it is retired instead (`active` false), and pickers stop offering it.
 */
@Injectable({ providedIn: 'root' })
export class ReferenceListsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/admin`;

  list<T extends ListEntry>(
    kind: ReferenceListKind,
    query: ReferenceListQuery = {},
  ): Observable<PagedResult<T>> {
    return this.http.get<PagedResult<T>>(this.url(kind), { params: pageParams(query) });
  }

  create<T extends ListEntry>(kind: ReferenceListKind, body: object): Observable<T> {
    return this.http.post<T>(this.url(kind), body);
  }

  update<T extends ListEntry>(kind: ReferenceListKind, id: number, body: object): Observable<T> {
    return this.http.put<T>(`${this.url(kind)}/${id}`, body);
  }

  delete(kind: ReferenceListKind, id: number): Observable<void> {
    return this.http.delete<void>(`${this.url(kind)}/${id}`);
  }

  private url(kind: ReferenceListKind): string {
    return `${this.baseUrl}/${PATHS[kind]}`;
  }
}
