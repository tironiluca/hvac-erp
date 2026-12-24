import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { InstallationEstimate } from '../models/installation.model';
import { environment } from '../../../environments/environment';
import {
  ErpExport,
  FollowUpOwner,
  QuoteAttachment,
  QuoteDetail,
  QuoteFollowUp,
  QuoteListItem,
  QuoteListQuery,
  QuotePdfResponse,
  RecallQuoteRequest,
  SaveFollowUpRequest,
  UpsertQuoteRequest,
  ConfirmQuoteRequest,
} from '../models/quote.model';
import { PagedResult, pageParams } from '../models/paging.model';
import { DocumentUrl } from '../utils/open-document';

@Injectable({ providedIn: 'root' })
export class QuotesService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/quotes`;

  /** One page of quotes, searched, filtered and sorted on the server. */
  list(query: QuoteListQuery = {}): Observable<PagedResult<QuoteListItem>> {
    return this.http.get<PagedResult<QuoteListItem>>(this.baseUrl, { params: pageParams(query) });
  }

  /** Gets the full quote. */
  getById(id: number): Observable<QuoteDetail> {
    return this.http.get<QuoteDetail>(`${this.baseUrl}/${id}`);
  }

  /** Creates a quote; the server assigns numbering and prices it. */
  create(request: UpsertQuoteRequest): Observable<QuoteDetail> {
    return this.http.post<QuoteDetail>(this.baseUrl, request);
  }

  /** Replaces the quote content and re-prices it (400 once confirmed). */
  update(id: number, request: UpsertQuoteRequest): Observable<QuoteDetail> {
    return this.http.put<QuoteDetail>(`${this.baseUrl}/${id}`, request);
  }

  /** Copies the quote as its next revision: same number and version, today's prices, a new draft. */
  createRevision(id: number): Observable<QuoteDetail> {
    return this.http.post<QuoteDetail>(`${this.baseUrl}/${id}/revisions`, {});
  }

  /** Copies the quote as the next version under its number: an alternative for the same client. */
  createVersion(id: number): Observable<QuoteDetail> {
    return this.http.post<QuoteDetail>(`${this.baseUrl}/${id}/versions`, {});
  }

  /** Copies the quote under a number of its own, for `clientId` (its own client or another). */
  duplicate(id: number, clientId: number): Observable<QuoteDetail> {
    return this.http.post<QuoteDetail>(`${this.baseUrl}/${id}/duplicates`, { clientId });
  }

  /** Every version and revision under the quote's number, the quote included, oldest first. */
  getSeries(id: number): Observable<QuoteListItem[]> {
    return this.http.get<QuoteListItem[]>(`${this.baseUrl}/${id}/series`);
  }

  /** How long the quote takes a crew to install, by the hours its company has set. */
  getInstallationEstimate(id: number): Observable<InstallationEstimate> {
    return this.http.get<InstallationEstimate>(`${this.baseUrl}/${id}/installation-estimate`);
  }

  /** Records that the site survey happened. */
  markSurveyDone(id: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/survey`, {});
  }

  /** Records a customer recall with optional notes and, with a date, a follow-up for that day. */
  recall(id: number, request: RecallQuoteRequest): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/recall`, request);
  }

  /** Who a follow-up of the quote can be given to. */
  followUpOwners(id: number): Observable<FollowUpOwner[]> {
    return this.http.get<FollowUpOwner[]>(`${this.baseUrl}/${id}/follow-ups/owners`);
  }

  /** Adds a follow-up to the quote, or changes `followUpId`. */
  saveFollowUp(
    id: number,
    request: SaveFollowUpRequest,
    followUpId?: number,
  ): Observable<QuoteFollowUp> {
    const url = `${this.baseUrl}/${id}/follow-ups`;
    return followUpId
      ? this.http.put<QuoteFollowUp>(`${url}/${followUpId}`, request)
      : this.http.post<QuoteFollowUp>(url, request);
  }

  /** Marks a follow-up done, or puts it back among those to do. */
  setFollowUpDone(id: number, followUpId: number, done: boolean): Observable<QuoteFollowUp> {
    const url = `${this.baseUrl}/${id}/follow-ups/${followUpId}/done`;
    return done ? this.http.post<QuoteFollowUp>(url, {}) : this.http.delete<QuoteFollowUp>(url);
  }

  /** Removes a follow-up added by mistake. */
  deleteFollowUp(id: number, followUpId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}/follow-ups/${followUpId}`);
  }

  /** Confirms the quote, locking it (Sales/Admin only). */
  confirm(id: number, rowVersion?: string): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/confirm`, {
      rowVersion,
    } satisfies ConfirmQuoteRequest);
  }

  /** The quote's export to the main ERP; null when it has none (204). */
  getErpExport(id: number): Observable<ErpExport | null> {
    return this.http.get<ErpExport | null>(`${this.baseUrl}/${id}/erp-export`);
  }

  /** Sends a confirmed quote to the main ERP now (or retries a failed send). */
  sendToErp(id: number): Observable<ErpExport> {
    return this.http.post<ErpExport>(`${this.baseUrl}/${id}/erp-export`, {});
  }

  /** Asks the ERP where the quote's order stands now (state, invoice number). */
  refreshErpStatus(id: number): Observable<ErpExport> {
    return this.http.post<ErpExport>(`${this.baseUrl}/${id}/erp-export/status`, {});
  }

  /** Flips the customer's acceptance of an incentive that requires it (e.g. an invoice discount). */
  toggleIncentiveConfirmation(id: number, schemeId: number): Observable<void> {
    return this.http.post<void>(`${this.baseUrl}/${id}/incentives/${schemeId}/confirmation`, {});
  }

  /** Deletes the quote. */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }

  /** Renders and stores the customer PDF; resolves to its public URL. */
  generatePdf(id: number): Observable<QuotePdfResponse> {
    return this.http.post<QuotePdfResponse>(`${this.baseUrl}/${id}/pdf`, {});
  }

  /** A link to the generated PDF that works for a few minutes. */
  getPdfUrl(id: number): Observable<DocumentUrl> {
    return this.http.get<DocumentUrl>(`${this.baseUrl}/${id}/pdf-url`);
  }

  /** A link to an attachment's file that works for a few minutes. */
  getAttachmentUrl(id: number, attachmentId: number): Observable<DocumentUrl> {
    return this.http.get<DocumentUrl>(`${this.baseUrl}/${id}/attachments/${attachmentId}/url`);
  }

  /** Uploads a photo or PDF as multipart form data (20 MB max). */
  uploadAttachment(id: number, file: File): Observable<QuoteAttachment> {
    const formData = new FormData();
    formData.append('file', file, file.name);
    return this.http.post<QuoteAttachment>(`${this.baseUrl}/${id}/attachments`, formData);
  }

  /** Removes an attachment from the quote and from storage. */
  deleteAttachment(id: number, attachmentId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}/attachments/${attachmentId}`);
  }
}
