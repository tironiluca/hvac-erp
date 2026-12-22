import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { MatDialog } from '@angular/material/dialog';
import { TranslocoTestingModule } from '@jsverse/transloco';
import { of, throwError } from 'rxjs';
import { vi } from 'vitest';
import { FGasRecord } from '../../core/models/fgas-record.model';
import { FGasRecordsService } from '../../core/services/fgas-records.service';
import { SnackbarService } from '../../core/services/snackbar.service';
import { FGasRecordsSectionComponent } from './fgas-records-section.component';

const record = (id: number, extra: Partial<FGasRecord> = {}): FGasRecord => ({
  id,
  quoteId: 40,
  repairId: null,
  gasType: 'R32',
  kilogramsOfGas: 1.2,
  isRefill: false,
  hasExtraCharge: false,
  recordedAt: '2026-12-10T12:00:00Z',
  void: null,
  ...extra,
});
const voided = record(4, {
  void: { voidedAt: '2026-12-11T09:00:00Z', voidedBy: 'Ada', reason: 'Wrong gas' },
});

describe('FGasRecordsSectionComponent', () => {
  function setup(reason: string | undefined, answer = () => of(voided)) {
    const service = { getForQuote: () => of([record(5), record(4)]), void: vi.fn(answer) };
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
        { provide: MatDialog, useValue: { open: () => ({ afterClosed: () => of(reason) }) } },
      ],
    });
    const fixture = TestBed.createComponent(FGasRecordsSectionComponent);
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
});
