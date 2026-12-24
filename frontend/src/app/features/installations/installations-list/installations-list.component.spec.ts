import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, Params, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { BehaviorSubject, of } from 'rxjs';
import { toLocalDateIso } from '../../../core/utils/date.util';
import { vi } from 'vitest';
import { InstallationListItem } from '../../../core/models/installation.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { InstallationsService } from '../../../core/services/installations.service';
import { InstallationsListComponent } from './installations-list.component';

const installation = (
  id: number,
  extra: Partial<InstallationListItem> = {},
): InstallationListItem => ({
  id,
  storeId: 1,
  storeName: 'Main',
  quoteId: id,
  quoteNumber: `${id}/1`,
  clientName: 'Verdi',
  city: null,
  date: '2026-12-10T00:00:00Z',
  slot: 'Morning',
  halfDays: null,
  hasReportPdf: false,
  installers: [],
  status: 'Planned',
  statusReason: null,
  ...extra,
});

describe('InstallationsListComponent', () => {
  let list: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;

  function setup(params: Params = {}) {
    list = vi.fn(() =>
      of({
        items: [
          installation(4, {
            hasReportPdf: true,
            installers: [
              { id: 1, name: 'Anna' },
              { id: 2, name: 'Bruno' },
            ],
          }),
          installation(3, { status: 'NotDone', statusReason: 'Rain' }),
        ],
        total: 2,
        page: 1,
        size: 25,
      }),
    );
    navigate = vi.fn(() => Promise.resolve(true));
    const queryParamMap = new BehaviorSubject(convertToParamMap(params));
    TestBed.configureTestingModule({
      imports: [
        InstallationsListComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: InstallationsService, useValue: { list } },
        {
          provide: ActivatedRoute,
          useValue: { queryParamMap, snapshot: { queryParamMap: queryParamMap.value } },
        },
        { provide: Router, useValue: { navigate } },
        { provide: CurrentUserService, useValue: { listStores: signal([]) } },
      ],
    });
    const fixture = TestBed.createComponent(InstallationsListComponent);
    fixture.detectChanges();
    TestBed.tick();
    fixture.detectChanges();
    const component = fixture.componentInstance as unknown as {
      setDay(key: 'from' | 'to', day: Date | null): void;
      fromDay(): Date | null;
    };
    return { el: fixture.nativeElement as HTMLElement, component };
  }

  const navigatedTo = () =>
    (navigate.mock.calls.at(-1) as [unknown[], { queryParams: Params }])[1].queryParams;

  it('opens latest first with the quote, the crew and the work order state', () => {
    const { el } = setup();

    expect(list).toHaveBeenCalledWith({ page: 1, size: 25, sort: 'date:desc' });
    const cells = (row: number) =>
      [
        ...el
          .querySelectorAll('tr.mat-mdc-row')
          [row].querySelectorAll('td:not(.data-table__select)'),
      ].map((td) => td.textContent!.trim());
    expect(cells(0).slice(2)).toEqual([
      'Verdi',
      '4/1',
      'Anna, Bruno',
      'schedule appointments.status.Planned',
      'installations.pdfReady',
    ]);
    expect(cells(1).slice(4)).toEqual([
      '-',
      'cancel appointments.status.NotDone',
      'installations.pdfMissing',
    ]);
  });

  it('asks for the days and the work order state the URL describes', () => {
    const { component } = setup({ from: '2026-12-01', to: '2026-12-31', hasReportPdf: 'false' });

    expect(list).toHaveBeenCalledWith({
      from: '2026-12-01',
      to: '2026-12-31',
      hasReportPdf: false,
      page: 1,
      size: 25,
      sort: 'date:desc',
    });
    expect(component.fromDay()).toEqual(new Date(2026, 11, 1));
  });

  it('writes a picked day as the local calendar day, and clears it', () => {
    const { component } = setup({ to: '2026-12-31', page: '2' });

    component.setDay('from', new Date(2026, 11, 1, 0, 30));
    expect(navigatedTo()).toMatchObject({ page: null, from: '2026-12-01', to: '2026-12-31' });

    component.setDay('to', null);
    expect(navigatedTo()).toMatchObject({ to: null });
  });

  it('opens an installation and the calendar', () => {
    const { el } = setup();

    (el.querySelector('tr.mat-mdc-row') as HTMLElement).click();
    expect(navigate).toHaveBeenLastCalledWith(['/installations', 4]);

    (el.querySelector('.hvac-page__actions button') as HTMLElement).click();
    expect(navigate).toHaveBeenLastCalledWith(['/installations']);
  });

  it('narrows to what the dashboard says needs attention, as of today', () => {
    const { el } = setup({ attention: 'LateInstallations' });

    expect(list).toHaveBeenCalledWith(
      expect.objectContaining({
        attention: 'LateInstallations',
        today: toLocalDateIso(new Date()),
      }),
    );
    expect(el.querySelector('hvac-attention-filter mat-chip')!.textContent).toContain(
      'attention.kinds.LateInstallations',
    );
  });
});
