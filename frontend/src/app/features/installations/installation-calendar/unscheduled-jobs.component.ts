import { ChangeDetectionStrategy, Component, DestroyRef, inject, output } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { CdkDrag, CdkDropList } from '@angular/cdk/drag-drop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatSelectModule } from '@angular/material/select';
import { RouterLink } from '@angular/router';
import { TranslocoModule } from '@jsverse/transloco';
import { debounceTime } from 'rxjs';
import { UnscheduledJob } from '../../../core/models/appointment.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { lengthInWords } from '../../../shared/planned-time/planned-time';
import { JOB_SORTS, UnscheduledJobsStore } from './unscheduled-jobs.store';

/** The jobs still to plan, beside the calendar: dragged onto it, or planned with their button. */
@Component({
  selector: 'hvac-unscheduled-jobs',
  imports: [
    DatePipe,
    CdkDropList,
    CdkDrag,
    ReactiveFormsModule,
    RouterLink,
    MatButtonModule,
    MatFormFieldModule,
    MatIconModule,
    MatInputModule,
    MatSelectModule,
    TranslocoModule,
  ],
  templateUrl: './unscheduled-jobs.component.html',
  styleUrl: './unscheduled-jobs.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class UnscheduledJobsComponent {
  protected readonly store = inject(UnscheduledJobsStore);
  private currentUser = inject(CurrentUserService);

  /** The planner asked for the form instead of dragging. */
  readonly schedule = output<UnscheduledJob>();

  protected readonly sorts = JOB_SORTS;
  protected readonly lengthInWords = lengthInWords;
  protected readonly search = new FormControl(this.store.search(), { nonNullable: true });
  protected readonly sort = new FormControl(this.store.sort(), { nonNullable: true });

  constructor() {
    const destroyRef = inject(DestroyRef);
    this.search.valueChanges
      .pipe(debounceTime(300), takeUntilDestroyed(destroyRef))
      .subscribe((term) => this.store.find(term.trim()));
    this.sort.valueChanges
      .pipe(takeUntilDestroyed(destroyRef))
      .subscribe((sort) => this.store.order(sort));
  }

  /** Nothing is dropped here: an appointment is cancelled on its own job. */
  protected readonly takesNothing = () => false;

  protected link(job: UnscheduledJob): unknown[] {
    return [job.type === 'Repair' ? '/repairs' : '/quotes', job.jobId];
  }

  /** The job's store, where the calendar mixes several. */
  protected storeName(job: UnscheduledJob): string | null {
    return this.currentUser.listStores().find((s) => s.id === job.storeId)?.name ?? null;
  }
}
