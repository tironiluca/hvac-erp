import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  AddMemberRequest,
  CompanyDetail,
  AttentionLimits,
  InstallationTimes,
  Member,
  StoreDetail,
  UpdateCompanyRequest,
  UpdateMemberRequest,
  UpsertStoreRequest,
} from '../models/admin.model';

/**
 * A company Admin's own administration: its identity, stores and members. Everything acts on the
 * current company.
 */
@Injectable({ providedIn: 'root' })
export class TenantAdminService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/admin`;

  /** The company's name, legal name and VAT number. */
  getCompany(): Observable<CompanyDetail> {
    return this.http.get<CompanyDetail>(`${this.baseUrl}/company`);
  }

  /** Edits the company's name, legal name and VAT number (409 when another company has the name). */
  updateCompany(request: UpdateCompanyRequest): Observable<CompanyDetail> {
    return this.http.put<CompanyDetail>(`${this.baseUrl}/company`, request);
  }

  /** How long the company's work takes; all zero when it has not said. */
  getInstallationTimes(): Observable<InstallationTimes> {
    return this.http.get<InstallationTimes>(`${this.baseUrl}/installation-times`);
  }

  /** Sets how long the company's work takes: new estimates follow, planned installations stay. */
  updateInstallationTimes(request: InstallationTimes): Observable<InstallationTimes> {
    return this.http.put<InstallationTimes>(`${this.baseUrl}/installation-times`, request);
  }

  /** From when on something needs attention; the usual limits when the company has set none. */
  getAttentionLimits(): Observable<AttentionLimits> {
    return this.http.get<AttentionLimits>(`${this.baseUrl}/attention-limits`);
  }

  /** Sets from when on something needs attention: the dashboard's counts and their lists follow. */
  updateAttentionLimits(request: AttentionLimits): Observable<AttentionLimits> {
    return this.http.put<AttentionLimits>(`${this.baseUrl}/attention-limits`, request);
  }

  /** Every store, inactive ones included. */
  getStores(): Observable<StoreDetail[]> {
    return this.http.get<StoreDetail[]>(`${this.baseUrl}/stores`);
  }

  /** Adds a store (409 when the name is taken). */
  createStore(request: UpsertStoreRequest): Observable<StoreDetail> {
    return this.http.post<StoreDetail>(`${this.baseUrl}/stores`, request);
  }

  /** Edits a store; the last active one cannot be deactivated (400). */
  updateStore(id: number, request: UpsertStoreRequest): Observable<StoreDetail> {
    return this.http.put<StoreDetail>(`${this.baseUrl}/stores/${id}`, request);
  }

  /** The company's members. */
  getMembers(): Observable<Member[]> {
    return this.http.get<Member[]>(`${this.baseUrl}/members`);
  }

  /** Adds someone by e-mail, inviting them when they have no account (409 when already a member). */
  addMember(request: AddMemberRequest): Observable<Member> {
    return this.http.post<Member>(`${this.baseUrl}/members`, request);
  }

  /** Changes a member's role and stores (400 when it would leave no Admin). */
  updateMember(id: number, request: UpdateMemberRequest): Observable<Member> {
    return this.http.put<Member>(`${this.baseUrl}/members/${id}`, request);
  }

  /** Removes a member from the company; their account stays (400 when it would leave no Admin). */
  removeMember(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/members/${id}`);
  }
}
