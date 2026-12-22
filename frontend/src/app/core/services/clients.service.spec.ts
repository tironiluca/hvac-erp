import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { CLIENT_PICKER_SIZE, ClientsService } from './clients.service';
import { EVERY_STORE } from '../interceptors/tenant.interceptor';
import { Client } from '../models/client.model';
import { PagedResult } from '../models/paging.model';
import { aClient } from '../../testing/api-fixtures';

describe('ClientsService', () => {
  let service: ClientsService;
  let http: HttpTestingController;
  const base = `${environment.apiUrl}/clients`;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    service = TestBed.inject(ClientsService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('asks for a page with only the parameters that are set', () => {
    service
      .list({ page: 2, size: 50, sort: 'city:desc', search: '', sourceId: 3, city: undefined })
      .subscribe();

    const req = http.expectOne((r) => r.url === base);
    expect(req.request.params.keys().sort()).toEqual(['page', 'size', 'sort', 'sourceId']);
    expect(req.request.params.get('page')).toBe('2');
    expect(req.request.params.get('sort')).toBe('city:desc');
  });

  it('returns the page as the API sends it', () => {
    const page: PagedResult<Client> = {
      items: [aClient({ code: 'C1', fullName: 'Anna' })],
      total: 31,
      page: 1,
      size: 25,
    };
    let received: PagedResult<Client> | undefined;
    service.list().subscribe((p) => (received = p));

    http.expectOne(base).flush(page);
    expect(received).toEqual(page);
  });

  it('gives a picker the first matches of a search', () => {
    let clients: Client[] | undefined;
    service.search('ros').subscribe((c) => (clients = c));

    const req = http.expectOne((r) => r.url === base);
    expect(req.request.params.get('search')).toBe('ros');
    expect(req.request.params.get('size')).toBe(String(CLIENT_PICKER_SIZE));
    req.flush({
      items: [{ id: 4, code: 'C4', fullName: 'Rossi' }],
      total: 1,
      page: 1,
      size: CLIENT_PICKER_SIZE,
    });
    expect(clients?.map((c) => c.fullName)).toEqual(['Rossi']);
  });

  it("asks for a client's data export across every store", () => {
    service.exportData(3).subscribe();

    const req = http.expectOne(`${base}/3/export`);
    expect(req.request.method).toBe('GET');
    expect(req.request.context.get(EVERY_STORE)).toBe(true);
  });
});
