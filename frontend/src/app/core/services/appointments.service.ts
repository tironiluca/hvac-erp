import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Appointment, RescheduleAppointmentRequest } from '../models/appointment.model';

/** The calendar: installations and repair visits together. Each is booked, edited and cancelled on its own job. */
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

  /** Moves one. 409 if another user changed it first, or with `conflicts` when someone is already booked. */
  reschedule(id: number, request: RescheduleAppointmentRequest): Observable<Appointment> {
    return this.http.patch<Appointment>(`${this.baseUrl}/${id}/schedule`, request);
  }
}
