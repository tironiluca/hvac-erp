import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { environment } from '../../../environments/environment';
import { SaveDayOffRequest } from '../models/day-off.model';
import { DaysOffService } from './days-off.service';

describe('DaysOffService', () => {
  const base = `${environment.apiUrl}/days-off`;
  const REQUEST: SaveDayOffRequest = {
    installerId: null,
    name: 'Stocktaking',
    firstDay: '2027-03-27T00:00:00',
    lastDay: null,
    slot: null,
    everyYear: false,
    acceptConflicts: false,
  };

  function setup() {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    return { service: TestBed.inject(DaysOffService), http: TestBed.inject(HttpTestingController) };
  }

  it('reads the entries, and the days of a window', () => {
    const { service, http } = setup();
    service.list({ from: '2027-01-01', sort: 'firstDay:asc' }).subscribe();
    service.calendar('2027-03-01T00:00:00', '2027-04-04T00:00:00').subscribe();
    expect(http.expectOne((r) => r.url === base).request.params.toString()).toBe(
      'from=2027-01-01&sort=firstDay:asc',
    );
    const { params } = http.expectOne((r) => r.url === `${base}/calendar`).request;
    expect([params.get('from'), params.get('to')]).toEqual([
      '2027-03-01T00:00:00',
      '2027-04-04T00:00:00',
    ]);
  });

  it('enters, changes and removes them', () => {
    const { service, http } = setup();
    service.save(null, REQUEST).subscribe();
    service.save(4, REQUEST).subscribe();
    service.delete(4).subscribe();
    const added = http.expectOne(base).request;
    const [changed, removed] = http.match(({ url }) => url === `${base}/4`).map((r) => r.request);
    expect([added.method, added.body, changed.method, changed.body, removed.method]).toEqual([
      'POST',
      REQUEST,
      'PUT',
      REQUEST,
      'DELETE',
    ]);
  });
});
