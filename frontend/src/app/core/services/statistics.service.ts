import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { pageParams } from '../models/paging.model';
import type {
  FunFacts,
  Operations,
  OperationsQuery,
  SalesBreakdown,
  SalesBreakdownQuery,
  Statistics,
  StatisticsQuery,
} from '../models/statistics.model';

@Injectable({ providedIn: 'root' })
export class StatisticsService {
  private http = inject(HttpClient);

  get(query: StatisticsQuery): Observable<Statistics> {
    return this.http.get<Statistics>(`${environment.apiUrl}/statistics`, {
      params: pageParams(query),
    });
  }

  /** The same period and filters by one dimension: agent, store, brand… */
  breakdown(query: SalesBreakdownQuery): Observable<SalesBreakdown> {
    return this.http.get<SalesBreakdown>(`${environment.apiUrl}/statistics/breakdown`, {
      params: pageParams(query),
    });
  }

  /** Records and curiosities of the same period and filters. */
  funFacts(query: StatisticsQuery): Observable<FunFacts> {
    return this.http.get<FunFacts>(`${environment.apiUrl}/statistics/fun-facts`, {
      params: pageParams(query),
    });
  }

  /** How the work goes: the wait for an installation, repairs, jobs done. */
  operations(query: OperationsQuery): Observable<Operations> {
    return this.http.get<Operations>(`${environment.apiUrl}/statistics/operations`, {
      params: pageParams(query),
    });
  }
}
