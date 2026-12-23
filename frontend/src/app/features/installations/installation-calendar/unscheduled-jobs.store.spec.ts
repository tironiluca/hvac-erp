import { TestBed } from '@angular/core/testing';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { UnscheduledJob } from '../../../core/models/appointment.model';
import { AppointmentsService } from '../../../core/services/appointments.service';
import { UnscheduledJobsStore } from './unscheduled-jobs.store';

describe('UnscheduledJobsStore', () => {
  const job = (jobId: number) => ({ type: 'Repair', jobId }) as UnscheduledJob;

  function setup(total: number) {
    const unscheduled = vi.fn((query: { size: number }) =>
      of({ items: Array.from({ length: Math.min(total, query.size) }, (_, i) => job(i + 1)), total, page: 1, size: query.size }),
    );
    TestBed.configureTestingModule({
      providers: [UnscheduledJobsStore, { provide: AppointmentsService, useValue: { unscheduled } }],
    });
    const store = TestBed.inject(UnscheduledJobsStore);
    store.load();
    return { store, unscheduled };
  }

  it('grows from its top, up to the largest page the API serves', () => {
    const { store } = setup(120);
    const seen = [store.jobs().length];
    while (store.canGrow) {
      store.showMore();
      seen.push(store.jobs().length);
    }
    expect(seen).toEqual([25, 50, 75, 100]);

    store.find('monza');
    expect(store.jobs().length).toBe(25);
  });

  it('takes a planned job off, whether or not it was in view', () => {
    const { store } = setup(3);
    store.planned({ type: 'Repair', jobId: 2, status: 'Planned' });
    store.planned({ type: 'Installation', jobId: 1, status: 'Planned' });
    store.planned({ type: 'Repair', jobId: 3, status: 'NotDone' });
    expect([store.jobs().map((j) => j.jobId), store.total()]).toEqual([[1, 3], 2]);
  });

  it('keeps the list and says so when it cannot be loaded', () => {
    const { store, unscheduled } = setup(2);
    unscheduled.mockReturnValueOnce(throwError(() => new Error('offline')));
    store.load();
    expect([store.failed(), store.loading(), store.jobs().length]).toEqual([true, false, 2]);
    store.load();
    expect(store.failed()).toBe(false);
  });
});
