import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  CreateRefrigerantRequest,
  StructuralLookup,
  UpdateStructuralLookupRequest,
} from '../models/lookup.model';

/**
 * The lookups every company shares — repair and quote statuses, VAT options, day slots, quote
 * departments, duct system types, refrigerants, F-Gas record types — for platform administrators: every row, retired ones included.
 * Screens read the active rows through `LookupsService` each time they open, so an edit shows the
 * next time one does.
 */
@Injectable({ providedIn: 'root' })
export class PlatformLookupsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/platform/lookups`;

  /** Every row of a lookup (`kind` as the API names it, e.g. `repair-statuses`), in its order. */
  list(kind: string): Observable<StructuralLookup[]> {
    return this.http.get<StructuralLookup[]>(`${this.baseUrl}/${kind}`);
  }

  /** Edits a row; 400 when it would retire a code the application relies on. */
  update(
    kind: string,
    code: string,
    request: UpdateStructuralLookupRequest,
  ): Observable<StructuralLookup> {
    return this.http.put<StructuralLookup>(
      `${this.baseUrl}/${kind}/${encodeURIComponent(code)}`,
      request,
    );
  }

  /** Adds a refrigerant, the one lookup that grows: 409 when its designation is already there. */
  createRefrigerant(request: CreateRefrigerantRequest): Observable<StructuralLookup> {
    return this.http.post<StructuralLookup>(`${this.baseUrl}/refrigerants`, request);
  }
}
