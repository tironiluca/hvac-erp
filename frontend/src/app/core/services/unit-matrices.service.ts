import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import {
  UnitMatrix,
  UnitMatrixImport,
  UnitMatrixListItem,
  UpdateUnitMatrixRequest,
} from '../models/catalogue.model';

/** Which indoor units each outdoor one takes: everyone reads it, the company's Admin enters it. */
@Injectable({ providedIn: 'root' })
export class UnitMatricesService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/admin/unit-matrices`;

  /** The outdoor units that have a matrix (Admin). */
  list(): Observable<UnitMatrixListItem[]> {
    return this.http.get<UnitMatrixListItem[]>(this.baseUrl);
  }

  /** What an outdoor unit takes; no indoor units when it has no matrix. */
  get(outdoorId: number): Observable<UnitMatrix> {
    return this.http.get<UnitMatrix>(`${environment.apiUrl}/lookups/products/${outdoorId}/matrix`);
  }

  /** Replaces what an outdoor unit takes (Admin). */
  update(outdoorId: number, request: UpdateUnitMatrixRequest): Observable<UnitMatrix> {
    return this.http.put<UnitMatrix>(`${this.baseUrl}/${outdoorId}`, request);
  }

  /** What a file (`.xlsx` or CSV) changes; `apply` saves it, unless a line has a problem (Admin). */
  import(file: File, apply: boolean): Observable<UnitMatrixImport> {
    const form = new FormData();
    form.append('file', file);
    return this.http.post<UnitMatrixImport>(`${this.baseUrl}/import`, form, { params: { apply } });
  }

  /** Removes the matrix: any unit of the same refrigerant and enough power goes again (Admin). */
  delete(outdoorId: number): Observable<void> {
    return this.http.delete<void>(`${this.baseUrl}/${outdoorId}`);
  }
}
