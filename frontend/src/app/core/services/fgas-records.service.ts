import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  FGasRecord,
  FGasRegisterItem,
  FGasRegisterQuery,
  FGasTotal,
  UpsertFGasRecordRequest,
} from '../models/fgas-record.model';
import { PagedResult, pageParams } from '../models/paging.model';

@Injectable({ providedIn: 'root' })
export class FGasRecordsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/fgas-records`;

  /** F-Gas records attached to a quote. */
  getForQuote(quoteId: number): Observable<FGasRecord[]> {
    return this.http.get<FGasRecord[]>(this.baseUrl, {
      params: new HttpParams().set('quoteId', quoteId),
    });
  }

  /** F-Gas records attached to a repair. */
  getForRepair(repairId: number): Observable<FGasRecord[]> {
    return this.http.get<FGasRecord[]>(this.baseUrl, {
      params: new HttpParams().set('repairId', repairId),
    });
  }

  /** One page of the register: the records of every quote and repair, searched, filtered and sorted on the server. */
  register(query: FGasRegisterQuery = {}): Observable<PagedResult<FGasRegisterItem>> {
    return this.http.get<PagedResult<FGasRegisterItem>>(`${this.baseUrl}/register`, {
      params: pageParams(query),
    });
  }

  /** The register's kilograms per gas over the same search and filters, except the gas. */
  registerTotals(query: FGasRegisterQuery = {}): Observable<FGasTotal[]> {
    return this.http.get<FGasTotal[]>(`${this.baseUrl}/register/totals`, {
      params: pageParams(query),
    });
  }

  /** Appends an F-Gas record to exactly one quote or repair. */
  create(request: UpsertFGasRecordRequest): Observable<FGasRecord> {
    return this.http.post<FGasRecord>(this.baseUrl, request);
  }

  /** Voids an F-Gas record made in error: it stays, marked with the reason, and no longer counts. */
  void(id: number, reason: string): Observable<FGasRecord> {
    return this.http.post<FGasRecord>(`${this.baseUrl}/${id}/void`, { reason });
  }
}
