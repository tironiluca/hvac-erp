import { Injectable, inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';
import { BackgroundJob } from '../models/background-job.model';

/** The background jobs of the installation, for platform administrators. */
@Injectable({ providedIn: 'root' })
export class PlatformJobsService {
  private http = inject(HttpClient);
  private baseUrl = `${environment.apiUrl}/platform/jobs`;

  /** Every job, by name, with its last and next run. */
  getAll(): Observable<BackgroundJob[]> {
    return this.http.get<BackgroundJob[]>(this.baseUrl);
  }
}
