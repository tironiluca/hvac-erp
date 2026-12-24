import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { AppointmentsService } from './appointments.service';

describe('AppointmentsService', () => {
  const base = `${environment.apiUrl}/appointments`;

  function setup() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return {
      service: TestBed.inject(AppointmentsService),
      http: TestBed.inject(HttpTestingController),
    };
  }

  it('loads the window the calendar shows', () => {
    const { service, http } = setup();
    service.calendar('2026-11-30T00:00:00', '2027-01-03T00:00:00').subscribe();

    const params = http.expectOne((r) => r.url === base).request.params;
    expect([params.get('from'), params.get('to')]).toEqual([
      '2026-11-30T00:00:00',
      '2027-01-03T00:00:00',
    ]);
  });

  it('lists the jobs to plan, leaving out what was not asked', () => {
    const { service, http } = setup();
    service.unscheduled({ type: null, search: 'mon', sort: 'since:desc', size: 50 }).subscribe();

    const sent = http.expectOne((r) => r.url === `${base}/unscheduled`).request;
    expect(sent.params.toString()).toBe('search=mon&sort=since:desc&size=50');
  });

  it('plans a job', () => {
    const { service, http } = setup();
    const request = {
      type: 'Repair' as const,
      jobId: 45,
      date: '2026-12-29T00:00:00',
      slot: null,
      installerIds: [3],
      notes: null,
    };
    service.schedule(request).subscribe();

    const sent = http.expectOne(base).request;
    expect([sent.method, sent.body]).toEqual(['POST', request]);
  });

  it('moves an appointment, whatever its type', () => {
    const { service, http } = setup();
    const request = { date: '2026-12-29T00:00:00', slot: null, installerIds: [3], rowVersion: 'a' };
    service.reschedule(7, request).subscribe();

    const sent = http.expectOne(`${base}/7/schedule`).request;
    expect([sent.method, sent.body]).toEqual(['PATCH', request]);
  });
});
