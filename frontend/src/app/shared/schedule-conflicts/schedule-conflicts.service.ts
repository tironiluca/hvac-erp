import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Observable, catchError, of, switchMap, throwError } from 'rxjs';
import { ScheduleConflict } from '../../core/models/schedule-conflict.model';
import { ScheduleConflictDialogComponent } from './schedule-conflict-dialog.component';

/** What a 409 names as in the way; null for any other failure (a 409 because the record changed meanwhile has none). */
export function scheduleConflicts(error: unknown): ScheduleConflict[] | null {
  if (!(error instanceof HttpErrorResponse) || error.status !== 409) return null;
  const conflicts = (error.error as { conflicts?: unknown } | null)?.conflicts;
  return Array.isArray(conflicts) && conflicts.length > 0
    ? (conflicts as ScheduleConflict[])
    : null;
}

/** Plans, and asks the planner when the server answers that someone is not free, or the company closed. */
@Injectable({ providedIn: 'root' })
export class ScheduleConflictsService {
  private readonly dialog = inject(MatDialog);

  /**
   * Runs `save(false)`; when it is refused for a double booking or a day off, shows what is in the way and runs
   * `save(true)` if the planner goes ahead. Emits null when they do not: nothing was saved.
   */
  confirming<T>(save: (acceptConflicts: boolean) => Observable<T>): Observable<T | null> {
    return save(false).pipe(
      catchError((error: unknown) => {
        const conflicts = scheduleConflicts(error);
        if (!conflicts) return throwError(() => error);
        return this.dialog
          .open<ScheduleConflictDialogComponent, ScheduleConflict[], boolean>(
            ScheduleConflictDialogComponent,
            {
              data: conflicts,
              width: '480px',
            },
          )
          .afterClosed()
          .pipe(switchMap((accepted) => (accepted ? save(true) : of(null))));
      }),
    );
  }
}
