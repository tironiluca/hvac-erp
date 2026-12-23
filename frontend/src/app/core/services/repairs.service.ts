import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  BulkStatusChangeResult,
  ChangeRepairStatusesRequest,
  ChangeRepairStatusRequest,
  RepairDetail,
  RepairListItem,
  RepairListQuery,
  RepairPdfResponse,
  RepairScheduleEntry,
  SaveRepairScheduleEntryRequest,
  UpsertRepairRequest,
} from '../models/repair.model';
import { PagedResult, pageParams } from '../models/paging.model';
import { DocumentUrl } from '../utils/open-document';

@Injectable({ providedIn: 'root' })
export class RepairsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/repairs`;

  /** One page of repairs and revisions, searched, filtered and sorted on the server. */
  list(query: RepairListQuery = {}): Observable<PagedResult<RepairListItem>> {
    return this.http.get<PagedResult<RepairListItem>>(this.baseUrl, { params: pageParams(query) });
  }

  /** Gets the full repair. */
  getById(id: number): Observable<RepairDetail> {
    return this.http.get<RepairDetail>(`${this.baseUrl}/${id}`);
  }

  /** Creates a repair or revision. */
  create(request: UpsertRepairRequest): Observable<RepairDetail> {
    return this.http.post<RepairDetail>(this.baseUrl, request);
  }

  /** Replaces the repair content and service lines. */
  update(id: number, request: UpsertRepairRequest): Observable<RepairDetail> {
    return this.http.put<RepairDetail>(`${this.baseUrl}/${id}`, request);
  }

  /** Moves the repair to another status (appended to its history). */
  changeStatus(id: number, request: ChangeRepairStatusRequest): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/status`, request);
  }

  /** Moves several repairs to one status in one request; all or none of them. */
  changeStatuses(request: ChangeRepairStatusesRequest): Observable<BulkStatusChangeResult> {
    return this.http.post<BulkStatusChangeResult>(`${this.baseUrl}/status`, request);
  }

  /** Books an appointment, optionally assigned to an installer. 409 with `conflicts` when they are taken that whole day. */
  addScheduleEntry(
    id: number,
    request: SaveRepairScheduleEntryRequest,
  ): Observable<RepairScheduleEntry> {
    return this.http.post<RepairScheduleEntry>(`${this.baseUrl}/${id}/schedule`, request);
  }

  /** Changes the day, installer and notes of an appointment, under the same rule. */
  updateScheduleEntry(
    id: number,
    entryId: number,
    request: SaveRepairScheduleEntryRequest,
  ): Observable<RepairScheduleEntry> {
    return this.http.put<RepairScheduleEntry>(`${this.baseUrl}/${id}/schedule/${entryId}`, request);
  }

  /** Removes an appointment. */
  deleteScheduleEntry(id: number, entryId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}/schedule/${entryId}`);
  }

  /** Deletes the repair with its lines, appointments, history and F-Gas records. */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  /** A link to the generated work order that works for a few minutes. */
  getPdfUrl(id: number): Observable<DocumentUrl> {
    return this.http.get<DocumentUrl>(`${this.baseUrl}/${id}/pdf-url`);
  }

  /** Renders and stores the work order; resolves to a link that works for a few minutes. */
  generatePdf(id: number): Observable<RepairPdfResponse> {
    return this.http.post<RepairPdfResponse>(`${this.baseUrl}/${id}/pdf`, {});
  }
}
