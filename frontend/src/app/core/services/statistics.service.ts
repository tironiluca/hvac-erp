import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { pageParams } from '../models/paging.model';
import type { SalesBreakdown, SalesBreakdownQuery, Statistics, StatisticsQuery } from '../models/statistics.model';

@Injectable({ providedIn: 'root' })
export class StatisticsService {
  private http = inject(HttpClient);

  get(query: StatisticsQuery): Observable<Statistics> {
    return this.http.get<Statistics>(`${environment.apiUrl}/statistics`, { params: pageParams(query) });
  }

  /** The same period and filters by one dimension: agent, store, brand… */
  breakdown(query: SalesBreakdownQuery): Observable<SalesBreakdown> {
    return this.http.get<SalesBreakdown>(`${environment.apiUrl}/statistics/breakdown`, { params: pageParams(query) });
  }
}
