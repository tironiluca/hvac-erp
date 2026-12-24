import { HttpErrorResponse } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { Observable, catchError, of, switchMap, throwError } from 'rxjs';
import { RecordChange } from '../../core/models/stale-record.model';
import {
  StaleRecordAnswer,
  StaleRecordDialogComponent,
  StaleRecordDialogData,
} from './stale-record-dialog.component';

/** The edit a 409 says the caller had not seen; null for any other failure (a 409 for a taken code has none). */
export function unseenChange(error: unknown): RecordChange | null {
  if (!(error instanceof HttpErrorResponse) || error.status !== 409) return null;
  return (error.error as { changed?: RecordChange } | null)?.changed ?? null;
}

/** What to do about a record someone else edited meanwhile. */
export interface OpenRecord {
  /** Where to look at it as it is now, in another tab. */
  link: unknown[];
  /** Shows it here as it is now, dropping what was typed. */
  reload: () => void;
  /** Whether what was typed may be saved over the other edit. Not for an action on the record as it was seen. */
  canReplace?: boolean;
}

/** Saves a record someone has open, and asks them when it was edited by someone else in between. */
@Injectable({ providedIn: 'root' })
export class StaleRecordService {
  private readonly dialog = inject(MatDialog);

  /**
   * Runs `save` with the version that was opened. When someone else saved since, says who and when, and leaves it to the
   * person: go on editing, show the record as it is now, or save over it. Emits null when nothing was saved.
   */
  saving<T>(
    save: (rowVersion: string | undefined) => Observable<T>,
    opened: string | undefined,
    record: OpenRecord,
  ): Observable<T | null> {
    return save(opened).pipe(
      catchError((error: unknown) => {
        const change = unseenChange(error);
        if (!change) return throwError(() => error);
        return this.dialog
          .open<StaleRecordDialogComponent, StaleRecordDialogData, StaleRecordAnswer>(
            StaleRecordDialogComponent,
            {
              data: { change, link: record.link, canReplace: record.canReplace ?? true },
              role: 'alertdialog',
              width: '580px',
            },
          )
          .afterClosed()
          .pipe(
            switchMap((answer) => {
              // Over the edit they were told of, not over one made while they were deciding.
              if (answer === 'replace') return this.saving(save, change.rowVersion, record);
              if (answer === 'reload') record.reload();
              return of(null);
            }),
          );
      }),
    );
  }
}
