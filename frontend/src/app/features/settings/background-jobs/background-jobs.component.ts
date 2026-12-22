import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { MatTableModule } from '@angular/material/table';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { MatChipsModule } from '@angular/material/chips';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { TranslocoModule, TranslocoService } from '@jsverse/transloco';
import { BackgroundJob, JobOutcome } from '../../../core/models/background-job.model';
import { PlatformJobsService } from '../../../core/services/platform-jobs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { apiErrorMessage } from '../../../core/utils/api-error';
import { injectCompactLayout } from '../../../core/layout/compact-layout';

/** Jobs with a translated name and description (`backgroundJobs.jobs.<name>`); another shows its own name. */
const DESCRIBED_JOBS: readonly string[] = ['erp-export'];

/** The status pill of each outcome. */
const OUTCOME_CHIP: Record<JobOutcome, string> = {
  Succeeded: 'closed',
  Idle: 'on-hold',
  Failed: 'urgent',
};

/** What the server does on its own, when it last did it and how that went, for platform administrators. */
@Component({
  selector: 'hvac-background-jobs',
  imports: [
    DatePipe,
    MatTableModule,
    MatIconModule,
    MatButtonModule,
    MatChipsModule,
    MatProgressSpinnerModule,
    TranslocoModule,
  ],
  templateUrl: './background-jobs.component.html',
  styleUrl: './background-jobs.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class BackgroundJobsComponent {
  private platformJobs = inject(PlatformJobsService);
  private snackbar = inject(SnackbarService);
  private transloco = inject(TranslocoService);

  protected readonly compact = injectCompactLayout();
  protected readonly displayedColumns = computed(() =>
    this.compact() ? ['job', 'outcome'] : ['job', 'lastRun', 'nextRun', 'outcome'],
  );
  protected readonly loading = signal(true);
  protected readonly jobs = signal<BackgroundJob[]>([]);

  constructor() {
    this.reload();
  }

  reload(): void {
    this.loading.set(true);
    this.platformJobs.getAll().subscribe({
      next: (jobs) => {
        this.jobs.set(jobs);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.loading.set(false);
        const message = apiErrorMessage(err, this.transloco.translate('admin.loadError'));
        if (message) this.snackbar.error(message);
      },
    });
  }

  protected isDescribed(job: BackgroundJob): boolean {
    return DESCRIBED_JOBS.includes(job.name);
  }

  protected chipClass(job: BackgroundJob): string {
    return `status-chip--${job.lastOutcome ? OUTCOME_CHIP[job.lastOutcome] : 'new'}`;
  }
}
