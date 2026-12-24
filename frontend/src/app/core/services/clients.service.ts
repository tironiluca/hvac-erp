import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpContext } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  Client,
  ClientDataExport,
  ClientDuplicate,
  ClientListQuery,
  ClientMatch,
  ClientMatchRequest,
  ClientMergePreview,
  ClientOverview,
  MergeClientsRequest,
  UpsertClientRequest,
} from '../models/client.model';
import { EVERY_STORE } from '../interceptors/tenant.interceptor';
import { PageQuery, PagedResult, pageParams } from '../models/paging.model';

/** How many matches a client picker offers. */
export const CLIENT_PICKER_SIZE = 20;

@Injectable({ providedIn: 'root' })
export class ClientsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/clients`;

  /** One page of clients, searched, filtered and sorted on the server. */
  list(query: ClientListQuery = {}): Observable<PagedResult<Client>> {
    return this.http.get<PagedResult<Client>>(this.baseUrl, { params: pageParams(query) });
  }

  /** The best matches for a picker: name, code, phone or mobile, by name. */
  search(term: string): Observable<Client[]> {
    return this.list({ search: term, size: CLIENT_PICKER_SIZE }).pipe(map((page) => page.items));
  }

  /** Gets one client. */
  getById(id: number): Observable<Client> {
    return this.http.get<Client>(`${this.baseUrl}/${id}`);
  }

  /** The client page: the client and the newest quotes, appointments, repairs, F-Gas records and documents. */
  getOverview(id: number): Observable<ClientOverview> {
    return this.http.get<ClientOverview>(`${this.baseUrl}/${id}/overview`);
  }

  /** Clients who may be the one being entered: the same tax code, number or e-mail. The surest first. */
  findMatches(typed: ClientMatchRequest): Observable<ClientMatch[]> {
    return this.http.post<ClientMatch[]>(`${this.baseUrl}/matches`, typed);
  }

  /** Pairs of clients who may be the same, the surest first (Admin only). */
  duplicates(query: PageQuery): Observable<PagedResult<ClientDuplicate>> {
    return this.http.get<PagedResult<ClientDuplicate>>(`${this.baseUrl}/duplicates`, {
      params: pageParams(query),
    });
  }

  /** Remembers that two clients are different people, or forgets it (Admin only). */
  setDistinct(firstId: number, secondId: number, distinct: boolean): Observable<void> {
    return this.http.put<void>(`${this.baseUrl}/duplicates/distinct`, {
      firstId,
      secondId,
      distinct,
    });
  }

  /** What merging a client into another would do; like the merge itself, asked for every store (Admin only). */
  mergePreview(keepId: number, removeId: number): Observable<ClientMergePreview> {
    return this.http.get<ClientMergePreview>(`${this.baseUrl}/${keepId}/merge/${removeId}`, {
      context: new HttpContext().set(EVERY_STORE, true),
    });
  }

  /** Merges a client into another, for good; 409 when either changed since the preview (Admin only). */
  merge(keepId: number, request: MergeClientsRequest): Observable<Client> {
    return this.http.post<Client>(`${this.baseUrl}/${keepId}/merge`, request, {
      context: new HttpContext().set(EVERY_STORE, true),
    });
  }

  /** Creates a client (409 when the code is taken). */
  create(request: UpsertClientRequest): Observable<Client> {
    return this.http.post<Client>(this.baseUrl, request);
  }

  /** Updates a client's registry data. */
  update(id: number, request: UpsertClientRequest): Observable<Client> {
    return this.http.put<Client>(`${this.baseUrl}/${id}`, request);
  }

  /**
   * Everything held about a client, for a data-access request (Admin only; recorded in the audit
   * trail). It covers every store, so it is asked without the selected store; the API answers 400
   * when some of the company's stores are outside the user's own.
   */
  exportData(id: number): Observable<ClientDataExport> {
    return this.http.get<ClientDataExport>(`${this.baseUrl}/${id}/export`, {
      context: new HttpContext().set(EVERY_STORE, true),
    });
  }

  /** Deletes a client with no quotes or repairs (Admin only; 400 with the reason otherwise). */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
