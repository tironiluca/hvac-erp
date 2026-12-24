import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable, map } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  ErpConnection,
  ErpConnectionTest,
  ErpExportList,
  ErpExportStatus,
  UpdateErpConnectionRequest,
} from '../models/erp-export.model';

/** The orders sent to the main ERP, for an Admin: review them and put failed ones back in the queue. */
@Injectable({ providedIn: 'root' })
export class ErpExportsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/erp-exports`;

  /** The exports in one state, those pending for more than a day (`Stalled`), or all when `status` is null. */
  getList(status: ErpExportStatus | 'Stalled' | null): Observable<ErpExportList> {
    const params = status ? new HttpParams().set('status', status) : undefined;
    return this.http.get<ErpExportList>(this.baseUrl, { params });
  }

  /** Puts the failed exports of these quotes back in the queue; resolves to how many went back. */
  retry(quoteIds: number[]): Observable<number> {
    return this.http
      .post<{ requeued: number }>(`${this.baseUrl}/retry`, { quoteIds })
      .pipe(map((result) => result.requeued));
  }

  /** The company's ERP connection, without its API key. */
  getConnection(): Observable<ErpConnection> {
    return this.http.get<ErpConnection>(this.connectionUrl);
  }

  /** Creates or edits the company's ERP connection (400 with a reason for a refused address or header). */
  updateConnection(request: UpdateErpConnectionRequest): Observable<ErpConnection> {
    return this.http.put<ErpConnection>(this.connectionUrl, request);
  }

  /** Tests the saved connection with a call that changes nothing in the ERP. Always answers 200. */
  testConnection(): Observable<ErpConnectionTest> {
    return this.http.post<ErpConnectionTest>(`${this.connectionUrl}/test`, null);
  }

  /** Deletes the company's ERP connection and its stored key; queued orders wait. */
  deleteConnection(): Observable<void> {
    return this.http.delete<void>(this.connectionUrl);
  }

  private get connectionUrl(): string {
    return `${environment.apiUrl}/admin/erp-connection`;
  }
}
