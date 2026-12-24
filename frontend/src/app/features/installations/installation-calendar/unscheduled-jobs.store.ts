import { DestroyRef, Injectable, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { Subject, catchError, debounceTime, merge, of, switchMap } from 'rxjs';
import { Appointment, JobType, UnscheduledJob } from '../../../core/models/appointment.model';
import { MAX_PAGE_SIZE } from '../../../core/models/paging.model';
import { AppointmentsService } from '../../../core/services/appointments.service';

/** The orders the list offers, as the API names them. */
export const JOB_SORTS = ['priority', 'since:desc', 'city'] as const;
export type JobSort = (typeof JOB_SORTS)[number];

/** Jobs shown together: those of one city (null: they have none), or the whole list in any other order. */
export interface JobGroup {
  city: string | null;
  jobs: UnscheduledJob[];
  /** The list stops within this city: it may have more. */
  more: boolean;
}

const STEP = 25;
/** Several changes in a row, a repair deleted with its visits or a busy planner elsewhere, load the list once. */
const SETTLE_MS = 400;

/**
 * The jobs still to plan, beside the calendar (provided by it). The list grows from its top instead of
 * turning pages: planning a job shifts the rows after it, and a second page would skip one.
 */
@Injectable()
export class UnscheduledJobsStore {
  private appointments = inject(AppointmentsService);

  readonly jobs = signal<UnscheduledJob[]>([]);
  readonly total = signal(0);
  /** Whether the jobs shown go city by city: the order asked for, once they arrive in it. */
  readonly byCity = signal(false);
  readonly groups = computed((): JobGroup[] =>
    this.byCity()
      ? groupByCity(this.jobs(), this.total())
      : [{ city: null, jobs: this.jobs(), more: false }],
  );
  readonly loading = signal(false);
  readonly failed = signal(false);
  /** The job being planned: a request for it is on its way. */
  readonly saving = signal<UnscheduledJob | null>(null);

  readonly search = signal('');
  readonly sort = signal<JobSort>('priority');
  private type: JobType | null = null;
  private size = STEP;

  private readonly now$ = new Subject<void>();
  private readonly soon$ = new Subject<void>();

  constructor() {
    merge(this.now$, this.soon$.pipe(debounceTime(SETTLE_MS)))
      .pipe(
        switchMap(() => {
          this.loading.set(true);
          return this.appointments
            .unscheduled({
              type: this.type,
              search: this.search(),
              sort: this.sort(),
              size: this.size,
            })
            .pipe(catchError(() => of(null)));
        }),
        takeUntilDestroyed(inject(DestroyRef)),
      )
      .subscribe((page) => {
        this.loading.set(false);
        this.failed.set(page === null);
        if (!page) return;
        this.byCity.set(this.sort() === 'city');
        this.jobs.set(page.items);
        this.total.set(page.total);
      });
  }

  /** Whether more of the list can be shown; past the largest page, searching finds the others. */
  get canGrow(): boolean {
    return this.jobs().length < this.total() && this.size < MAX_PAGE_SIZE;
  }

  load(): void {
    this.now$.next();
  }

  /** Loads the list again shortly: something was planned or cancelled, here or by someone else. */
  refresh(): void {
    this.soon$.next();
  }

  showMore(): void {
    this.size = Math.min(this.size + STEP, MAX_PAGE_SIZE);
    this.load();
  }

  find(search: string): void {
    this.search.set(search);
    this.fromTheTop();
  }

  order(sort: JobSort): void {
    this.sort.set(sort);
    this.fromTheTop();
  }

  ofType(type: JobType | null): void {
    this.type = type;
    this.fromTheTop();
  }

  /** Takes the job of an appointment off the list, if it is there; one that was not done leaves its job to plan. */
  planned(appointment: Pick<Appointment, 'type' | 'jobId' | 'status'>): void {
    if (appointment.status === 'NotDone') return;
    const left = this.jobs().filter(
      (j) => j.type !== appointment.type || j.jobId !== appointment.jobId,
    );
    if (left.length === this.jobs().length) return;
    this.jobs.set(left);
    this.total.update((n) => n - 1);
  }

  private fromTheTop(): void {
    this.size = STEP;
    this.load();
  }
}

/** One group per city, however its name was typed; the API lists each city's jobs one after another. */
function groupByCity(jobs: UnscheduledJob[], total: number): JobGroup[] {
  const groups = new Map<string, JobGroup>();
  for (const job of jobs) {
    const city = job.city?.trim() || null;
    const key = city?.toLowerCase() ?? '';
    const group = groups.get(key);
    if (group) group.jobs.push(job);
    else groups.set(key, { city, jobs: [job], more: false });
  }
  const last = [...groups.values()].at(-1);
  if (last) last.more = jobs.length < total;
  return [...groups.values()];
}
