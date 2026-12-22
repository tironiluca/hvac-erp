import { TestBed } from '@angular/core/testing';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { BackgroundJob } from '../../../core/models/background-job.model';
import { PlatformJobsService } from '../../../core/services/platform-jobs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { BackgroundJobsComponent } from './background-jobs.component';

const job = (name: string, extra: Partial<BackgroundJob> = {}): BackgroundJob => ({
  name,
  lastStartedAt: null,
  lastFinishedAt: null,
  lastOutcome: null,
  lastError: null,
  failures: 0,
  nextRunAt: null,
  ...extra,
});

describe('BackgroundJobsComponent', () => {
  const snackbar = { error: vi.fn() };

  function setup(getAll: () => unknown) {
    snackbar.error.mockReset();
    TestBed.configureTestingModule({
      imports: [
        BackgroundJobsComponent,
        TranslocoTestingModule.forRoot({
          langs: {
            en: {
              admin: { loadError: 'Could not load the list.' },
              backgroundJobs: {
                failures: '{{count}} times in a row',
                outcomes: { None: 'Not run yet', Failed: 'Failed', Idle: 'Nothing to do' },
                jobs: { 'erp-export': { title: 'Orders to the main ERP', hint: 'Sends orders.' } },
              },
            },
          },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: PlatformJobsService, useValue: { getAll } },
        { provide: SnackbarService, useValue: snackbar },
      ],
    });
    const fixture = TestBed.createComponent(BackgroundJobsComponent);
    fixture.detectChanges();
    const element = fixture.nativeElement as HTMLElement;
    return {
      fixture,
      rows: () => [...element.querySelectorAll('tr[mat-row]')].map((r) => r.textContent ?? ''),
      refresh: () => element.querySelector<HTMLButtonElement>('button')!,
    };
  }

  it('says how each job last went, with the error of a failed one', () => {
    const { rows } = setup(() =>
      of([
        job('erp-export', {
          lastFinishedAt: '2026-12-22T09:00:00Z',
          lastOutcome: 'Failed',
          lastError: 'The database is away',
          failures: 3,
          nextRunAt: '2026-12-22T09:00:30Z',
        }),
        job('brand-new'),
      ]),
    );

    const [erp, brandNew] = rows();
    expect(erp).toContain('Orders to the main ERP');
    expect(erp).toContain('The database is away');
    expect(erp).toContain('Failed');
    expect(erp).toContain('3 times in a row');
    // A job this version of the app does not describe shows under its own name.
    expect(brandNew).toContain('brand-new');
    expect(brandNew).toContain('Not run yet');
  });

  it('reads the jobs again on refresh and says when it cannot', () => {
    const getAll = vi
      .fn()
      .mockReturnValueOnce(of([job('erp-export', { lastOutcome: 'Idle' })]))
      .mockReturnValueOnce(throwError(() => new Error('down')));
    const { fixture, rows, refresh } = setup(getAll);
    expect(rows()[0]).toContain('Nothing to do');

    refresh().click();
    fixture.detectChanges();

    expect(getAll).toHaveBeenCalledTimes(2);
    expect(snackbar.error).toHaveBeenCalledWith('Could not load the list.');
  });
});
