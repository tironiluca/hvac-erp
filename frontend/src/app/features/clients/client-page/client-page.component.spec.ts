import { TestBed } from '@angular/core/testing';
import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { EMPTY, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import {
  ClientAppointment,
  ClientDocument,
  ClientOverview,
} from '../../../core/models/client.model';
import { QuoteListItem } from '../../../core/models/quote.model';
import { ClientsService } from '../../../core/services/clients.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { InstallationsService } from '../../../core/services/installations.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { RepairsService } from '../../../core/services/repairs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { aClient } from '../../../testing/api-fixtures';
import { ClientPageComponent, orderAppointments } from './client-page.component';

const appointment = (date: string, extra: Partial<ClientAppointment> = {}): ClientAppointment => ({
  kind: 'Installation',
  recordId: 1,
  reference: '12/1',
  date: `${date}T00:00:00Z`,
  slot: 'Morning',
  halfDays: null,
  installers: [],
  notes: null,
  status: 'Planned',
  statusReason: null,
  ...extra,
});

const quote = (id: number): QuoteListItem => ({
  id,
  number: id,
  version: 1,
  revision: 0,
  clientId: 7,
  clientName: 'Mario Rossi',
  clientCode: 'CP7',
  department: 'Store',
  createdAt: '2026-06-01T10:00:00Z',
  currentStatus: 'Draft',
  finalPrice: 2400,
  storeId: 1,
  storeName: 'Main',
});

const aDocument = (kind: ClientDocument['kind'], values: Partial<ClientDocument> = {}) => ({
  kind,
  recordId: 5,
  attachmentId: null,
  reference: '12/1',
  fileName: null,
  date: '2026-06-01T10:00:00Z',
  ...values,
});

const overview = (values: Partial<ClientOverview> = {}): ClientOverview => ({
  client: aClient({ id: 7, code: 'CP7', city: 'Milano', mobile: '333 1' }),
  formerCodes: ['C0009'],
  referredByClientName: null,
  quotes: { items: [], total: 0 },
  appointments: { items: [], total: 0 },
  repairs: { items: [], total: 0 },
  fGasRecords: { items: [], total: 0 },
  documents: { items: [], total: 0 },
  ...values,
});

describe('orderAppointments', () => {
  it('puts the next one first, then the coming ones, then the past ones from the last', () => {
    const rows = orderAppointments(
      ['2026-07-20', '2026-06-15', '2026-06-10', '2026-06-01', '2026-05-01'].map((d) =>
        appointment(d),
      ),
      '2026-06-10',
    );

    expect(rows.map((r) => [r.date.slice(0, 10), r.upcoming])).toEqual([
      ['2026-06-10', true],
      ['2026-06-15', true],
      ['2026-07-20', true],
      ['2026-06-01', false],
      ['2026-05-01', false],
    ]);
  });

  it('has work of several days still to come until its last day is over', () => {
    const job = appointment('2026-06-09', { slot: 'FullDay', halfDays: 3 });
    expect(
      ['2026-06-10', '2026-06-11'].map((today) => orderAppointments([job], today)[0].upcoming),
    ).toEqual([true, false]);
  });
});

describe('ClientPageComponent', () => {
  const role = signal<string | null>('Sales');
  let getOverview: ReturnType<typeof vi.fn>;
  let dialogResult: unknown;
  const openDialog = vi.fn(() => ({ afterClosed: () => of(dialogResult) }));
  const links = {
    quotePdf: vi.fn(() => EMPTY),
    attachment: vi.fn(() => EMPTY),
    installationPdf: vi.fn(() => EMPTY),
    repairPdf: vi.fn(() => EMPTY),
  };

  beforeEach(() => {
    role.set('Sales');
    vi.clearAllMocks();
  });

  function render(answer: ClientOverview | HttpErrorResponse) {
    getOverview = vi.fn(() =>
      answer instanceof HttpErrorResponse ? throwError(() => answer) : of(answer),
    );
    TestBed.configureTestingModule({
      imports: [
        ClientPageComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: { snapshot: { paramMap: convertToParamMap({ id: '7' }) } },
        },
        { provide: ClientsService, useValue: { getOverview } },
        { provide: CurrentUserService, useValue: { role } },
        {
          provide: QuotesService,
          useValue: { getPdfUrl: links.quotePdf, getAttachmentUrl: links.attachment },
        },
        { provide: InstallationsService, useValue: { getPdfUrl: links.installationPdf } },
        { provide: RepairsService, useValue: { getPdfUrl: links.repairPdf } },
        { provide: SnackbarService, useValue: { error: vi.fn() } },
        { provide: MatDialog, useValue: { open: openDialog } },
      ],
    });
    const fixture = TestBed.createComponent(ClientPageComponent);
    fixture.detectChanges();
    return { fixture, el: fixture.nativeElement as HTMLElement };
  }

  const panel = (el: HTMLElement, label: string) =>
    el.querySelector<HTMLElement>(`section[aria-label="${label}"]`)!;
  const button = (el: HTMLElement, text: string) =>
    [...el.querySelectorAll('button')].find((b) => b.textContent!.includes(text))!;

  it('shows who the client is, with numbers to call', () => {
    const { el } = render(overview({ referredByClientName: 'Anna Bianchi' }));

    expect(getOverview).toHaveBeenCalledWith(7);
    expect(el.querySelector('h1')!.textContent).toBe('Mario Rossi');
    expect(el.querySelector('.hvac-page__subtitle')!.textContent).toBe('CP7 · Milano');
    const details = panel(el, 'clients.page.details');
    expect(details.querySelector('a[href="tel:333 1"]')).not.toBeNull();
    expect(details.textContent).toContain('Anna Bianchi');
  });

  it('starts a quote or a repair for the client', () => {
    const { el } = render(overview());
    const hrefs = [...el.querySelectorAll('.hvac-page__actions a')].map((a) =>
      a.getAttribute('href'),
    );

    expect(hrefs).toEqual(['/repairs/new?clientId=7', '/quotes/new?clientId=7']);
  });

  it('offers no changes to a role the API would refuse', () => {
    role.set('Warehouse');
    const { el } = render(overview());

    expect(el.querySelector('.hvac-page__actions')).toBeNull();
  });

  it('links each appointment to the record it is on', () => {
    const { el } = render(
      overview({
        appointments: {
          items: [
            appointment('2026-06-02', { recordId: 3 }),
            appointment('2026-06-01', { kind: 'RepairVisit', recordId: 45, slot: null }),
          ],
          total: 2,
        },
      }),
    );
    const hrefs = [...panel(el, 'clients.page.appointments').querySelectorAll('a')].map((a) =>
      a.getAttribute('href'),
    );

    expect(hrefs).toEqual(['/installations/3', '/repairs/45']);
  });

  it('shows the first five of a kind, then all of them, and says when there are more still', () => {
    const items = [1, 2, 3, 4, 5, 6, 7].map(quote);
    const { fixture, el } = render(overview({ quotes: { items, total: 60 } }));
    const quotes = panel(el, 'quotes.title');

    expect(quotes.querySelectorAll('li')).toHaveLength(5);
    expect(quotes.textContent).not.toContain('clients.page.newestOnly');

    button(quotes, 'clients.page.showAll').click();
    fixture.detectChanges();

    expect(quotes.querySelectorAll('li')).toHaveLength(7);
    expect(quotes.textContent).toContain('clients.page.newestOnly');
  });

  it('leaves out the F-Gas panel while the module is off', () => {
    const { el } = render(overview({ fGasRecords: null }));

    expect(panel(el, 'fgas.title')).toBeNull();
    expect(panel(el, 'repairs.title')).not.toBeNull();
  });

  it('asks the record of each document for its link', () => {
    vi.spyOn(window, 'open').mockReturnValue(null);
    const { el } = render(
      overview({
        documents: {
          items: [
            aDocument('QuotePdf'),
            aDocument('QuoteAttachment', { attachmentId: 9, fileName: 'site.jpg' }),
            aDocument('InstallationPdf', { recordId: 6 }),
            aDocument('RepairPdf', { recordId: 8 }),
          ],
          total: 4,
        },
      }),
    );
    const documents = panel(el, 'clients.page.documents');
    documents.querySelectorAll<HTMLElement>('li button').forEach((b) => b.click());

    expect(documents.textContent).toContain('site.jpg');
    expect(links.quotePdf).toHaveBeenCalledWith(5);
    expect(links.attachment).toHaveBeenCalledWith(5, 9);
    expect(links.installationPdf).toHaveBeenCalledWith(6);
    expect(links.repairPdf).toHaveBeenCalledWith(8);
  });

  it('reloads after an edit, leaves for the list after a delete, and does nothing on cancel', () => {
    const { el } = render(overview());
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const edit = button(el, 'clients.page.edit');

    dialogResult = undefined;
    edit.click();
    expect(getOverview).toHaveBeenCalledTimes(1);

    dialogResult = aClient({ id: 7 });
    edit.click();
    expect(getOverview).toHaveBeenCalledTimes(2);
    expect(navigate).not.toHaveBeenCalled();

    dialogResult = true;
    edit.click();
    expect(getOverview).toHaveBeenCalledTimes(2);
    expect(navigate).toHaveBeenCalledWith(['/clients']);
  });

  it('tells a missing client from a failed request', () => {
    expect(render(new HttpErrorResponse({ status: 404 })).el.textContent).toContain(
      'clients.page.missing',
    );
    TestBed.resetTestingModule();
    expect(render(new HttpErrorResponse({ status: 500 })).el.textContent).toContain(
      'clients.page.loadError',
    );
  });
});
