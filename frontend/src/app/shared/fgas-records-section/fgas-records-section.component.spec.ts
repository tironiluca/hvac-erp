import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { FGasRecord, UpsertFGasRecordRequest } from '../../core/models/fgas-record.model';
import { FGasRecordType, Installer, Refrigerant } from '../../core/models/lookup.model';
import { LookupsService } from '../../core/services/lookups.service';
import { FGasRecordsService } from '../../core/services/fgas-records.service';
import { SnackbarService } from '../../core/services/snackbar.service';
import { anInstaller } from '../../testing/api-fixtures';
import { FGasRecordsSectionComponent } from './fgas-records-section.component';

const record = (id: number, extra: Partial<FGasRecord> = {}): FGasRecord => ({
  id,
  quoteId: 40,
  repairId: null,
  gasType: 'R32',
  type: 'InitialCharge',
  kilogramsOfGas: 1.2,
  co2EquivalentTonnes: 0.81,
  leakFound: null,
  hasExtraCharge: false,
  recordedAt: '2026-12-10T12:00:00Z',
  signature: {
    technicianId: 3,
    technicianName: 'Marco',
    technicianCertificate: null,
    companyCertificate: 'C-1',
  },
  void: null,
  ...extra,
});
const voided = record(4, {
  void: { voidedAt: '2026-12-11T09:00:00Z', voidedBy: 'Ada', reason: 'Wrong gas' },
});

const type = (code: string, movement: FGasRecordType['movement']): FGasRecordType => ({
  code,
  label: code,
  movement,
  sortOrder: 0,
  active: true,
});
const technician = (id: number, expiresOn: string): Installer =>
  anInstaller({
    id,
    name: `Technician ${id}`,
    fGasCertificateNumber: `P-${id}`,
    fGasCertificateExpiresOn: expiresOn,
  });
const R32: Refrigerant = {
  code: 'R32',
  label: 'R32',
  gwp: 675,
  safetyClass: 'A2L',
  sortOrder: 10,
  active: true,
};
const LOOKUPS = {
  getRefrigerants: () => of([R32, { ...R32, code: 'R22', active: false }]),
  getFGasRecordTypes: () =>
    of([type('InitialCharge', 'Charge'), type('Recovery', 'Recovery'), type('LeakCheck', 'None')]),
  getInstallers: () =>
    of([
      technician(1, '2999-12-31T00:00:00Z'),
      technician(2, '2020-01-01T00:00:00Z'),
      { ...technician(3, '2999-12-31T00:00:00Z'), storeId: 5, storeName: 'Airport' },
    ]),
};

describe('FGasRecordsSectionComponent', () => {
  function create(service: object, dialogReason?: string) {
    const error = vi.fn();
    TestBed.configureTestingModule({
      imports: [
        FGasRecordsSectionComponent,
        TranslocoTestingModule.forRoot({
          langs: { en: {} },
          translocoConfig: { availableLangs: ['en'], defaultLang: 'en' },
        }),
      ],
      providers: [
        { provide: FGasRecordsService, useValue: service },
        { provide: SnackbarService, useValue: { error } },
        { provide: MatDialog, useValue: { open: () => ({ afterClosed: () => of(dialogReason) }) } },
        { provide: LookupsService, useValue: LOOKUPS },
      ],
    });
    const fixture = TestBed.createComponent(FGasRecordsSectionComponent);
    return { fixture, error };
  }

  function setup(reason: string | undefined, answer = () => of(voided)) {
    const service = { getForQuote: () => of([record(5), record(4)]), void: vi.fn(answer) };
    const { fixture, error } = create(service, reason);
    fixture.componentRef.setInput('quoteId', 40);
    fixture.detectChanges();
    const el = fixture.nativeElement as HTMLElement;
    const items = () => [...el.querySelectorAll('.fgas-section__item')];
    items()[1].querySelector('button')!.click();
    fixture.detectChanges();
    return { service, error, items };
  }

  it('keeps a voided record, marked with who and why, and offers to void only the others', () => {
    const { service, items } = setup('Wrong gas');

    expect(service.void).toHaveBeenCalledWith(4, 'Wrong gas');
    expect(items()).toHaveLength(2);
    expect(items()[1].textContent!.replace(/\s+/g, ' ')).toContain('11/12/2026 · Ada · Wrong gas');
    expect(items().map((i) => i.querySelectorAll('button').length)).toEqual([1, 0]);
  });

  it('voids nothing without a reason', () => {
    expect(setup(undefined).service.void).not.toHaveBeenCalled();
  });

  it('shows why the API refuses', () => {
    const refusal = new HttpErrorResponse({ status: 409, error: { detail: 'Already voided.' } });
    const { error, items } = setup('Wrong gas', () => throwError(() => refusal));

    expect(error).toHaveBeenCalledWith('Already voided.');
    expect(items()[1].querySelectorAll('button')).toHaveLength(1);
  });

  describe('the form', () => {
    function open(parent: 'quoteId' | 'repairId') {
      const create$ = vi.fn((request: UpsertFGasRecordRequest) =>
        of(record(9, { type: request.type })),
      );
      const { fixture } = create({
        getForQuote: () => of([]),
        getForRepair: () => of([]),
        create: create$,
      });
      fixture.componentRef.setInput(parent, 7);
      fixture.detectChanges();
      const section = fixture.componentInstance as unknown as {
        form: FGasRecordsSectionComponent['form'];
        refrigerants: () => Refrigerant[];
        technicians: () => Installer[];
      };
      const el = fixture.nativeElement as HTMLElement;
      const fill = (values: Parameters<typeof section.form.patchValue>[0]) => {
        section.form.patchValue(values);
        fixture.detectChanges();
      };
      const send = () => {
        el.querySelector('form')!.dispatchEvent(new Event('submit'));
        fixture.detectChanges();
        return create$.mock.calls.at(-1)?.[0];
      };
      return { section, fixture, el, fill, send, create$ };
    }

    it('starts a quote on its first charge, a repair on nothing, with the gases still offered', () => {
      expect(open('quoteId').section.form.value.type).toBe('InitialCharge');
      TestBed.resetTestingModule();
      const { section, send, create$ } = open('repairId');
      expect(section.form.value.type).toBe('');
      expect(section.refrigerants().map((r) => r.code)).toEqual(['R32']);
      send();
      expect(create$).not.toHaveBeenCalled();
    });

    it('records a charge with its technician, showing the CO₂ equivalent and the certificate', () => {
      const { el, fill, send, section } = open('quoteId');
      fill({ gasType: 'R32', kilogramsOfGas: 2, technicianId: 1, hasExtraCharge: true });

      expect(el.textContent).toContain('1.35 t CO₂e');
      expect(el.querySelector('.fgas-section__warning')).toBeNull();
      expect(send()).toEqual({
        quoteId: 7,
        repairId: undefined,
        gasType: 'R32',
        type: 'InitialCharge',
        kilogramsOfGas: 2,
        hasExtraCharge: true,
        technicianId: 1,
        leakFound: null,
      });
      expect(section.form.getRawValue()).toMatchObject({
        gasType: 'R32',
        kilogramsOfGas: null,
        technicianId: 1,
      });
      expect(el.querySelector('.mat-form-field-invalid')).toBeNull();
    });

    it("offers the technicians of the record's store and those of every store", () => {
      const { section, fixture } = open('quoteId');
      const offeredIds = () => section.technicians().map((t) => t.id);
      fixture.componentRef.setInput('storeId', 5);
      expect(offeredIds()).toEqual([1, 2, 3]);
      fixture.componentRef.setInput('storeId', 6);
      expect(offeredIds()).toEqual([1, 2]);
    });

    it('warns when the technician has no valid certificate', () => {
      const { el, fill } = open('quoteId');
      fill({ technicianId: 2 });
      expect(el.querySelector('.fgas-section__warning')!.textContent).toContain(
        'fgas.certificate.missing',
      );
    });

    it('asks a leak check for its result, not for kilograms', () => {
      const { el, fill, send, create$ } = open('repairId');
      fill({ type: 'LeakCheck', gasType: 'R32', kilogramsOfGas: 3, hasExtraCharge: true });
      expect(el.querySelector('input[type=number]')).toBeNull();
      send();
      expect(create$).not.toHaveBeenCalled();

      fill({ leakFound: false });
      expect(send()).toMatchObject({
        repairId: 7,
        type: 'LeakCheck',
        kilogramsOfGas: 0,
        hasExtraCharge: false,
        leakFound: false,
      });
    });

    it('takes an empty circuit as a recovery of no gas, never as a charge', () => {
      const { fill, send, create$ } = open('repairId');
      fill({ type: 'InitialCharge', gasType: 'R32', kilogramsOfGas: 0 });
      send();
      expect(create$).not.toHaveBeenCalled();

      fill({ type: 'Recovery' });
      expect(send()).toMatchObject({ type: 'Recovery', kilogramsOfGas: 0 });
    });
  });
});
