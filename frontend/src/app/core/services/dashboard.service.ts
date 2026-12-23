import { Injectable, inject } from '@angular/core';
import { HttpClient, HttpParams } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { Attention, Dashboard } from '../models/dashboard.model';
import { toLocalDateIso, toLocalDateTimeIso } from '../utils/date.util';

@Injectable({ providedIn: 'root' })
export class DashboardService {
  private http = inject(HttpClient);

  /**
   * Loads the dashboard: installations cover the 7 days from `weekStart`, follow-ups those due by
   * `today` (both sent as local dates).
   */
  get(weekStart: Date, today = new Date()): Observable<Dashboard> {
    const params = new HttpParams()
      .set('weekStart', toLocalDateTimeIso(weekStart))
      .set('today', toLocalDateIso(today));
    return this.http.get<Dashboard>(`${environment.apiUrl}/dashboard`, { params });
  }

  /** How much needs someone to step in on `today`, by kind; for Sales and Admin. */
  attention(today = new Date()): Observable<Attention[]> {
    const params = new HttpParams().set('today', toLocalDateIso(today));
    return this.http.get<Attention[]>(`${environment.apiUrl}/dashboard/attention`, { params });
  }
}

/** The first day of the week containing `today`, honouring the user's week-start preference (`Date.getDay()` value). */
export function startOfWeek(today: Date, weekStartsOn: number): Date {
  const start = new Date(today.getFullYear(), today.getMonth(), today.getDate());
  start.setDate(start.getDate() - ((start.getDay() - weekStartsOn + 7) % 7));
  return start;
}
