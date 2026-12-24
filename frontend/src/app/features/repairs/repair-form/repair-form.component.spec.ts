import { HttpErrorResponse } from '@angular/common/http';
import { signal } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { MatDialog } from '@angular/material/dialog';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { DaySlot } from '../../../core/models/installation.model';
import {
  RepairDetail,
  RepairScheduleEntry,
  SaveRepairScheduleEntryRequest,
} from '../../../core/models/repair.model';
import { Appointment } from '../../../core/models/appointment.model';
import { ClientsService } from '../../../core/services/clients.service';
import { CurrentUserService } from '../../../core/services/current-user.service';
import { LookupsService } from '../../../core/services/lookups.service';
import { RepairsService } from '../../../core/services/repairs.service';
import { SnackbarService } from '../../../core/services/snackbar.service';
import { anInstaller } from '../../../testing/api-fixtures';
import { AppointmentStatusMenuComponent } from '../../../shared/appointment-status/appointment-status-menu.component';
import { RepairFormComponent } from './repair-form.component';

const visit = (
  id: number,
  date: string,
  installerId: number | null,
  notes: string | null = null,
  slot: DaySlot | null = null,
): RepairScheduleEntry => ({
  id,
  date,
  slot,
  installerId,
  installerName: installerId === null ? null : `Installer ${installerId}`,
  notes,
  rowVersion: 'v1',
  status: 'Planned',
  statusReason: null,
  statusAt: null,
});

const REPAIR = {
  id: 7,
  storeId: 1,
  clientId: 3,
  clientName: 'Rossi',
  type: 'Repair',
  status: 'New',
  description: 'Leak',
  serviceItems: [{ id: 1, serviceItemId: 4, name: 'Labour', quantity: 1 }],
  history: [],
  unitCount: 1,
  splitCount: 0,
  rounding: 0,
  rowVersion: 'v1',
  scheduleEntries: [
    visit(1, '2026-12-28T00:00:00Z', 1, 'Ring first', 'Morning'),
    visit(2, '2026-12-30T00:00:00Z', null),
  ],
} as unknown as RepairDetail;

describe('RepairFormComponent appointments', () => {
  function setup(accept: unknown = true) {
    const saved = (id: number, r: SaveRepairScheduleEntryRequest) =>
      visit(id, r.date, r.installerId ?? null, r.notes ?? null, r.slot);
    const service = {
      getById: vi.fn(() => of(structuredClone(REPAIR))),
      update: vi.fn(),
      addScheduleEntry: vi.fn((_: number, r: SaveRepairScheduleEntryRequest) => of(saved(3, r))),
      updateScheduleEntry: vi.fn((_: number, id: number, r: SaveRepairScheduleEntryRequest) =>
        r.installerId === 2 && !r.acceptConflicts
          ? throwError(
              () =>
                new HttpErrorResponse({
                  status: 409,
                  error: { conflicts: [{ installerName: 'Installer 2' }] },
                }),
            )
          : of(saved(id, r)),
      ),
      deleteScheduleEntry: vi.fn(() => of(undefined)),
    };
    TestBed.configureTestingModule({
      imports: [
        RepairFormComponent,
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
            snapshot: {
              paramMap: convertToParamMap({ id: '7' }),
              queryParamMap: convertToParamMap({}),
            },
          },
        },
        { provide: RepairsService, useValue: service },
        {
          provide: ClientsService,
          useValue: {
            getById: () => of({ id: 3, fullName: 'Rossi' }),
            list: () => of({ items: [] }),
          },
        },
        {
          provide: LookupsService,
          useValue: {
            getRepairStatuses: () => of([]),
            getServiceItems: () => of([]),
            getDaySlots: () => of([]),
            getInstallers: () =>
              of([
                anInstaller({ id: 1, name: 'Installer 1' }),
                anInstaller({ id: 2, name: 'Installer 2' }),
              ]),
          },
        },
        { provide: CurrentUserService, useValue: { moduleOn: () => false, role: signal('Sales') } },
        { provide: SnackbarService, useValue: { error: vi.fn(), success: vi.fn() } },
        { provide: MatDialog, useValue: { open: () => ({ afterClosed: () => of(accept) }) } },
      ],
    });
    const fixture = TestBed.createComponent(RepairFormComponent);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const component = fixture.componentInstance as unknown as {
      scheduleInstallerId: { setValue(id: number | null): void };
      scheduleDate: { value: Date | null; setValue(date: Date | null): void };
      scheduleSlot: { value: DaySlot | null; setValue(slot: DaySlot | null): void };
      scheduleNotes: { value: string | null };
    };
    const click = (label: string, at = 0) => {
      const buttons = [...el.querySelectorAll<HTMLButtonElement>('button')].filter(
        (b) => b.getAttribute('aria-label') === label || b.textContent!.includes(label),
      );
      buttons[at].click();
      fixture.detectChanges();
    };
    const days = () =>
      [...el.querySelectorAll('.schedule-list__date')].map((d) =>
        d.textContent!.replace(/\s+/g, ' ').trim(),
      );
    return { fixture, service, component, click, days };
  }

  it('changes an appointment in the form below the list', () => {
    const { fixture, service, component, click, days } = setup();
    click('repairs.editSchedule');
    expect(component.scheduleDate.value).toEqual(new Date(2026, 11, 28));
    expect(component.scheduleNotes.value).toBe('Ring first');
    expect(component.scheduleSlot.value).toBe('Morning');

    component.scheduleDate.setValue(new Date(2026, 11, 31));
    component.scheduleSlot.setValue('Afternoon');
    fixture.detectChanges();
    click('repairs.saveSchedule');

    expect(service.updateScheduleEntry).toHaveBeenCalledExactlyOnceWith(7, 1, {
      installerId: 1,
      date: '2026-12-31T00:00:00',
      slot: 'Afternoon',
      notes: 'Ring first',
      acceptConflicts: false,
    });
    expect(days()).toEqual(['30/12/2026', '31/12/2026 · installations.slots.Afternoon']);
    expect(component.scheduleSlot.value).toBeNull();
    expect(component.scheduleDate.value).toBeNull();
  });

  it.each([
    [true, 2],
    [false, 1],
  ])('asks before giving it to someone already booked (goes ahead: %s)', (accept, calls) => {
    const { fixture, service, component, click } = setup(accept);
    click('repairs.editSchedule');
    component.scheduleInstallerId.setValue(2);
    fixture.detectChanges();
    click('repairs.saveSchedule');
    expect(service.updateScheduleEntry).toHaveBeenCalledTimes(calls);
    // Declined: the form keeps what was typed.
    expect(component.scheduleDate.value === null).toBe(accept);
  });

  it('goes back to adding when the change is cancelled', () => {
    const { fixture, service, component, click, days } = setup();
    click('repairs.editSchedule');
    click('common.cancel', 1); // the first is the header's way back
    component.scheduleDate.setValue(new Date(2026, 11, 29));
    fixture.detectChanges();
    click('repairs.addSchedule');
    expect(service.addScheduleEntry).toHaveBeenCalledTimes(1);
    expect(service.updateScheduleEntry).not.toHaveBeenCalled();
    expect(days()).toEqual([
      '28/12/2026 · installations.slots.Morning',
      '29/12/2026',
      '30/12/2026',
    ]);
  });

  it('removes an appointment once confirmed', () => {
    const confirm = vi
      .spyOn(window, 'confirm')
      .mockReturnValueOnce(false)
      .mockReturnValueOnce(true);
    const { service, click, days } = setup();
    click('repairs.deleteSchedule', 1);
    expect(service.deleteScheduleEntry).not.toHaveBeenCalled();
    click('repairs.deleteSchedule', 1);
    expect(service.deleteScheduleEntry).toHaveBeenCalledWith(7, 2);
    expect(days()).toEqual(['28/12/2026 · installations.slots.Morning']);
    confirm.mockRestore();
  });

  it('shows how far each is; what is over is no longer changed', () => {
    const { fixture, component, click } = setup();
    const el = fixture.nativeElement as HTMLElement;
    const edits = () => el.querySelectorAll('button[aria-label="repairs.editSchedule"]').length;
    click('repairs.editSchedule');
    expect(edits()).toBe(2);
    const [first] = fixture.debugElement.queryAll(By.directive(AppointmentStatusMenuComponent));
    const saved = {
      id: 1,
      status: 'NotDone',
      statusReason: 'Nobody home',
      statusAt: '2026-12-28T10:00:00Z',
      rowVersion: 'v2',
    };
    (first.componentInstance as AppointmentStatusMenuComponent).changed.emit(saved as Appointment);
    fixture.detectChanges();
    expect(edits()).toBe(1);
    expect(el.textContent).toContain('Nobody home');
    expect(component.scheduleDate.value).toBeNull();
  });

  it('loads the repair as someone else saved it meanwhile, in place of what was typed', async () => {
    const { fixture, service } = setup('reload');
    const { form } = fixture.componentInstance as unknown as {
      form: { controls: Record<string, { value: unknown; setValue(v: unknown): void }> };
    };
    const component = fixture.componentInstance as unknown as { submit(): void | Promise<void> };
    form.controls['description'].setValue('Leak, urgent');
    service.update.mockReturnValueOnce(
      throwError(
        () =>
          new HttpErrorResponse({
            status: 409,
            error: { changed: { by: 'anna', at: '2026-03-02T09:00:00Z', rowVersion: 'v2' } },
          }),
      ),
    );
    const theirs = {
      ...structuredClone(REPAIR),
      description: 'Leak in the attic',
      rowVersion: 'v2',
    };
    service.getById.mockReturnValue(of(theirs));
    await component.submit();
    expect(form.controls['description'].value).toBe('Leak in the attic');
    expect(form.controls['serviceItems'].value).toEqual([{ serviceItemId: 4, quantity: 1 }]);

    service.update.mockReturnValueOnce(of(theirs));
    await component.submit();
    expect(service.update.mock.calls.map(([, r]) => r.rowVersion)).toEqual(['v1', 'v2']);
  });
});
