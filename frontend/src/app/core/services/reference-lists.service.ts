import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import type { ApiQuery } from '../api/api-types';
import { ProductAdmin, ProductPrice } from '../models/catalogue.model';
import { PagedResult, pageParams } from '../models/paging.model';
import { DocumentUrl } from '../utils/open-document';
import { CalendarFeedKey, Installer } from '../models/lookup.model';

/** The company's own lists an Admin keeps (`/api/admin/<list>`): reference lists and the catalogue. */
export type ReferenceListKind =
  | 'installers'
  | 'operators'
  | 'clientSources'
  | 'products'
  | 'productTypes'
  | 'serviceItems'
  | 'extraTypes'
  | 'incentiveSchemes'
  | 'priceLists';

const PATHS: Record<ReferenceListKind, string> = {
  installers: 'installers',
  operators: 'operators',
  clientSources: 'client-sources',
  products: 'products',
  productTypes: 'product-types',
  serviceItems: 'service-items',
  extraTypes: 'extra-types',
  incentiveSchemes: 'incentive-schemes',
  priceLists: 'price-lists',
};

/**
 * A page request of a reference list: `active` keeps only active (true) or retired (false) entries;
 * `category` and `priceListId` are the products' own filters, `storeId` the installers'.
 */
export type ReferenceListQuery = ApiQuery<'/api/admin/products'> &
  Pick<ApiQuery<'/api/admin/installers'>, 'storeId'>;

/** Any entry of those lists: retired ones carry `active` false (lists without retiring have none). */
export interface ListEntry {
  id: number;
  active?: boolean;
}

/**
 * The company's reference lists (installers, operators, client sources) and catalogue (products, product
 * types, service items, extra types, incentive schemes, price lists), for its Admin. An entry a record names cannot be deleted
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

  setInstallerCrew(id: number, crew: number | null): Observable<Installer> {
    return this.http.put<Installer>(`${this.url('installers')}/${id}/crew`, { crew });
  }

  delete(kind: ReferenceListKind, id: number): Observable<void> {
    return this.http.delete<void>(`${this.url(kind)}/${id}`);
  }

  /** What a product cost over time, newest first. */
  productPrices(id: number): Observable<ProductPrice[]> {
    return this.http.get<ProductPrice[]>(`${this.url('products')}/${id}/prices`);
  }

  /** A link to a product's photo that works for a few minutes. */
  productPhotoUrl(id: number): Observable<DocumentUrl> {
    return this.http.get<DocumentUrl>(`${this.url('products')}/${id}/photo/url`);
  }

  /** Sets a product's photo (JPEG, PNG or WebP, 5 MB at most), replacing the one it has. */
  setProductPhoto(id: number, file: File): Observable<ProductAdmin> {
    const form = new FormData();
    form.append('file', file);
    return this.http.put<ProductAdmin>(`${this.url('products')}/${id}/photo`, form);
  }

  /** Gives an installer a new address for their calendar; its key is in this answer only. The one they had stops working. */
  createCalendarLink(installerId: number): Observable<CalendarFeedKey> {
    return this.http.post<CalendarFeedKey>(
      `${this.url('installers')}/${installerId}/calendar-feed`,
      null,
    );
  }

  removeCalendarLink(installerId: number): Observable<void> {
    return this.http.delete<void>(`${this.url('installers')}/${installerId}/calendar-feed`);
  }

  removeProductPhoto(id: number): Observable<ProductAdmin> {
    return this.http.delete<ProductAdmin>(`${this.url('products')}/${id}/photo`);
  }

  private url(kind: ReferenceListKind): string {
    return `${this.baseUrl}/${PATHS[kind]}`;
  }
}
