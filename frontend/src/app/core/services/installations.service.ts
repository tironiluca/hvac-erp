import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  InstallationListItem,
  InstallationListQuery,
  InstallationPdfResponse,
  RescheduleInstallationRequest,
  ScheduledInstallation,
  UpsertScheduledInstallationRequest,
} from '../models/installation.model';
import { PagedResult, pageParams } from '../models/paging.model';
import { DocumentUrl } from '../utils/open-document';

@Injectable({ providedIn: 'root' })
export class InstallationsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/installations`;

  /** One page of installations, searched, filtered and sorted on the server. */
  list(query: InstallationListQuery = {}): Observable<PagedResult<InstallationListItem>> {
    return this.http.get<PagedResult<InstallationListItem>>(this.baseUrl, {
      params: pageParams(query),
    });
  }

  /**
   * Every installation of an inclusive `from`–`to` window (local date-time ISO strings), for the
   * calendar; the API serves at most 93 days at a time.
   */
  calendar(from: string, to: string): Observable<ScheduledInstallation[]> {
    const params = new HttpParams().set('from', from).set('to', to);
    return this.http.get<ScheduledInstallation[]>(`${this.baseUrl}/calendar`, { params });
  }

  /** Gets one scheduled installation. */
  getById(id: number): Observable<ScheduledInstallation> {
    return this.http.get<ScheduledInstallation>(`${this.baseUrl}/${id}`);
  }

  /** Schedules a confirmed quote (one per quote, not in the past). 409 with `conflicts` when someone is already booked. */
  create(request: UpsertScheduledInstallationRequest): Observable<ScheduledInstallation> {
    return this.http.post<ScheduledInstallation>(this.baseUrl, request);
  }

  /** Full edit of a scheduled installation. 409 with `conflicts` as above. */
  update(
    id: number,
    request: UpsertScheduledInstallationRequest,
  ): Observable<ScheduledInstallation> {
    return this.http.put<ScheduledInstallation>(`${this.baseUrl}/${id}`, request);
  }

  /** Drag-and-drop reschedule from the shared calendar. 409 if another user moved it first, or with `conflicts` as above. */
  reschedule(
    id: number,
    request: RescheduleInstallationRequest,
  ): Observable<ScheduledInstallation> {
    return this.http.patch<ScheduledInstallation>(`${this.baseUrl}/${id}/schedule`, request);
  }

  /** Cancels a scheduled installation. */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  /** A link to the generated work order that works for a few minutes. */
  getPdfUrl(id: number): Observable<DocumentUrl> {
    return this.http.get<DocumentUrl>(`${this.baseUrl}/${id}/pdf-url`);
  }

  /** Renders and stores the installation work order; resolves to a link that works for a few minutes. */
  generatePdf(id: number): Observable<InstallationPdfResponse> {
    return this.http.post<InstallationPdfResponse>(`${this.baseUrl}/${id}/pdf`, {});
  }
}
