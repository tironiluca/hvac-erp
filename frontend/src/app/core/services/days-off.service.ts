import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { DayOff, DayOffQuery, SaveDayOffRequest } from '../models/day-off.model';
import { PagedResult, pageParams } from '../models/paging.model';

/** The company's holidays and closures, and its installers' leave. */
@Injectable({ providedIn: 'root' })
export class DaysOffService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/days-off`;

  /** The entries as they were made: a holiday of every year once, on its first date. */
  list(query: DayOffQuery = {}): Observable<PagedResult<DayOff>> {
    return this.http.get<PagedResult<DayOff>>(this.baseUrl, { params: pageParams(query) });
  }

  /** What is off in an inclusive window of at most 93 days, a holiday of every year on its date then. */
  calendar(from: string, to: string): Observable<DayOff[]> {
    const params = new HttpParams().set('from', from).set('to', to);
    return this.http.get<DayOff[]>(`${this.baseUrl}/calendar`, { params });
  }

  /** Enters days off; with an `id`, changes them. 409 with `conflicts` when who goes on leave is booked then. */
  save(id: number | null, request: SaveDayOffRequest): Observable<DayOff> {
    return id === null
      ? this.http.post<DayOff>(this.baseUrl, request)
      : this.http.put<DayOff>(`${this.baseUrl}/${id}`, request);
  }

  /** Removes days off: they can be planned on again. */
  delete(id: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${id}`);
  }
}
