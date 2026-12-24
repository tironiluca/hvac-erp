import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { FormGroup } from '@angular/forms';
import { ActivatedRoute, convertToParamMap, provideRouter, Router } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { BehaviorSubject, Observable, of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { Appointment } from '../../../core/models/appointment.model';
import {
  InstallationEstimate,
  InstallationListItem,
  InstallationListQuery,
  ScheduledInstallation,
  UpsertScheduledInstallationRequest,
} from '../../../core/models/installation.model';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { ClientsService } from '../../../core/services/clients.service';
import { InstallationsService } from '../../../core/services/installations.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { QuotesService } from '../../../core/services/quotes.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { ScheduleConflictsService } from '../../../shared/schedule-conflicts/schedule-conflicts.service';
import { AppointmentStatusMenuComponent } from '../../../shared/appointment-status/appointment-status-menu.component';
import { InstallationFormComponent } from './installation-form.component';

/** Two installations of quote 60: 5 for two and a half days, then 6. Quote 61 has none. */
const PLANNED = [
  { id: 5, quoteId: 60, date: '2027-01-08T00:00:00Z', slot: 'FullDay', halfDays: 5 },
  { id: 6, quoteId: 60, date: '2027-01-20T00:00:00Z', slot: 'Morning', halfDays: null },
].map((i) => ({
  ...i,
  quoteNumber: '60/1',
  clientName: 'Rossi',
  storeId: 1,
  installers: [],
  status: 'Planned',
  statusReason: null,
}));

describe('InstallationFormComponent', () => {
  function setup(
    id: string | null,
    quoteId?: string,
    estimate: () => Observable<InstallationEstimate> = () => of({ hours: null, halfDays: null }),
  ) {
    const getInstallationEstimate = vi.fn((_: number) => estimate());
    const params = new BehaviorSubject(convertToParamMap(id ? { id } : {}));
    const service = {
      getById: (one: number) =>
        of(PLANNED.find((i) => i.id === one) as unknown as ScheduledInstallation),
      list: ({ quoteId: of60 }: InstallationListQuery) =>
        of({
          items: PLANNED.filter((i) => i.quoteId === of60) as unknown as InstallationListItem[],
          total: 2,
          page: 1,
          size: 100,
        }),
      create: vi.fn((_: UpsertScheduledInstallationRequest) =>
        of({ id: 7 } as ScheduledInstallation),
      ),
      update: vi.fn((one: number, _: UpsertScheduledInstallationRequest) => service.getById(one)),
    };
    TestBed.configureTestingModule({
      imports: [
        InstallationFormComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        provideRouter([]),
        {
          provide: ActivatedRoute,
          useValue: {
            paramMap: params,
            snapshot: { queryParamMap: convertToParamMap(quoteId ? { quoteId } : {}) },
          },
        },
        { provide: InstallationsService, useValue: service },
        { provide: ClientsService, useValue: {} },
        {
          provide: QuotesService,
          useValue: {
            getById: (one: number) =>
              of({
                id: one,
                number: one,
                version: 1,
                revision: 0,
                clientName: 'Rossi',
                storeId: 1,
              }),
            getInstallationEstimate,
          },
        },
        {
          provide: LookupsService,
          useValue: { getInstallers: () => of([]), getDaySlots: () => of([]) },
        },
        { provide: SnackbarService, useValue: { error: vi.fn(), success: vi.fn() } },
        { provide: CurrentUserService, useValue: { role: signal('Sales') } },
        {
          provide: ScheduleConflictsService,
          useValue: { confirming: (save: (accept: boolean) => unknown) => save(false) },
        },
      ],
    });
    vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(InstallationFormComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const { form } = fixture.componentInstance as unknown as { form: FormGroup };
    const save = () => {
      fixture.detectChanges();
      el.querySelector<HTMLButtonElement>('button[type=submit]')!.click();
    };
    /** Where the other installations of the quote are linked. */
    const others = () =>
      [...el.querySelectorAll('.quote-readonly a')].map((a) => [
        a.getAttribute('href'),
        a.textContent!.replace(/\s+/g, ' ').trim(),
      ]);
    return { fixture, el, form, service, save, others, params, getInstallationEstimate };
  }

  it('keeps how long an installation lasts, and shortens it when asked', () => {
    const { form, save, service } = setup('5');
    expect(form.value).toMatchObject({ slot: 'FullDay', halfDays: 5 });
    save();
    expect(service.update).toHaveBeenLastCalledWith(
      5,
      expect.objectContaining({ quoteId: 60, slot: 'FullDay', halfDays: 5 }),
    );
    form.patchValue({ halfDays: null });
    save();
    expect(service.update).toHaveBeenLastCalledWith(5, expect.objectContaining({ halfDays: null }));
  });

  it('links the other installations of the quote, and follows the address to them', () => {
    const { fixture, el, form, others, params } = setup('6');
    expect(others()).toEqual([
      [
        '/installations/5',
        '08/01/2027 · installations.slots.FullDay – 10/01 installations.slots.Morning',
      ],
    ]);
    expect([...el.querySelectorAll('a')].map((a) => a.getAttribute('href'))).toContain(
      '/installations/new?quoteId=60',
    );

    params.next(convertToParamMap({ id: '5' }));
    fixture.detectChanges();
    expect(form.value).toMatchObject({ slot: 'FullDay', halfDays: 5 });
    expect(others().map(([href]) => href)).toEqual(['/installations/6']);
  });

  it.each([
    ['60', true],
    ['61', false],
  ])(
    'plans a day for the quote it is given, one more when it has some (%s: %s)',
    (quoteId, another) => {
      const { el, form, save, service, others } = setup(null, quoteId);
      expect(el.textContent).toContain(`${quoteId}/1`);
      expect(others()).toHaveLength(another ? 2 : 0);
      expect(el.textContent!.includes('installations.oneMore')).toBe(another);
      form.patchValue({ date: new Date(2027, 1, 1), slot: 'Afternoon' });
      save();
      expect(service.create).toHaveBeenCalledWith(
        expect.objectContaining({
          quoteId: Number(quoteId),
          date: '2027-02-01T00:00:00',
          slot: 'Afternoon',
          halfDays: null,
          another,
        }),
      );
    },
  );

  it('starts from the length its quote makes it, unless other days of it are planned', () => {
    const long = () => of({ hours: 17.5, halfDays: 5 });
    const first = setup(null, '61', long);
    first.fixture.detectChanges();
    expect(first.el.querySelector('.installation-form__estimate')!.textContent).toContain(
      'installations.estimate',
    );
    expect(first.form.value).toMatchObject({ slot: 'FullDay', halfDays: 5 });

    TestBed.resetTestingModule();
    const another = setup(null, '60', long);
    another.fixture.detectChanges();
    expect(another.el.querySelector('.installation-form__estimate')).not.toBeNull();
    expect(another.form.value).toMatchObject({ slot: 'Morning', halfDays: null });

    TestBed.resetTestingModule();
    const saved = setup('5', undefined, long);
    expect(saved.getInstallationEstimate).not.toHaveBeenCalled();
    expect(saved.el.querySelector('.installation-form__estimate')).toBeNull();

    TestBed.resetTestingModule();
    const unknown = setup(null, '61', () => throwError(() => new Error('offline')));
    expect(unknown.form.value).toMatchObject({ slot: 'Morning', halfDays: null });
  });

  it('keeps when and who once it is over, and lets them change again when it is not', () => {
    const { fixture, el, form, service, save } = setup('6');
    const say = (status: string, statusReason: string | null = null) => {
      const { componentInstance } = fixture.debugElement.query(
        By.directive(AppointmentStatusMenuComponent),
      );
      (componentInstance as AppointmentStatusMenuComponent).changed.emit({
        ...PLANNED[1],
        status,
        statusReason,
        rowVersion: 'v2',
      } as unknown as Appointment);
      fixture.detectChanges();
    };
    form.patchValue({ date: new Date(2027, 1, 1), notes: 'Ring first' });
    say('NotDone', 'Rain');
    expect(
      ['date', 'slot', 'halfDays', 'installerIds', 'notes'].map((name) => form.get(name)!.enabled),
    ).toEqual([false, false, false, false, true]);
    expect(el.querySelector('.installation-form__over')!.textContent).toContain('Rain');
    save();
    expect(service.update.mock.lastCall![1]).toMatchObject({
      date: '2027-01-20T00:00:00',
      notes: 'Ring first',
    });

    say('Planned');
    expect(form.get('date')!.enabled).toBe(true);
    expect(el.querySelector('.installation-form__over')).toBeNull();
  });
});
