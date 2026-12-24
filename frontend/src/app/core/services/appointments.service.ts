import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  Appointment,
  RescheduleAppointmentRequest,
  SaveTimeBlockRequest,
  ScheduleJobRequest,
  SetAppointmentStatusRequest,
  UnscheduledJob,
  UnscheduledJobQuery,
} from '../models/appointment.model';
import { PagedResult, pageParams } from '../models/paging.model';

/** The calendar: installations, repair visits and reserved time together, and the jobs still to plan. */
@Injectable({ providedIn: 'root' })
export class AppointmentsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/appointments`;

  /**
   * Every appointment of an inclusive `from`–`to` window (local date-time ISO strings); the API serves at
   * most 93 days at a time.
   */
  calendar(from: string, to: string): Observable<Appointment[]> {
    const params = new HttpParams().set('from', from).set('to', to);
    return this.http.get<Appointment[]>(this.baseUrl, { params });
  }

  /** The jobs to plan: confirmed quotes without an installation, open repairs without a visit. */
  unscheduled(query: UnscheduledJobQuery = {}): Observable<PagedResult<UnscheduledJob>> {
    return this.http.get<PagedResult<UnscheduledJob>>(`${this.baseUrl}/unscheduled`, {
      params: pageParams(query),
    });
  }

  /** Plans one of them. 409 with `conflicts` when someone is already booked. */
  schedule(request: ScheduleJobRequest): Observable<Appointment> {
    return this.http.post<Appointment>(this.baseUrl, request);
  }

  /** Moves one. 409 if another user changed it first, or with `conflicts` when someone is already booked. */
  reschedule(id: number, request: RescheduleAppointmentRequest): Observable<Appointment> {
    return this.http.patch<Appointment>(`${this.baseUrl}/${id}/schedule`, request);
  }

  /** Records how far one has come. 409 as {@link reschedule}: someone may be booked since it was not done. */
  setStatus(id: number, request: SetAppointmentStatusRequest): Observable<Appointment> {
    return this.http.patch<Appointment>(`${this.baseUrl}/${id}/status`, request);
  }

  /** Reserves time without a job; with an `id`, changes what is reserved. 409 as {@link reschedule}. */
  saveBlock(id: number | null, request: SaveTimeBlockRequest): Observable<Appointment> {
    return id === null
      ? this.http.post<Appointment>(`${this.baseUrl}/blocks`, request)
      : this.http.put<Appointment>(`${this.baseUrl}/blocks/${id}`, request);
  }

  /** Gives reserved time back. */
  deleteBlock(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/blocks/${id}`);
  }
}
