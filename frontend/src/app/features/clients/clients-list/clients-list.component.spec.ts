import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, convertToParamMap, Params, provideRouter, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { BehaviorSubject, of } from 'rxjs';
import { vi } from 'vitest';
import { Client } from '../../../core/models/client.model';
import { ClientsService } from '../../../core/services/clients.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { ClientsListComponent } from './clients-list.component';
import { aClient } from '../../../testing/api-fixtures';

const client = (id: number, extra: Partial<Client> = {}): Client =>
  aClient({ id, code: `C${id}`, fullName: `Client ${id}`, city: 'Milano', ...extra });

describe('ClientsListComponent', () => {
  let list: ReturnType<typeof vi.fn>;
  let navigate: ReturnType<typeof vi.fn>;
  let dialogResult: unknown;
  let admin = false;

  function setup(params: Params = {}) {
    list = vi.fn(() =>
      of({
        items: [client(1, { mobile: '333 1', sourceDescription: 'Web' }), client(2)],
        total: 2,
        page: 1,
        size: 25,
      }),
    );
    navigate = vi.fn(() => Promise.resolve(true));
    const queryParamMap = new BehaviorSubject(convertToParamMap(params));
    TestBed.configureTestingModule({
      imports: [
        ClientsListComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        { provide: ClientsService, useValue: { list } },
        { provide: CurrentUserService, useValue: { isAdmin: () => admin } },
        {
          provide: LookupsService,
          useValue: { getClientSources: () => of([{ id: 3, description: 'Web' }]) },
        },
        {
          provide: ActivatedRoute,
          useValue: { queryParamMap, snapshot: { queryParamMap: queryParamMap.value } },
        },
        {
          provide: MatDialog,
          useValue: { open: vi.fn(() => ({ afterClosed: () => of(dialogResult) })) },
        },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockImplementation(navigate as never);
    const fixture = TestBed.createComponent(ClientsListComponent);
    fixture.detectChanges();
    TestBed.tick();
    fixture.detectChanges();
    const component = fixture.componentInstance as unknown as {
      setSource(id: number | null): void;
      setCity(event: Event): void;
      openCreateDialog(): void;
    };
    return { fixture, component, el: fixture.nativeElement as HTMLElement };
  }

  const navigatedTo = () =>
    (navigate.mock.calls.at(-1) as [unknown[], { queryParams: Params }])[1].queryParams;

  it('asks for the page the URL describes and shows it', () => {
    const { el } = setup({
      page: '2',
      sort: 'code:desc',
      sourceId: '3',
      city: 'Milano',
      search: 'pg',
    });

    expect(list).toHaveBeenCalledWith({
      sourceId: 3,
      city: 'Milano',
      page: 2,
      size: 25,
      sort: 'code:desc',
      search: 'pg',
    });
    expect(
      [...el.querySelectorAll('tr.mat-mdc-row')].map((r) =>
        r.querySelector('td:not(.data-table__select)')!.textContent!.trim(),
      ),
    ).toEqual(['C1', 'C2']);
    expect(el.querySelector('tr.mat-mdc-row')!.textContent).toContain('333 1');
  });

  it('opens on the first page by name when the URL says nothing', () => {
    setup();

    expect(list).toHaveBeenCalledWith({ page: 1, size: 25, sort: 'fullName:asc' });
  });

  it('filters by source and by city through the URL, from the first page', () => {
    const { component } = setup({ page: '3' });

    component.setSource(3);
    expect(navigatedTo()).toMatchObject({ page: null, sourceId: 3 });

    const input = document.createElement('input');
    input.value = ' Bergamo ';
    component.setCity({ target: input } as unknown as Event);
    expect(navigatedTo()).toMatchObject({ page: null, city: 'Bergamo' });
  });

  it("opens a client's page from their row", () => {
    const { el } = setup();

    el.querySelector<HTMLElement>('tr.mat-mdc-row')!.click();

    expect(navigate).toHaveBeenCalledWith(['/clients', 1]);
  });

  it('opens the page of the client just created, and stays when the dialog was cancelled', () => {
    const { component } = setup();

    dialogResult = undefined;
    component.openCreateDialog();
    expect(navigate).not.toHaveBeenCalled();

    dialogResult = client(9);
    component.openCreateDialog();
    expect(navigate).toHaveBeenCalledWith(['/clients', 9]);
  });

  it('leads an Admin, and nobody else, to the possible duplicates', () => {
    expect(setup().el.querySelector('a[href="/clients/duplicates"]')).toBeNull();
    TestBed.resetTestingModule();
    admin = true;
    expect(setup().el.querySelector('a[href="/clients/duplicates"]')).not.toBeNull();
  });
});
